using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FourFiftyMl.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = DbSeeder.AdminRole)]
public abstract class AdminBase : Controller { }

public class DashboardController : AdminBase
{
    private readonly ApplicationDbContext _db;
    private readonly EligibilityService _elig;
    private readonly LookupService _lookup;
    private readonly EscalationService _esc;

    public DashboardController(ApplicationDbContext db, EligibilityService elig, LookupService lookup, EscalationService esc)
    { _db = db; _elig = elig; _lookup = lookup; _esc = esc; }

    public async Task<IActionResult> Index()
    {
        var now = DateTime.UtcNow;
        var since30 = now.AddDays(-30);
        var donors = await _db.Users.Where(u => u.IsActive).ToListAsync();
        var areas = await _db.Areas.ToListAsync();
        var requests = await _db.BloodRequests.Include(r => r.Alerts).Include(r => r.Hospital).Include(r => r.Area).ToListAsync();
        var alerts = await _db.DonorAlerts.Where(a => a.SentAt >= since30).ToListAsync();
        var sms = await _db.SmsLogs.Where(s => s.At >= now.Date).ToListAsync();
        var open = requests.Where(r => r.Status == RequestStatus.Open).ToList();

        var days = Enumerable.Range(0, 14).Select(i => now.Date.AddDays(i - 13)).ToList();
        var firstAccept = requests.Where(r => r.CreatedAt >= since30)
            .Select(r => r.Alerts.Where(a => a.RespondedAt != null && a.Response is AlertResponse.Accepted or AlertResponse.Donated)
                .Select(a => (a.RespondedAt!.Value - r.CreatedAt).TotalMinutes).DefaultIfEmpty(-1).Min())
            .Where(m => m >= 0).OrderBy(m => m).ToList();

        var vm = new AdminDashboardViewModel
        {
            Donors = donors.Count,
            EligibleNow = donors.Count(d => _elig.Check(d).IsEligible),
            NewDonors30 = donors.Count(d => d.CreatedAt >= since30),
            Unverified = donors.Count(d => !d.IsVerified),
            OpenRequests = open.Count,
            CriticalOpen = open.Count(r => r.Urgency == Urgency.Critical),
            Fulfilled30 = requests.Count(r => r.Status == RequestStatus.Fulfilled && r.ClosedAt >= since30),
            Bags30 = await _db.Donations.Where(d => d.DonatedOn >= since30).SumAsync(d => (int?)d.Units) ?? 0,
            SmsToday = sms.Count,
            SmsFailedToday = sms.Count(s => !s.Success),
            ResponseRate = alerts.Count == 0 ? null : alerts.Count(a => a.Response != AlertResponse.Pending) * 100.0 / alerts.Count,
            MedianMinutesToFirstAccept = firstAccept.Count == 0 ? null : firstAccept[firstAccept.Count / 2],
            DayLabels = days.Select(d => BdTime.ToLocal(d).ToString("d MMM")).ToList(),
            PostedPerDay = days.Select(d => requests.Count(r => r.CreatedAt.Date == d)).ToList(),
            FulfilledPerDay = days.Select(d => requests.Count(r => r.Status == RequestStatus.Fulfilled && r.ClosedAt?.Date == d)).ToList(),
            Stock = _lookup.Stock(donors),
            ByArea = areas.Select(a => (a.Name, donors.Count(d => d.AreaId == a.Id), donors.Count(d => d.AreaId == a.Id && _elig.Check(d).IsEligible))).ToList(),
            Accepted = alerts.Count(a => a.Response is AlertResponse.Accepted or AlertResponse.Donated),
            Declined = alerts.Count(a => a.Response == AlertResponse.Declined),
            NoReply = alerts.Count(a => a.Response == AlertResponse.Pending),
            Open = open.OrderBy(r => r.Urgency).ThenBy(r => r.NeededBy).ToList(),
            Activity = await _db.ActivityLogs.OrderByDescending(a => a.At).Take(15).ToListAsync(),
            TopDonors = (await _db.Donations.GroupBy(d => d.DonorId).Select(g => new { g.Key, C = g.Count() })
                .OrderByDescending(x => x.C).Take(5).ToListAsync())
                .Select(x => (donors.FirstOrDefault(d => d.Id == x.Key)!, x.C)).Where(x => x.Item1 != null).ToList()
        };
        return View(vm);
    }

