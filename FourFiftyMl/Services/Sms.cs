using FourFiftyMl.Data;
using FourFiftyMl.Models;
using Microsoft.Extensions.Options;

namespace FourFiftyMl.Services;

public class SmsOptions
{
    /// <summary>"Log" (default – nothing leaves the server, messages are visible in Admin → SMS log) or "Http".</summary>
    public string Provider { get; set; } = "Log";
    /// <summary>
    /// Gateway URL with placeholders {apiKey} {senderId} {to} {message}. Works with most Bangladeshi
    /// bulk-SMS gateways that accept a GET request, e.g.
    /// https://your-gateway/api/smsapi?api_key={apiKey}&amp;type=text&amp;number={to}&amp;senderid={senderId}&amp;message={message}
    /// </summary>
    public string UrlTemplate { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string SenderId { get; set; } = "";
    /// <summary>Prefix numbers with 88 (01712… → 8801712…). Most BD gateways need this.</summary>
    public bool AddCountryCode { get; set; } = true;
}

public interface ISmsSender
{
    Task SendAsync(string to, string message);
}

/// <summary>Writes the SMS to the SmsLogs table only. Use in development or until a gateway is configured.</summary>
public class LogOnlySmsSender : ISmsSender
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<LogOnlySmsSender> _log;
    public LogOnlySmsSender(ApplicationDbContext db, ILogger<LogOnlySmsSender> log) { _db = db; _log = log; }

    public Task SendAsync(string to, string message)
    {
        _log.LogInformation("SMS to {To}: {Message}", to, message);
        _db.SmsLogs.Add(new SmsLog { To = to, Message = Trim(message), Success = true, Provider = "Log" });
        return Task.CompletedTask;
    }

    internal static string Trim(string s) => s.Length > 640 ? s[..640] : s;
}

/// <summary>Sends through an HTTP GET gateway configured in appsettings (Sms:UrlTemplate).</summary>
public class HttpSmsSender : ISmsSender
{
    private readonly ApplicationDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly SmsOptions _opt;
    private readonly ILogger<HttpSmsSender> _log;

    public HttpSmsSender(ApplicationDbContext db, IHttpClientFactory http, IOptions<SmsOptions> opt, ILogger<HttpSmsSender> log)
    { _db = db; _http = http; _opt = opt.Value; _log = log; }

    public async Task SendAsync(string to, string message)
    {
        var number = _opt.AddCountryCode && to.StartsWith("01") ? "88" + to : to;
        var url = _opt.UrlTemplate
            .Replace("{apiKey}", Uri.EscapeDataString(_opt.ApiKey))
            .Replace("{senderId}", Uri.EscapeDataString(_opt.SenderId))
            .Replace("{to}", Uri.EscapeDataString(number))
            .Replace("{message}", Uri.EscapeDataString(message));
        var log = new SmsLog { To = to, Message = LogOnlySmsSender.Trim(message), Provider = "Http" };
        try
        {
            var client = _http.CreateClient("sms");
            var res = await client.GetAsync(url);
            var body = await res.Content.ReadAsStringAsync();
            log.Success = res.IsSuccessStatusCode;
            if (!res.IsSuccessStatusCode) log.Error = $"{(int)res.StatusCode}: {Short(body)}";
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "SMS to {To} failed", to);
            log.Success = false;
            log.Error = Short(ex.Message);
        }
        _db.SmsLogs.Add(log);
    }

    private static string Short(string s) => s.Length > 280 ? s[..280] : s;
}
