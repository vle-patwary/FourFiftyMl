using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Controllers;

/// <summary>The signed-in donor's own page: alerts to answer, eligibility, history and profile.</summary>
[Authorize]
public class DashboardController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly EligibilityService _elig;
    private readonly RequestWorkflow _workflow;
    private readonly LookupService _lookup;
    private readonly ActivityService _activity;

    public DashboardController(ApplicationDbContext db, UserManager<ApplicationUser> users, EligibilityService elig,
        RequestWorkflow workflow, LookupService lookup, ActivityService activity)
    { _db = db; _users = users; _elig = elig; _workflow = workflow; _lookup = lookup; _activity = activity; }

    public async Task<IActionResult> Index()
    {
        var me = await _users.GetUserAsync(User);
        if (me == null) return Challenge();
        me.Area = me.AreaId == null ? null : await _db.Areas.FindAsync(me.AreaId);
        var alerts = await _db.DonorAlerts.Include(a => a.BloodRequest).ThenInclude(r => r!.Hospital)
            .Include(a => a.BloodRequest).ThenInclude(r => r!.Alerts)
            .Where(a => a.DonorId == me.Id).ToListAsync();
        var alertedIds = alerts.Select(a => a.BloodRequestId).ToList();
        var compatible = me.BloodGroup.CanDonateTo().ToList();
        var vm = new DonorDashboardViewModel
        {
            Donor = me,
            Eligibility = _elig.Check(me),
            Alerts = alerts.OrderByDescending(a => a.BloodRequest!.Status == RequestStatus.Open && a.Response == AlertResponse.Pending)
                .ThenByDescending(a => a.SentAt).Take(30).ToList(),
            Donations = (await _db.Donations.Include(d => d.BloodRequest).Where(d => d.DonorId == me.Id).ToListAsync())
                .OrderByDescending(d => d.DonatedOn).ToList(),
            OpenCompatible = (await _db.BloodRequests.Include(r => r.Hospital).Include(r => r.Alerts)
                .Where(r => r.Status == RequestStatus.Open && compatible.Contains(r.BloodGroup)).ToListAsync())
                .Where(r => !alertedIds.Contains(r.Id)).OrderBy(r => r.Urgency).ToList(),
            MinDays = _elig.Rules.MinDaysBetweenDonations
        };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Respond(int id, bool accept, string? travel, string? pickup)
    {
        var me = await _users.GetUserAsync(User);
        var alert = await _db.DonorAlerts.Include(a => a.BloodRequest).Include(a => a.Donor)
            .FirstOrDefaultAsync(a => a.Id == id && a.DonorId == me!.Id);
        if (alert == null) return NotFound();
        var error = await _workflow.RespondAsync(alert, accept, travel, pickup);
        TempData["Toast"] = error ?? (accept
            ? $"Thank you! {alert.BloodRequest!.ContactName} has your number and will call you."
            : "No problem. We'll ask someone else.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TravelReceived(int id)
    {
        var meId = _users.GetUserId(User);
        var alert = await _db.DonorAlerts.FirstOrDefaultAsync(a => a.Id == id && a.DonorId == meId
            && (a.Response == AlertResponse.Accepted || a.Response == AlertResponse.Donated));
        if (alert == null) return NotFound();
        alert.TravelReceived = true;
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Thanks, travel marked as received.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAvailability()
    {
        var me = await _users.GetUserAsync(User);
        if (me == null) return Challenge();
        me.IsAvailable = !me.IsAvailable;
        await _activity.LogAsync("info", $"{me.FullName} {(me.IsAvailable ? "resumed" : "paused")} alerts.");
        await _users.UpdateAsync(me);
        await _db.SaveChangesAsync();
        TempData["Toast"] = me.IsAvailable ? "Alerts are on. We'll SMS you when your group is needed." : "Alerts paused. Turn them back on any time.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var me = await _users.GetUserAsync(User);
        if (me == null) return Challenge();
        return View(new ProfileViewModel
        {
            FullName = me.FullName,
            Email = me.Email,
            BloodGroup = me.BloodGroup,
            Gender = me.Gender,
            DateOfBirth = me.DateOfBirth,
            WeightKg = me.WeightKg,
            AreaId = me.AreaId,
            Address = me.Address,
            LastDonationDate = me.LastDonationDate.HasValue ? BdTime.ToLocal(me.LastDonationDate.Value).Date : null,
            HealthDeclaration = me.HealthDeclaration,
            Areas = await _lookup.AreasAsync(me.AreaId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileViewModel vm)
    {
        var me = await _users.GetUserAsync(User);
        if (me == null) return Challenge();
        if (vm.LastDonationDate > DateTime.Today) ModelState.AddModelError(nameof(vm.LastDonationDate), "This date is in the future.");
        if (!ModelState.IsValid) { vm.Areas = await _lookup.AreasAsync(vm.AreaId); return View(vm); }
        me.FullName = vm.FullName.Trim(); me.Email = vm.Email; me.BloodGroup = vm.BloodGroup; me.Gender = vm.Gender;
        me.DateOfBirth = vm.DateOfBirth; me.WeightKg = vm.WeightKg; me.AreaId = vm.AreaId; me.Address = vm.Address;
        me.HealthDeclaration = vm.HealthDeclaration;
        var newLast = vm.LastDonationDate.HasValue ? BdTime.ToUtc(vm.LastDonationDate.Value.Date.AddHours(12)) : (DateTime?)null;
        if (newLast != null && (me.LastDonationDate == null || newLast > me.LastDonationDate))
            _db.Donations.Add(new Donation { DonorId = me.Id, DonatedOn = newLast.Value, Note = "Added by donor" });
        me.LastDonationDate = newLast ?? me.LastDonationDate;
        await _users.UpdateAsync(me);
        await _db.SaveChangesAsync();
        TempData["Toast"] = "Profile saved.";
        return RedirectToAction(nameof(Index));
    }
}