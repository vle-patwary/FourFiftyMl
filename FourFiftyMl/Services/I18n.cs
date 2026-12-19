using System.Text.RegularExpressions;

namespace FourFiftyMl.Services;

/// <summary>Picks English or Bangla from the "lang" cookie. English is the default.
/// Use T["English text"] in views. Missing translations simply show the English text.</summary>
public class I18n
{
    private static IHttpContextAccessor? _accessor;
    public I18n(IHttpContextAccessor accessor) { _accessor ??= accessor; }

    public static bool Bangla => _accessor?.HttpContext?.Request.Cookies["lang"] == "bn";

    /// <summary>For static helpers such as Ui.UrgencyPill.</summary>
    public static string Tr(string en) => Bangla && Bn.Words.TryGetValue(en, out var bn) ? bn : en;

    public bool IsBn => Bangla;
    public string Code => Bangla ? "bn" : "en";
    public string this[string en] => Tr(en);

    private static string Digits(string s) => Bangla ? Regex.Replace(s, "[0-9]", m => "০১২৩৪৫৬৭৮৯"[m.Value[0] - '0'].ToString()) : s;
    public string N(object? n) => Digits(Convert.ToString(n, System.Globalization.CultureInfo.InvariantCulture) ?? "");

    /// <summary>Translated text with {0}, {1}... filled in (numbers become Bangla digits in Bangla).</summary>
    public string F(string en, params object?[] args) =>
        string.Format(Tr(en), args.Select(a => (object)Digits(Convert.ToString(a, System.Globalization.CultureInfo.InvariantCulture) ?? "")).ToArray());

    /// <summary>Translates the output of BdTime.Ago / BdTime.Until.</summary>
    public string Time(string s)
    {
        if (!Bangla) return s;
        var m = Regex.Match(s, @"^(in )?(\d+) (min|h|d|days)( ago)?$");
        if (!m.Success) return Tr(s);
        var unit = m.Groups[3].Value switch { "min" => "মিনিট", "h" => "ঘণ্টা", _ => "দিন" };
        var ago = m.Groups[4].Success;
        return Digits(m.Groups[2].Value) + " " + unit + (ago ? " আগে" : "র মধ্যে");
    }

    private static readonly string[] En = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
    private static readonly string[] BnM = { "জানুয়ারি", "ফেব্রুয়ারি", "মার্চ", "এপ্রিল", "মে", "জুন", "জুলাই", "আগস্ট", "সেপ্টেম্বর", "অক্টোবর", "নভেম্বর", "ডিসেম্বর" };

    /// <summary>Translates a date such as "18 Dec 2026, 4:00 PM".</summary>
    public string Dt(string s)
    {
        if (!Bangla) return s;
        for (var i = 0; i < 12; i++) s = s.Replace(En[i], BnM[i]);
        return Digits(s.Replace("AM", "পূর্বাহ্ণ").Replace("PM", "অপরাহ্ণ"));
    }

    /// <summary>Translates a distance such as "690 m" or "1.2 km".</summary>
    public string Dist(string s)
    {
        if (!Bangla) return s;
        s = Regex.Replace(s, @"(\d) km", "$1 কিমি");
        return Digits(Regex.Replace(s, @"(\d) m\b", "$1 মিটার"));
    }
}