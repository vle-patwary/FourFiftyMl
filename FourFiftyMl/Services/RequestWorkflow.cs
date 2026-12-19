using FourFiftyMl.Data;
using FourFiftyMl.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FourFiftyMl.Services;

/// <summary>All state changes of a blood request go through here so public pages, donors and admins behave the same.</summary>
public class RequestWorkflow
{
    private readonly ApplicationDbContext _db;
    private readonly MatchingService _matching;
    private readonly ActivityService _activity;
    private readonly ISmsSender _sms;
    private readonly AlertingOptions _opt;

    public RequestWorkflow(ApplicationDbContext db, MatchingService matching, ActivityService activity, ISmsSender sms, IOptions<AlertingOptions> opt)
    { _db = db; _matching = matching; _activity = activity; _sms = sms; _opt = opt.Value; }

    public async Task<(BloodRequest Request, int Alerted)> CreateAsync(BloodRequest r)
    {
        r.TrackingCode = await NewCodeAsync();
        r.CreatedAt = DateTime.UtcNow;
        r.Status = RequestStatus.Open;
        _db.BloodRequests.Add(r);
        await _db.SaveChangesAsync();

        var alerted = await _matching.AlertDonorsAsync(r);
        var prefix = r.Urgency == Urgency.Critical ? "Critical " : "";
        await _activity.LogAsync("request", $"{prefix}{r.BloodGroup.Label()} request posted for {r.PatientName}. {alerted} donors alerted.");
        if (alerted < r.Units)
            await _activity.LogAsync("warn", $"Only {alerted} eligible donors can give to {r.PatientName} ({r.BloodGroup.Label()}). Consider an outside blood bank.");
        await _sms.SendAsync(r.ContactPhone,
            $"Your {r.BloodGroup.SmsLabel()} request for {r.PatientName} is live. {alerted} donors alerted. Track: {_opt.PublicBaseUrl.TrimEnd('/')}/r/{r.TrackingCode} - Four Fifty ml");
        await _db.SaveChangesAsync();
        return (r, alerted);
    }

    public async Task<string?> RespondAsync(DonorAlert alert, bool accept, string? travel = null, string? pickup = null)
    {
        var r = alert.BloodRequest ?? await _db.BloodRequests.FindAsync(alert.BloodRequestId);
        var donor = alert.Donor ?? await _db.Users.FindAsync(alert.DonorId);
        if (r == null || donor == null) return "Request not found.";
        if (r.Status != RequestStatus.Open) return "This request is already closed.";
        if (accept)
        {
            if (await IsFullAsync(r, alert.Id)) return "Enough donors have already confirmed for this request. Thank you for offering.";
            var error = await SetTravelAsync(alert, r, travel, pickup);
            if (error != null) return error;
        }
        alert.Response = accept ? AlertResponse.Accepted : AlertResponse.Declined;
        alert.RespondedAt = DateTime.UtcNow;
        alert.IsRead = true;
        if (accept)
        {
            await _matching.NotifyRequesterAccepted(r, donor);
            if (alert.Travel is TravelChoice.Fare or TravelChoice.Pickup)
                await _sms.SendAsync(r.ContactPhone, $"Travel for {donor.FullName}: {alert.TravelText}{(alert.PickupPoint == null ? "" : " from " + alert.PickupPoint)}. - Four Fifty ml");
        }
        else await _activity.LogAsync("info", $"{donor.FullName} declined {r.PatientName}'s request.");
        await _db.SaveChangesAsync();
        await _matching.BroadcastRequestAsync(r);
        return null;
    }

    /// <summary>A compatible, eligible donor who wasn't alerted offers to donate from the request page.</summary>
    public async Task<string?> VolunteerAsync(BloodRequest r, ApplicationUser donor, EligibilityService elig, string? travel = null, string? pickup = null)
    {
        if (r.Status != RequestStatus.Open) return "This request is already closed.";
        if (!r.BloodGroup.CanReceiveFrom().Contains(donor.BloodGroup)) return $"{donor.BloodGroup.Label()} can't be given to a {r.BloodGroup.Label()} patient.";
        var e = elig.Check(donor);
        if (!e.IsEligible) return string.Join(". ", e.Reasons);
        var alert = await _db.DonorAlerts.FirstOrDefaultAsync(a => a.BloodRequestId == r.Id && a.DonorId == donor.Id);
        if (await IsFullAsync(r, alert?.Id ?? 0)) return "Enough donors have already confirmed for this request. Thank you for offering.";
        if (alert == null)
        {
            var areas = await _db.Areas.ToListAsync();
            alert = new DonorAlert
            {
                BloodRequestId = r.Id,
                DonorId = donor.Id,
                DistanceMeters = MapGeometry.DistanceMeters(areas.FirstOrDefault(a => a.Id == donor.AreaId), areas.FirstOrDefault(a => a.Id == r.AreaId))
            };
            _db.DonorAlerts.Add(alert);
        }
        alert.BloodRequest = r; alert.Donor = donor;
        return await RespondAsync(alert, true, travel, pickup);
    }

    /// <summary>True when other donors have already confirmed all the bags needed.</summary>
    public async Task<bool> IsFullAsync(BloodRequest r, int exceptAlertId) =>
        await _db.DonorAlerts.CountAsync(a => a.BloodRequestId == r.Id && a.Id != exceptAlertId
            && (a.Response == AlertResponse.Accepted || a.Response == AlertResponse.Donated)) >= r.Units;

    /// <summary>Fares for the request's hospital, falling back to the default list.</summary>
    public async Task<List<HospitalFare>> FaresAsync(int? hospitalId)
    {
        var list = await _db.HospitalFares.Where(f => f.HospitalId == hospitalId).OrderBy(f => f.OneWay).ToListAsync();
        if (list.Count == 0 && hospitalId != null) return await FaresAsync(null);
        return list;
    }

