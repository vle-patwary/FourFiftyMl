using System.ComponentModel.DataAnnotations;
using System.Reflection;
using FourFiftyMl.Models;

namespace FourFiftyMl.Services;

public class DonationRulesOptions
{
    public int MinDaysBetweenDonations { get; set; } = 120;
    public int MinAge { get; set; } = 18;
    public int MaxAge { get; set; } = 60;
    public int MinWeightKg { get; set; } = 50;
}

public class AlertingOptions
{
    /// <summary>0 = alert every eligible match.</summary>
    public int CriticalMaxDonors { get; set; } = 0;
    public int UrgentMaxDonors { get; set; } = 10;
    public int PlannedMaxDonors { get; set; } = 6;
    public int EscalateAfterMinutes { get; set; } = 30;
    public int EscalateBatchSize { get; set; } = 5;
    public int ExpireHoursAfterNeededBy { get; set; } = 24;
    public string PublicBaseUrl { get; set; } = "https://localhost:5001";
}

public static class BloodGroups
{
    public static readonly BloodGroup[] All = Enum.GetValues<BloodGroup>();

    /// <summary>Red-cell compatibility: groups a patient can receive from.</summary>
    public static IReadOnlyList<BloodGroup> CanReceiveFrom(this BloodGroup recipient) => recipient switch
    {
        BloodGroup.ONegative => new[] { BloodGroup.ONegative },
        BloodGroup.OPositive => new[] { BloodGroup.OPositive, BloodGroup.ONegative },
        BloodGroup.ANegative => new[] { BloodGroup.ANegative, BloodGroup.ONegative },
        BloodGroup.APositive => new[] { BloodGroup.APositive, BloodGroup.ANegative, BloodGroup.OPositive, BloodGroup.ONegative },
        BloodGroup.BNegative => new[] { BloodGroup.BNegative, BloodGroup.ONegative },
        BloodGroup.BPositive => new[] { BloodGroup.BPositive, BloodGroup.BNegative, BloodGroup.OPositive, BloodGroup.ONegative },
        BloodGroup.ABNegative => new[] { BloodGroup.ABNegative, BloodGroup.ANegative, BloodGroup.BNegative, BloodGroup.ONegative },
        BloodGroup.ABPositive => All,
        _ => Array.Empty<BloodGroup>()
    };

    public static IReadOnlyList<BloodGroup> CanDonateTo(this BloodGroup donor) =>
        All.Where(r => r.CanReceiveFrom().Contains(donor)).ToArray();

    public static string Label(this BloodGroup g) => g.DisplayName();
    /// <summary>ASCII label for SMS (some gateways reject the Unicode minus).</summary>
    public static string SmsLabel(this BloodGroup g) => g.DisplayName().Replace('−', '-');
}

public static class EnumExtensions
{
    public static string DisplayName(this Enum value)
    {
        var member = value.GetType().GetMember(value.ToString()).FirstOrDefault();
        return member?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
    }
}

public static class PhoneUtil
{
    public const string Pattern = @"^01[3-9]\d{8}$";
    public const string Message = "Enter an 11-digit mobile number like 01712345678.";

    public static string Normalize(string? input)
    {
        var digits = new string((input ?? "").Where(char.IsDigit).ToArray());
        if (digits.StartsWith("880")) digits = digits[2..];
        return digits;
    }

    /// <summary>01712-•••-678</summary>
    public static string Mask(string? phone) =>
        string.IsNullOrEmpty(phone) || phone.Length < 8 ? "•••" : $"{phone[..5]}-•••-{phone[^3..]}";
}

public static class BdTime
{
    private static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "Asia/Dhaka", "Bangladesh Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* try next */ }
        }
        return TimeZoneInfo.CreateCustomTimeZone("BST+6", TimeSpan.FromHours(6), "Bangladesh", "Bangladesh");
    }

    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public static DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);

    public static DateTime NowLocal => ToLocal(DateTime.UtcNow);

    public static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} h ago";
        if (span.TotalDays < 30) return $"{(int)span.TotalDays} d ago";
        return ToLocal(utc).ToString("d MMM yyyy");
    }

    public static string Until(DateTime utc)
    {
        var span = utc - DateTime.UtcNow;
        if (span.TotalMinutes <= 0) return "overdue";
        if (span.TotalMinutes < 60) return $"in {(int)span.TotalMinutes} min";
        if (span.TotalHours < 48) return $"in {(int)Math.Round(span.TotalHours)} h";
        return $"in {(int)span.TotalDays} days";
    }

    public static string Format(DateTime utc, string fmt = "d MMM yyyy, h:mm tt") => ToLocal(utc).ToString(fmt);
}

public static class MapGeometry
{
    /// <summary>Map units → metres. The ward map is drawn so 145 units ≈ 500 m.</summary>
    public const double MetresPerUnit = 500.0 / 145.0;

    public static int DistanceMeters(Area? a, Area? b)
    {
        if (a == null || b == null) return 2000;
        if (a.Id == b.Id) return 150;
        var dx = a.MapX - b.MapX; var dy = a.MapY - b.MapY;
        return (int)Math.Round(Math.Sqrt(dx * dx + dy * dy) * MetresPerUnit);
    }

    public static string Format(int metres) =>
        metres < 1000 ? $"{(int)Math.Round(metres / 10.0) * 10} m" : $"{metres / 1000.0:0.0} km";

    /// <summary>Ward 48 boundary traced from the City Population map, in map units.</summary>
    public const string WardPolygon =
        "655,210 800,315 820,380 870,385 930,460 1005,485 870,630 800,700 745,735 660,770 640,810 560,820 530,840 450,880 430,860 320,570 510,520 530,470 570,450 580,420 660,420 650,370";
}
