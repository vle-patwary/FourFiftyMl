using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FourFiftyMl.Data;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Services;

/// <summary>One browser/phone that allowed notifications.</summary>
public class PushSubscription
{
    public int Id { get; set; }
    [MaxLength(450)] public string UserId { get; set; } = "";
    [MaxLength(700)] public string Endpoint { get; set; } = "";
}

/// <summary>The site's VAPID private key, created automatically on first use.</summary>
public class PushKey
{
    public int Id { get; set; }
    public string PrivateKey { get; set; } = "";
}

/// <summary>Web Push with no message body, so no extra NuGet package and no personal data leaves the site.
/// The text shown on the phone is in wwwroot/sw.js.</summary>
public class PushService
{
    private readonly ApplicationDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<PushService> _log;
    private readonly string _subject;

    public PushService(ApplicationDbContext db, IHttpClientFactory http, ILogger<PushService> log, IConfiguration config)
    { _db = db; _http = http; _log = log; _subject = config["Push:Subject"] ?? "mailto:admin@fourfiftyml.runasp.net"; }

    /// <summary>Only the real browser push services may be called.</summary>
    public static bool IsAllowed(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var u) && u.Scheme == "https" && endpoint!.Length <= 700 &&
        (u.Host == "fcm.googleapis.com" || u.Host.EndsWith(".push.services.mozilla.com") ||
         u.Host.EndsWith(".push.apple.com") || u.Host.EndsWith(".notify.windows.com"));

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private async Task<ECDsa> KeyAsync()
    {
        var row = await _db.PushKeys.OrderBy(k => k.Id).FirstOrDefaultAsync();
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (row == null)
        {
            _db.PushKeys.Add(new PushKey { PrivateKey = Convert.ToBase64String(key.ExportECPrivateKey()) });
            await _db.SaveChangesAsync();
        }
        else key.ImportECPrivateKey(Convert.FromBase64String(row.PrivateKey), out _);
        return key;
    }

    private static string Public(ECDsa key)
    {
        var q = key.ExportParameters(false).Q;
        return B64(new byte[] { 4 }.Concat(q.X!).Concat(q.Y!).ToArray());
    }

    public async Task<string> PublicKeyAsync() { using var key = await KeyAsync(); return Public(key); }

    /// <summary>Returns how many devices accepted the push. Never throws into the request flow.</summary>
    public async Task<int> SendAsync(IReadOnlyCollection<string> userIds)
    {
        try
        {
            var subs = await _db.PushSubscriptions.Where(s => userIds.Contains(s.UserId)).ToListAsync();
            if (subs.Count == 0) return 0;
            using var key = await KeyAsync();
            var pub = Public(key);
            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(8);

            var requests = subs.Select(s =>
            {
                var data = B64(JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "ES256" })) + "." +
                    B64(JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        aud = new Uri(s.Endpoint).GetLeftPart(UriPartial.Authority),
                        exp = DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds(),
                        sub = _subject
                    }));
                var jwt = data + "." + B64(key.SignData(Encoding.ASCII.GetBytes(data), HashAlgorithmName.SHA256));
                var msg = new HttpRequestMessage(HttpMethod.Post, s.Endpoint) { Content = new ByteArrayContent(Array.Empty<byte>()) };
                msg.Headers.TryAddWithoutValidation("Authorization", $"vapid t={jwt}, k={pub}");
                msg.Headers.Add("TTL", "10800");
                msg.Headers.Add("Urgency", "high");
                return (Sub: s, Message: msg);
            }).ToList();

            var results = await Task.WhenAll(requests.Select(async x =>
            {
                try { using var res = await client.SendAsync(x.Message); return (x.Sub, Code: (int)res.StatusCode); }
                catch (Exception ex) { _log.LogWarning(ex, "Push failed"); return (x.Sub, Code: 0); }
            }));

            var dead = results.Where(x => x.Code is 404 or 410).Select(x => x.Sub).ToList();
            if (dead.Count > 0) { _db.PushSubscriptions.RemoveRange(dead); await _db.SaveChangesAsync(); }
            foreach (var x in results.Where(x => x.Code >= 400)) _log.LogWarning("Push returned {Code}", x.Code);
            return results.Count(x => x.Code is >= 200 and < 300);
        }
        catch (Exception ex) { _log.LogError(ex, "Push notifications failed"); return 0; }
    }
}