    /// <summary>travel is "none", "pickup" or "fare:{id}". The amount always comes from the database.</summary>
    private async Task<string?> SetTravelAsync(DonorAlert alert, BloodRequest r, string? travel, string? pickup)
    {
        if (travel == null && (r.OffersFare || r.OffersPickup))
            return "Please open Details and choose how you will travel before saying yes.";
        alert.Transport = null; alert.FareAmount = 0; alert.PickupPoint = null; alert.TravelReceived = false;
        if (travel == "pickup" && r.OffersPickup)
        {
            if (string.IsNullOrWhiteSpace(pickup)) return "Please write where you should be picked up.";
            alert.Travel = TravelChoice.Pickup;
            alert.PickupPoint = pickup.Trim()[..Math.Min(100, pickup.Trim().Length)];
        }
        else if (travel?.StartsWith("fare:") == true && r.OffersFare)
        {
            var fare = (await FaresAsync(r.HospitalId)).FirstOrDefault(f => travel == $"fare:{f.Id}" && r.OffersTransport(f.Transport));
            if (fare == null) return "That fare option is no longer available.";
            alert.Travel = TravelChoice.Fare; alert.Transport = fare.Transport; alert.FareAmount = fare.OneWay * 2;
        }
        else alert.Travel = TravelChoice.NoFare;
        return null;
    }

    /// <summary>Closes the request. Donors in <paramref name="donatedIds"/> get a Donation record and start their rest period.</summary>
    public async Task FulfillAsync(BloodRequest r, IEnumerable<string> donatedIds, IEnumerable<int>? cameAlertIds = null)
    {
        var came = (cameAlertIds ?? Array.Empty<int>()).ToHashSet();
        var ids = donatedIds.ToHashSet();
        var alerts = await _db.DonorAlerts.Include(a => a.Donor).Where(a => a.BloodRequestId == r.Id).ToListAsync();
        var hospital = r.Hospital ?? (r.HospitalId != null ? await _db.Hospitals.FindAsync(r.HospitalId) : null);
        var names = new List<string>();
        foreach (var a in alerts.Where(a => ids.Contains(a.DonorId) && a.Donor != null))
        {
            a.Response = AlertResponse.Donated;
            a.RespondedAt ??= DateTime.UtcNow;
            if (a.Travel == TravelChoice.Fare) a.FareDueAt = DateTime.UtcNow;
            a.Donor!.LastDonationDate = DateTime.UtcNow;
            _db.Donations.Add(new Donation { DonorId = a.DonorId, BloodRequestId = r.Id, Place = hospital?.Name ?? r.HospitalOther });
            await _sms.SendAsync(a.Donor.PhoneNumber ?? "", $"Thank you, {a.Donor.FullName}! Your donation for {r.PatientName} is recorded. You can donate again after 120 days. - Four Fifty ml");
            names.Add(a.Donor.FullName);
        }
        // Donors who came but weren't needed: no donation or rest period, but their fare is still due.
        foreach (var a in alerts.Where(a => came.Contains(a.Id) && a.Response == AlertResponse.Accepted && a.Travel == TravelChoice.Fare))
            a.FareDueAt = DateTime.UtcNow;
        r.Status = RequestStatus.Fulfilled;
        r.ClosedAt = DateTime.UtcNow;
        await _activity.LogAsync("ok", names.Count > 0
            ? $"{r.PatientName}'s {r.BloodGroup.Label()} request fulfilled. Thanks to {string.Join(", ", names)}."
            : $"{r.PatientName}'s {r.BloodGroup.Label()} request marked fulfilled.");
        await _db.SaveChangesAsync();
        await _matching.BroadcastRequestAsync(r);
    }

    public async Task CancelAsync(BloodRequest r, string by)
    {
        r.Status = RequestStatus.Cancelled;
        r.ClosedAt = DateTime.UtcNow;
        var pending = await _db.DonorAlerts.Include(a => a.Donor)
            .Where(a => a.BloodRequestId == r.Id && a.Response == AlertResponse.Accepted).ToListAsync();
        foreach (var a in pending.Where(a => a.Donor != null))
            await _sms.SendAsync(a.Donor!.PhoneNumber ?? "", $"Update: blood is no longer needed for {r.PatientName}. Thank you for offering.{(a.Travel == TravelChoice.Fare ? " If you already set out, the family should still pay your fare." : "")} - Four Fifty ml");
        await _activity.LogAsync("info", $"{r.PatientName}'s request was cancelled by {by}.");
        await _db.SaveChangesAsync();
        await _matching.BroadcastRequestAsync(r);
    }

    public string ShareText(BloodRequest r) =>
        $"জরুরি রক্ত প্রয়োজন | Blood needed\n" +
        $"Group: {r.BloodGroup.Label()} · {r.Units} bag(s)\n" +
        $"Patient: {r.PatientName} ({r.Reason})\n" +
        $"Hospital: {r.HospitalName}\n" +
        $"Needed by: {BdTime.Format(r.NeededBy)}\n" +
        $"Contact: {r.ContactName} {r.ContactPhone}\n" +
        $"{_opt.PublicBaseUrl.TrimEnd('/')}/r/{r.TrackingCode}\n" +
        "Four Fifty ml · Ward 48, Gazipur City Corporation";

    private async Task<string> NewCodeAsync()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        while (true)
        {
            var code = "450" + new string(Enumerable.Range(0, 5).Select(_ => chars[Random.Shared.Next(chars.Length)]).ToArray());
            if (!await _db.BloodRequests.AnyAsync(r => r.TrackingCode == code)) return code;
        }
    }
}