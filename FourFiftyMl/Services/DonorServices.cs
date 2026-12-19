using System.Text;
using FourFiftyMl.Data;
using FourFiftyMl.Hubs;
using FourFiftyMl.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FourFiftyMl.Services;

public record Eligibility(bool IsEligible, IReadOnlyList<string> Reasons, DateTime? NextEligibleOn, int? DaysSinceLast);

public class EligibilityService
{
    private readonly DonationRulesOptions _rules;
    public EligibilityService(IOptions<DonationRulesOptions> rules) => _rules = rules.Value;
    public DonationRulesOptions Rules => _rules;

    public Eligibility Check(ApplicationUser d)
    {
        var reasons = new List<string>();
        DateTime? next = null;
        int? days = null;
        if (!d.IsActive) reasons.Add("Account deactivated by admin");
        if (!d.IsAvailable) reasons.Add("Alerts paused");
        if (d.LastDonationDate is DateTime last)
        {
            days = (int)(DateTime.UtcNow - last).TotalDays;
            if (days < _rules.MinDaysBetweenDonations)
            {
                next = last.AddDays(_rules.MinDaysBetweenDonations);
                reasons.Add($"Resting: can give again in {_rules.MinDaysBetweenDonations - days} days");
            }
        }
        if (d.Age < _rules.MinAge || d.Age > _rules.MaxAge) reasons.Add($"Age must be {_rules.MinAge}–{_rules.MaxAge}");
        if (d.WeightKg < _rules.MinWeightKg) reasons.Add($"Weight under {_rules.MinWeightKg} kg");
        if (!d.HealthDeclaration) reasons.Add("Health declaration not confirmed");
        return new Eligibility(reasons.Count == 0, reasons, next, days);
    }
}

public class ActivityService
{
    private readonly ApplicationDbContext _db;
    private readonly IHubContext<NotificationHub> _hub;
    public ActivityService(ApplicationDbContext db, IHubContext<NotificationHub> hub) { _db = db; _hub = hub; }

    /// <summary>Adds a log row (saved with the caller's SaveChanges) and pushes it to admins.</summary>
    public async Task LogAsync(string kind, string message)
    {
        _db.ActivityLogs.Add(new ActivityLog { Kind = kind, Message = message });
        await _hub.Clients.Group(NotificationHub.AdminGroup).SendAsync("activity", new { kind, message, at = "just now" });
    }
}

public record DonorMatch(ApplicationUser Donor, bool ExactGroup, int DistanceMeters);

public class MatchingService
{
    private readonly ApplicationDbContext _db;
    private readonly EligibilityService _elig;
    private readonly ISmsSender _sms;
    private readonly IHubContext<NotificationHub> _hub;
    private readonly ActivityService _activity;
    private readonly AlertingOptions _opt;
    private readonly PushService _push;

    public MatchingService(ApplicationDbContext db, EligibilityService elig, ISmsSender sms,
        IHubContext<NotificationHub> hub, ActivityService activity, IOptions<AlertingOptions> opt, PushService push)
    {
        _push = push;
        _db = db; _elig = elig; _sms = sms; _hub = hub; _activity = activity; _opt = opt.Value;
    }

    /// <summary>Eligible, compatible donors ranked: exact group first, then nearest.</summary>
    public async Task<List<DonorMatch>> FindMatchesAsync(BloodGroup group, int? areaId, string? excludeUserId = null)
    {
        var compatible = group.CanReceiveFrom().ToList();
        var areas = await _db.Areas.ToListAsync();
        var target = areas.FirstOrDefault(a => a.Id == areaId);
        var donors = await _db.Users
            .Where(u => u.IsActive && u.IsAvailable && compatible.Contains(u.BloodGroup))
            .ToListAsync();
        return donors
            .Where(d => d.Id != excludeUserId && _elig.Check(d).IsEligible)
            .Select(d => new DonorMatch(d, d.BloodGroup == group,
                MapGeometry.DistanceMeters(areas.FirstOrDefault(a => a.Id == d.AreaId), target)))
            .OrderByDescending(m => m.ExactGroup).ThenBy(m => m.DistanceMeters)
            .ToList();
    }

