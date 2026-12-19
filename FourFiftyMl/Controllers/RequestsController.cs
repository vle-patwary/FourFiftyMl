using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Controllers;

public class RequestsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly RequestWorkflow _workflow;
    private readonly MatchingService _matching;
    private readonly LookupService _lookup;
    private readonly EligibilityService _elig;
    private readonly UserManager<ApplicationUser> _users;

    public RequestsController(ApplicationDbContext db, RequestWorkflow workflow, MatchingService matching,
        LookupService lookup, EligibilityService elig, UserManager<ApplicationUser> users)
    { _db = db; _workflow = workflow; _matching = matching; _lookup = lookup; _elig = elig; _users = users; }

    public async Task<IActionResult> Index(string status = "open", BloodGroup? group = null)
    {
        var q = _db.BloodRequests.Include(r => r.Hospital).Include(r => r.Area).Include(r => r.Alerts).AsQueryable();
        q = status == "closed"
            ? q.Where(r => r.Status == RequestStatus.Fulfilled)
            : q.Where(r => r.Status == RequestStatus.Open);
        if (group != null) q = q.Where(r => r.BloodGroup == group);
        var list = await q.ToListAsync();
        list = status == "closed"
            ? list.OrderByDescending(r => r.ClosedAt).Take(30).ToList()
            : list.OrderBy(r => r.Urgency).ThenBy(r => r.NeededBy).ToList();
        ViewBag.Status = status;
        ViewBag.Group = group;
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Create(BloodGroup? group = null)
    {
        var vm = new RequestCreateViewModel { BloodGroup = group };
        var me = await _users.GetUserAsync(User);
        if (me != null) { vm.ContactName = me.FullName; vm.ContactPhone = me.PhoneNumber ?? ""; vm.AreaId = me.AreaId; }
        await FillAsync(vm);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("post-request")]
    public async Task<IActionResult> Create(RequestCreateViewModel vm)
    {
        vm.ContactPhone = PhoneUtil.Normalize(vm.ContactPhone);
        ModelState.Remove(nameof(vm.ContactPhone));
        if (!System.Text.RegularExpressions.Regex.IsMatch(vm.ContactPhone, PhoneUtil.Pattern))
            ModelState.AddModelError(nameof(vm.ContactPhone), PhoneUtil.Message);
        if (vm.HospitalId == null && string.IsNullOrWhiteSpace(vm.HospitalOther))
            ModelState.AddModelError(nameof(vm.HospitalId), "Choose a hospital or type its name.");
        var neededUtc = BdTime.ToUtc(vm.NeededBy);
        if (neededUtc < DateTime.UtcNow.AddMinutes(-30))
            ModelState.AddModelError(nameof(vm.NeededBy), "The time needed is already past.");
        if (!ModelState.IsValid) { await FillAsync(vm); return View(vm); }

        var me = await _users.GetUserAsync(User);
        var (r, alerted) = await _workflow.CreateAsync(new BloodRequest
        {
            PatientName = vm.PatientName.Trim(),
            PatientAge = vm.PatientAge,
            BloodGroup = vm.BloodGroup!.Value,
            Units = vm.Units,
            OfferedTransports = vm.Transports.Where(t => Enum.IsDefined(typeof(TransportType), t)).Aggregate(0, (m, t) => m | (1 << t)),
            OffersFare = vm.Transports.Any(t => Enum.IsDefined(typeof(TransportType), t)),
            OffersPickup = vm.OffersPickup,
            Urgency = vm.Urgency,
            HospitalId = vm.HospitalId,
            HospitalOther = vm.HospitalId == null ? vm.HospitalOther?.Trim() : null,
            AreaId = vm.AreaId,
            Reason = vm.Reason,
            NeededBy = neededUtc,
            ContactName = vm.ContactName.Trim(),
            ContactPhone = vm.ContactPhone,
            Note = vm.Note?.Trim(),
            RequestedByUserId = me?.Id
        });
        TempData["Toast"] = $"Request posted. {alerted} matching donor{(alerted == 1 ? "" : "s")} alerted by SMS.";
        TempData["Owner"] = r.TrackingCode;
        return RedirectToAction(nameof(Track), new { code = r.TrackingCode });
    }

    /// <summary>Live preview for the request form: how many donors match and who is alerted first.</summary>
    [HttpGet]
    public async Task<IActionResult> Preview(BloodGroup group, int? areaId, Urgency urgency = Urgency.Urgent)
    {
        var matches = await _matching.FindMatchesAsync(group, areaId);
        var areas = await _db.Areas.ToDictionaryAsync(a => a.Id, a => a.Name);
        var cap = _matching.AlertCap(urgency);
        return Json(new
        {
            count = matches.Count,
            willAlert = Math.Min(cap, matches.Count),
            canReceiveFrom = group.CanReceiveFrom().Select(g => g.Label()),
            top = matches.Take(5).Select(m => new
            {
                name = m.Donor.FullName,
                group = m.Donor.BloodGroup.Label(),
                area = m.Donor.AreaId is int id && areas.TryGetValue(id, out var n) ? n : "",
                distance = MapGeometry.Format(m.DistanceMeters)
            })
        });
    }

    [HttpGet]
    public async Task<IActionResult> Track(string code)
    {
        var r = await LoadAsync(code);
        if (r == null) return NotFound();
        var vm = new TrackViewModel
        {
            Request = r,
            IsOwnerView = TempData.Peek("Owner") as string == r.TrackingCode,
            ShareText = _workflow.ShareText(r)
        };
        var me = await _users.GetUserAsync(User);
        if (me != null)
        {
            vm.MyAlert = r.Alerts.FirstOrDefault(a => a.DonorId == me.Id);
            if (vm.MyAlert == null && r.Status == RequestStatus.Open)
            {
                if (!r.BloodGroup.CanReceiveFrom().Contains(me.BloodGroup))
                    vm.VolunteerBlockedReason = $"Your group ({me.BloodGroup.Label()}) can't be given to a {r.BloodGroup.Label()} patient.";
                else
                {
                    var e = _elig.Check(me);
                    vm.CanVolunteer = e.IsEligible;
                    if (!e.IsEligible) vm.VolunteerBlockedReason = string.Join(". ", e.Reasons) + ".";
                }
            }
            else if (vm.MyAlert != null && !vm.MyAlert.IsRead) { vm.MyAlert.IsRead = true; await _db.SaveChangesAsync(); }
        }
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> Respond(string code, bool accept, string? travel, string? pickup)
    {
        var r = await LoadAsync(code);
        var me = await _users.GetUserAsync(User);
        if (r == null || me == null) return NotFound();
        var alert = r.Alerts.FirstOrDefault(a => a.DonorId == me.Id);
        string? error = alert != null
            ? await _workflow.RespondAsync(alert, accept, travel, pickup)
            : accept ? await _workflow.VolunteerAsync(r, me, _elig, travel, pickup) : "You weren't alerted for this request.";
        TempData["Toast"] = error ?? (accept
            ? $"Thank you! {r.ContactName} has been sent your number and will call you."
            : "No problem. We'll ask someone else.");
        return RedirectToAction(nameof(Track), new { code });
    }

    /// <summary>The family can close their own request by confirming the contact phone number.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(string code, string phone, string outcome, [FromForm(Name = "status")] Dictionary<string, string>? status)
    {
        var r = await LoadAsync(code);
        if (r == null) return NotFound();
        if (PhoneUtil.Normalize(phone) != r.ContactPhone)
        {
            TempData["Toast"] = "That phone number doesn't match the one on this request.";
            return RedirectToAction(nameof(Track), new { code });
        }
        if (r.Status == RequestStatus.Open)
        {
            if (outcome == "fulfilled")
            {
                var picks = status ?? new Dictionary<string, string>();
                var accepted = r.Alerts.Where(a => a.Response == AlertResponse.Accepted).ToList();
                await _workflow.FulfillAsync(r,
                    accepted.Where(a => picks.GetValueOrDefault(a.Id.ToString()) == "gave").Select(a => a.DonorId),
                    accepted.Where(a => picks.GetValueOrDefault(a.Id.ToString()) == "came").Select(a => a.Id));
            }
            else
                await _workflow.CancelAsync(r, "the family");
        }
        TempData["Toast"] = outcome == "fulfilled" ? "Marked as fulfilled. Thank you for letting us know." : "Request cancelled. Donors who accepted were told.";
        return RedirectToAction(nameof(Track), new { code });
    }

    /// <summary>The family confirms they paid a donor's fare, by confirming the contact phone number.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkPaid(string code, string phone, int alertId)
    {
        var r = await LoadAsync(code);
        if (r == null) return NotFound();
        if (PhoneUtil.Normalize(phone) != r.ContactPhone)
        {
            TempData["Toast"] = "That phone number doesn't match the one on this request.";
            return RedirectToAction(nameof(Track), new { code });
        }
        var a = r.Alerts.FirstOrDefault(x => x.Id == alertId && x.FareDueAt != null && x.Travel == TravelChoice.Fare);
        if (a != null)
        {
            a.FamilyPaidAt ??= DateTime.UtcNow;
            await _db.SaveChangesAsync();
            TempData["Toast"] = "Thank you. The donor can now confirm they received the fare.";
        }
        return RedirectToAction(nameof(Track), new { code });
    }

    private Task<BloodRequest?> LoadAsync(string code) =>
        _db.BloodRequests.Include(r => r.Hospital).Include(r => r.Area)
            .Include(r => r.Alerts).ThenInclude(a => a.Donor)
            .FirstOrDefaultAsync(r => r.TrackingCode == (code ?? "").ToUpper());

    private async Task FillAsync(RequestCreateViewModel vm)
    {
        vm.Hospitals = await _lookup.HospitalsAsync(vm.HospitalId);
        vm.Areas = await _lookup.AreasAsync(vm.AreaId);
    }
}