    /// <summary>Run the escalation / expiry job now instead of waiting for the 5-minute timer.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunEscalation()
    {
        await _esc.RunOnceAsync();
        TempData["Toast"] = "Escalation check done.";
        return RedirectToAction(nameof(Index));
    }
}

public class RequestsController : AdminBase
{
    private readonly ApplicationDbContext _db;
    private readonly RequestWorkflow _workflow;
    private readonly MatchingService _matching;

    [HttpGet]
    public async Task<IActionResult> Unpaid() =>
        View(await _db.DonorAlerts.Include(a => a.Donor).Include(a => a.BloodRequest)
            .Where(a => a.FareDueAt != null && a.Travel == TravelChoice.Fare && (a.FamilyPaidAt == null || !a.TravelReceived))
            .OrderBy(a => a.FareDueAt ?? a.RespondedAt).ToListAsync());

    /// <summary>Frees a place when a donor who said yes is not coming.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReleaseAlert(int alertId)
    {
        var a = await _db.DonorAlerts.FindAsync(alertId);
        if (a == null || a.Response != AlertResponse.Accepted) return NotFound();
        a.Response = AlertResponse.Declined;
        a.Travel = TravelChoice.NotChosen; a.FareAmount = 0; a.Transport = null; a.PickupPoint = null;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Donor released. Others can now accept.";
        return RedirectToAction(nameof(Details), new { id = a.BloodRequestId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SettleFare(int alertId)
    {
        var a = await _db.DonorAlerts.FindAsync(alertId);
        if (a == null) return NotFound();
        a.FamilyPaidAt ??= DateTime.UtcNow;
        a.TravelReceived = true;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Fare marked as settled.";
        return RedirectToAction(nameof(Unpaid));
    }

    public RequestsController(ApplicationDbContext db, RequestWorkflow workflow, MatchingService matching)
    { _db = db; _workflow = workflow; _matching = matching; }

    /// <summary>Records the tap, then opens WhatsApp with a ready message.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> WhatsApp(int alertId)
    {
        var a = await _db.DonorAlerts.Include(x => x.Donor).Include(x => x.BloodRequest!).ThenInclude(r => r.Hospital)
            .FirstOrDefaultAsync(x => x.Id == alertId);
        var phone = a?.Donor?.PhoneNumber?.Replace(" ", "").Replace("-", "").TrimStart('+');
        if (a?.BloodRequest == null || string.IsNullOrEmpty(phone)) return NotFound();
        if (phone.StartsWith("01")) phone = "88" + phone;

        var r = a.BloodRequest;
        var link = Url.Action("Track", "Requests", new { area = "", code = r.TrackingCode }, Request.Scheme);
        var text = $"{r.Urgency}: {r.BloodGroup.Label()} blood needed at {r.HospitalName} by {BdTime.Format(r.NeededBy)}. " +
                   $"Can you donate? Please sign in and accept here: {link} - Four Fifty ml";
        a.WhatsAppSentAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Redirect($"https://wa.me/{phone}?text={Uri.EscapeDataString(text)}");
    }

    public async Task<IActionResult> Index(RequestStatus? status, BloodGroup? group, string? q)
    {
        var all = _db.BloodRequests.Include(r => r.Hospital).Include(r => r.Area).Include(r => r.Alerts).AsQueryable();
        var counts = await all.GroupBy(r => r.Status).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
        if (status != null) all = all.Where(r => r.Status == status);
        if (group != null) all = all.Where(r => r.BloodGroup == group);
        if (!string.IsNullOrWhiteSpace(q)) all = all.Where(r => r.PatientName.Contains(q) || r.TrackingCode.Contains(q) || r.ContactPhone.Contains(q));
        var items = (await all.ToListAsync()).OrderBy(r => r.Status).ThenBy(r => r.Urgency).ThenByDescending(r => r.CreatedAt).Take(200).ToList();
        return View(new AdminRequestListViewModel { Items = items, Status = status, Group = group, Q = q, Counts = counts });
    }

    public async Task<IActionResult> Details(int id)
    {
        var r = await Load(id);
        if (r == null) return NotFound();
        var matches = r.Status == RequestStatus.Open
            ? (await _matching.FindMatchesAsync(r.BloodGroup, r.AreaId)).Where(m => r.Alerts.All(a => a.DonorId != m.Donor.Id)).ToList()
            : new List<DonorMatch>();
        return View(new AdminRequestDetailsViewModel { Request = r, NotYetAlerted = matches, ShareText = _workflow.ShareText(r) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AlertMore(int id, int count = 5)
    {
        var r = await Load(id);
        if (r == null || r.Status != RequestStatus.Open) return NotFound();
        var n = await _matching.AlertDonorsAsync(r, Math.Clamp(count, 1, 50));
        TempData["Toast"] = n > 0 ? $"SMS sent to {n} more donor{(n == 1 ? "" : "s")}." : "No more eligible donors to alert.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Fulfil(int id, string[]? donated, int[]? came)
    {
        var r = await Load(id);
        if (r == null || r.Status != RequestStatus.Open) return NotFound();
        await _workflow.FulfillAsync(r, donated ?? Array.Empty<string>(), came);
        TempData["Toast"] = "Request marked fulfilled. Donors who gave now rest for 120 days.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var r = await Load(id);
        if (r == null || r.Status != RequestStatus.Open) return NotFound();
        await _workflow.CancelAsync(r, "the coordinator");
        TempData["Toast"] = "Request cancelled.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetUrgency(int id, Urgency urgency)
    {
        var r = await Load(id);
        if (r == null) return NotFound();
        r.Urgency = urgency;
        await _db.SaveChangesAsync();
        if (urgency == Urgency.Critical && r.Status == RequestStatus.Open) await _matching.AlertDonorsAsync(r);
        TempData["Toast"] = $"Urgency set to {urgency}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<BloodRequest?> Load(int id) => _db.BloodRequests.Include(r => r.Hospital).Include(r => r.Area)
        .Include(r => r.Alerts).ThenInclude(a => a.Donor).ThenInclude(d => d!.Area).FirstOrDefaultAsync(r => r.Id == id);
}

public class DonorsController : AdminBase
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly EligibilityService _elig;
    private readonly LookupService _lookup;
    private readonly ActivityService _activity;

    public DonorsController(ApplicationDbContext db, UserManager<ApplicationUser> users, EligibilityService elig, LookupService lookup, ActivityService activity)
    { _db = db; _users = users; _elig = elig; _lookup = lookup; _activity = activity; }

    public async Task<IActionResult> Index(AdminDonorListViewModel vm)
    {
        var q = _db.Users.Include(u => u.Area).AsQueryable();
        if (vm.Group != null) q = q.Where(u => u.BloodGroup == vm.Group);
        if (vm.AreaId != null) q = q.Where(u => u.AreaId == vm.AreaId);
        if (!string.IsNullOrWhiteSpace(vm.Q)) q = q.Where(u => u.FullName.Contains(vm.Q) || u.PhoneNumber!.Contains(vm.Q));
        if (vm.Filter == "unverified") q = q.Where(u => !u.IsVerified && u.IsActive);
        if (vm.Filter == "inactive") q = q.Where(u => !u.IsActive);
        var admins = (await _users.GetUsersInRoleAsync(DbSeeder.AdminRole)).Select(u => u.Id).ToHashSet();
        var list = (await q.ToListAsync()).Select(d => (d, _elig.Check(d), admins.Contains(d.Id))).ToList();
        list = vm.Filter switch
        {
            "eligible" => list.Where(x => x.Item2.IsEligible).ToList(),
            "resting" => list.Where(x => x.Item2.NextEligibleOn != null).ToList(),
            "paused" => list.Where(x => !x.d.IsAvailable).ToList(),
            _ => list
        };
        vm.TotalMatching = list.Count;
        vm.Page = Math.Clamp(vm.Page, 1, vm.Pages);
        vm.Items = list.OrderBy(x => x.d.FullName).Skip((vm.Page - 1) * vm.PageSize).Take(vm.PageSize).ToList();
        vm.Areas = await _lookup.AreasAsync(vm.AreaId);
        return View(vm);
    }

    public async Task<IActionResult> Details(string id, string? temp = null)
    {
        var d = await _db.Users.Include(u => u.Area).FirstOrDefaultAsync(u => u.Id == id);
        if (d == null) return NotFound();
        return View(new AdminDonorDetailsViewModel
        {
            Donor = d,
            Eligibility = _elig.Check(d),
            IsAdmin = await _users.IsInRoleAsync(d, DbSeeder.AdminRole),
            TempPassword = temp,
            Alerts = (await _db.DonorAlerts.Include(a => a.BloodRequest).Where(a => a.DonorId == id).ToListAsync()).OrderByDescending(a => a.SentAt).Take(25).ToList(),
            Donations = (await _db.Donations.Include(x => x.BloodRequest).Where(x => x.DonorId == id).ToListAsync()).OrderByDescending(x => x.DonatedOn).ToList()
        });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var d = await _users.FindByIdAsync(id);
        if (d == null) return NotFound();
        return View(new AdminDonorEditViewModel
        {
            Id = d.Id,
            FullName = d.FullName,
            Email = d.Email,
            Phone = d.PhoneNumber ?? "",
            BloodGroup = d.BloodGroup,
            Gender = d.Gender,
            DateOfBirth = d.DateOfBirth,
            WeightKg = d.WeightKg,
            AreaId = d.AreaId,
            Address = d.Address,
            LastDonationDate = d.LastDonationDate.HasValue ? BdTime.ToLocal(d.LastDonationDate.Value).Date : null,
            HealthDeclaration = d.HealthDeclaration,
            IsAvailable = d.IsAvailable,
            IsVerified = d.IsVerified,
            Areas = await _lookup.AreasAsync(d.AreaId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(AdminDonorEditViewModel vm)
    {
        var d = await _users.FindByIdAsync(vm.Id);
        if (d == null) return NotFound();
        vm.Phone = PhoneUtil.Normalize(vm.Phone);
        ModelState.Remove(nameof(vm.Phone));
        if (!System.Text.RegularExpressions.Regex.IsMatch(vm.Phone, PhoneUtil.Pattern)) ModelState.AddModelError(nameof(vm.Phone), PhoneUtil.Message);
        var other = await _users.FindByNameAsync(vm.Phone);
        if (other != null && other.Id != d.Id) ModelState.AddModelError(nameof(vm.Phone), "Another donor already uses this number.");
        if (!ModelState.IsValid) { vm.Areas = await _lookup.AreasAsync(vm.AreaId); return View(vm); }

        d.FullName = vm.FullName.Trim(); d.Email = vm.Email; d.BloodGroup = vm.BloodGroup; d.Gender = vm.Gender;
        d.DateOfBirth = vm.DateOfBirth.Date; d.WeightKg = vm.WeightKg; d.AreaId = vm.AreaId; d.Address = vm.Address;
        d.HealthDeclaration = vm.HealthDeclaration; d.IsAvailable = vm.IsAvailable; d.IsVerified = vm.IsVerified;
        d.LastDonationDate = vm.LastDonationDate.HasValue ? BdTime.ToUtc(vm.LastDonationDate.Value.Date.AddHours(12)) : null;
        if (d.UserName != vm.Phone) { d.UserName = vm.Phone; d.PhoneNumber = vm.Phone; }
        var res = await _users.UpdateAsync(d);
        if (!res.Succeeded)
        {
            foreach (var e in res.Errors) ModelState.AddModelError("", e.Description);
            vm.Areas = await _lookup.AreasAsync(vm.AreaId);
            return View(vm);
        }
        await _activity.LogAsync("info", $"Admin updated donor {d.FullName}.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Donor saved.";
        return RedirectToAction(nameof(Details), new { id = d.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(string id)
    {
        var d = await _users.FindByIdAsync(id);
        if (d == null) return NotFound();
        d.IsVerified = !d.IsVerified;
        await _users.UpdateAsync(d);
        TempData["Toast"] = d.IsVerified ? "Donor verified." : "Verification removed.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(string id)
    {
        var d = await _users.FindByIdAsync(id);
        if (d == null) return NotFound();
        if (d.Id == _users.GetUserId(User)) { TempData["Toast"] = "You can't deactivate your own account."; return RedirectToAction(nameof(Details), new { id }); }
        d.IsActive = !d.IsActive;
        await _users.UpdateAsync(d);
        await _activity.LogAsync("warn", $"{d.FullName} was {(d.IsActive ? "reactivated" : "deactivated")} by an admin.");
        await _db.SaveChangesAsync();
        TempData["Toast"] = d.IsActive ? "Donor reactivated." : "Donor deactivated. They won't be alerted or able to sign in.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAdmin(string id)
    {
        var d = await _users.FindByIdAsync(id);
        if (d == null) return NotFound();
        if (d.Id == _users.GetUserId(User)) { TempData["Toast"] = "You can't change your own admin role."; return RedirectToAction(nameof(Details), new { id }); }
        if (await _users.IsInRoleAsync(d, DbSeeder.AdminRole)) await _users.RemoveFromRoleAsync(d, DbSeeder.AdminRole);
        else await _users.AddToRoleAsync(d, DbSeeder.AdminRole);
        TempData["Toast"] = "Role updated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Forgotten password: generates a temporary one for the coordinator to pass on.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string id)
    {
        var d = await _users.FindByIdAsync(id);
        if (d == null) return NotFound();
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        var temp = new string(Enumerable.Range(0, 8).Select(_ => chars[Random.Shared.Next(chars.Length)]).ToArray());
        var token = await _users.GeneratePasswordResetTokenAsync(d);
        var res = await _users.ResetPasswordAsync(d, token, temp);
        if (!res.Succeeded) { TempData["Toast"] = "Could not reset: " + res.Errors.First().Description; return RedirectToAction(nameof(Details), new { id }); }
        await _activity.LogAsync("info", $"Password reset for {d.FullName}.");
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id, temp });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordDonation(RecordDonationViewModel vm)
    {
        var d = await _users.FindByIdAsync(vm.DonorId);
        if (d == null) return NotFound();
        if (!ModelState.IsValid || vm.DonatedOn > DateTime.Today) { TempData["Toast"] = "Enter a valid donation date."; return RedirectToAction(nameof(Details), new { id = d.Id }); }
        var when = BdTime.ToUtc(vm.DonatedOn.Date.AddHours(12));
        _db.Donations.Add(new Donation { DonorId = d.Id, DonatedOn = when, Place = vm.Place, Note = vm.Note });
        if (d.LastDonationDate == null || when > d.LastDonationDate) d.LastDonationDate = when;
        await _activity.LogAsync("ok", $"Donation recorded for {d.FullName}.");
        await _users.UpdateAsync(d);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Donation recorded.";
        return RedirectToAction(nameof(Details), new { id = d.Id });
    }
}

public class AreasController : AdminBase
{
    private readonly ApplicationDbContext _db;
    public AreasController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        ViewBag.DonorCounts = await _db.Users.Where(u => u.AreaId != null).GroupBy(u => u.AreaId!.Value).ToDictionaryAsync(g => g.Key, g => g.Count());
        return View(await _db.Areas.OrderBy(a => a.Name).ToListAsync());
    }

    [HttpGet] public IActionResult Create() => View("Edit", new Area { MapX = 650, MapY = 550 });

    [HttpGet]
    public async Task<IActionResult> Edit(int id) => await _db.Areas.FindAsync(id) is { } a ? View(a) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Area a)
    {
        if (!ModelState.IsValid) return View(a);
        if (a.Id == 0) _db.Areas.Add(a); else _db.Areas.Update(a);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Block saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var a = await _db.Areas.FindAsync(id);
        if (a == null) return NotFound();
        if (await _db.Users.AnyAsync(u => u.AreaId == id) || await _db.BloodRequests.AnyAsync(r => r.AreaId == id))
        {
            a.IsActive = false;
            TempData["Toast"] = "Block is in use, so it was hidden instead of deleted.";
        }
        else { _db.Areas.Remove(a); TempData["Toast"] = "Block deleted."; }
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}

public class HospitalsController : AdminBase
{
    private readonly ApplicationDbContext _db;
    public HospitalsController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index() => View(await _db.Hospitals.OrderBy(h => h.DistanceKm ?? 999).ToListAsync());

    [HttpGet] public IActionResult Create() => View("Edit", new Hospital());

    // id empty = default fares for "Other" hospitals
    [HttpGet]
    public async Task<IActionResult> Fares(int? id)
    {
        ViewBag.HospitalId = id;
        ViewBag.Name = id == null ? "Other hospitals (default)" : (await _db.Hospitals.FindAsync(id))?.Name;
        return View(await _db.HospitalFares.Where(f => f.HospitalId == id).OrderBy(f => f.OneWay).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveFare(int? id, TransportType transport, int oneWay)
    {
        if (oneWay is < 1 or > 5000 || !Enum.IsDefined(transport)) TempData["Toast"] = "Enter a fare from 1 to 5000 Tk.";
        else
        {
            var fare = await _db.HospitalFares.FirstOrDefaultAsync(f => f.HospitalId == id && f.Transport == transport);
            if (fare == null) _db.HospitalFares.Add(fare = new HospitalFare { HospitalId = id, Transport = transport });
            fare.OneWay = oneWay;
            await _db.SaveChangesAsync();
            TempData["Toast"] = "Fare saved.";
        }
        return RedirectToAction(nameof(Fares), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteFare(int fareId)
    {
        var fare = await _db.HospitalFares.FindAsync(fareId);
        if (fare == null) return NotFound();
        _db.HospitalFares.Remove(fare);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Fares), new { id = fare.HospitalId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id) => await _db.Hospitals.FindAsync(id) is { } h ? View(h) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Hospital h)
    {
        if (!ModelState.IsValid) return View(h);
        if (h.Id == 0) _db.Hospitals.Add(h); else _db.Hospitals.Update(h);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Hospital saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var h = await _db.Hospitals.FindAsync(id);
        if (h == null) return NotFound();
        if (await _db.BloodRequests.AnyAsync(r => r.HospitalId == id)) { h.IsActive = false; TempData["Toast"] = "Hospital has requests, so it was hidden instead of deleted."; }
        else { _db.Hospitals.Remove(h); TempData["Toast"] = "Hospital deleted."; }
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}

public class LogsController : AdminBase
{
    private readonly ApplicationDbContext _db;
    private readonly IOptions<SmsOptions> _sms;
    public LogsController(ApplicationDbContext db, IOptions<SmsOptions> sms) { _db = db; _sms = sms; }

    public async Task<IActionResult> Index(string tab = "activity", int page = 1)
    {
        const int size = 40;
        page = Math.Max(1, page);
        var vm = new LogsViewModel { Tab = tab, Page = page, SmsProvider = _sms.Value.Provider };
        if (tab == "sms")
        {
            var rows = await _db.SmsLogs.OrderByDescending(s => s.Id).Skip((page - 1) * size).Take(size + 1).ToListAsync();
            vm.HasMore = rows.Count > size; vm.Sms = rows.Take(size).ToList();
        }
        else
        {
            var rows = await _db.ActivityLogs.OrderByDescending(s => s.Id).Skip((page - 1) * size).Take(size + 1).ToListAsync();
            vm.HasMore = rows.Count > size; vm.Activity = rows.Take(size).ToList();
        }
        return View(vm);
    }
}