    public int AlertCap(Urgency u) => u switch
    {
        Urgency.Critical => _opt.CriticalMaxDonors <= 0 ? int.MaxValue : _opt.CriticalMaxDonors,
        Urgency.Urgent => _opt.UrgentMaxDonors,
        _ => _opt.PlannedMaxDonors
    };

    /// <summary>Alerts up to <paramref name="max"/> not-yet-alerted matches. Saves changes.</summary>
    public async Task<int> AlertDonorsAsync(BloodRequest req, int? max = null)
    {
        var already = await _db.DonorAlerts.Where(a => a.BloodRequestId == req.Id).Select(a => a.DonorId).ToListAsync();
        var limit = max ?? Math.Max(0, AlertCap(req.Urgency) - already.Count);
        var matches = (await FindMatchesAsync(req.BloodGroup, req.AreaId, req.RequestedByUserId))
            .Where(m => !already.Contains(m.Donor.Id))
            .Take(limit)
            .ToList();
        if (matches.Count == 0) return 0;

        var hospital = req.Hospital ?? (req.HospitalId != null ? await _db.Hospitals.FindAsync(req.HospitalId) : null);
        foreach (var m in matches)
        {
            _db.DonorAlerts.Add(new DonorAlert { BloodRequestId = req.Id, DonorId = m.Donor.Id, DistanceMeters = m.DistanceMeters });
        }
        req.LastEscalatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _push.SendAsync(matches.Select(m => m.Donor.Id).ToList());

        foreach (var m in matches)
        {
            var text = BuildSms(req, hospital?.Name ?? req.HospitalOther, m);
            await _sms.SendAsync(m.Donor.PhoneNumber ?? m.Donor.UserName ?? "", text);
            await _hub.Clients.User(m.Donor.Id).SendAsync("alert", new
            {
                title = $"{req.BloodGroup.Label()} blood needed {BdTime.Until(req.NeededBy)}",
                body = $"{req.PatientName} at {hospital?.Name ?? req.HospitalOther}, {MapGeometry.Format(m.DistanceMeters)} from you.",
                urgency = req.Urgency.ToString().ToLowerInvariant()
            });
        }
        await _db.SaveChangesAsync(); // persists SMS logs
        return matches.Count;
    }

    private string BuildSms(BloodRequest r, string? hospital, DonorMatch m)
    {
        var sb = new StringBuilder();
        if (r.Urgency == Urgency.Critical) sb.Append("URGENT: ");
        sb.Append($"{r.BloodGroup.SmsLabel()} blood needed ({r.Units} bag) for {r.PatientName} at {hospital}, ");
        sb.Append($"{MapGeometry.Format(m.DistanceMeters)} from you. Needed by {BdTime.Format(r.NeededBy, "d MMM h:mm tt")}. ");
        sb.Append($"Reply: {_opt.PublicBaseUrl.TrimEnd('/')}/r/{r.TrackingCode} - Four Fifty ml");
        return sb.ToString();
    }

    /// <summary>Pushes the latest numbers for a request to its tracking page and to admins.</summary>
    public async Task BroadcastRequestAsync(BloodRequest r)
    {
        var accepted = await _db.DonorAlerts.CountAsync(a => a.BloodRequestId == r.Id &&
            (a.Response == AlertResponse.Accepted || a.Response == AlertResponse.Donated));
        var alerted = await _db.DonorAlerts.CountAsync(a => a.BloodRequestId == r.Id);
        var payload = new { code = r.TrackingCode, accepted, alerted, units = r.Units, status = r.Status.ToString() };
        await _hub.Clients.Group(NotificationHub.RequestGroup(r.TrackingCode)).SendAsync("request", payload);
        await _hub.Clients.Group(NotificationHub.AdminGroup).SendAsync("request", payload);
    }

    public async Task NotifyRequesterAccepted(BloodRequest r, ApplicationUser donor)
    {
        await _sms.SendAsync(r.ContactPhone,
            $"{donor.FullName} ({donor.BloodGroup.SmsLabel()}) will donate for {r.PatientName}. Call: {donor.PhoneNumber}. Track: {_opt.PublicBaseUrl.TrimEnd('/')}/r/{r.TrackingCode} - Four Fifty ml");
        await _activity.LogAsync("ok", $"{donor.FullName} ({donor.BloodGroup.Label()}) accepted {r.PatientName}'s request.");
    }
}