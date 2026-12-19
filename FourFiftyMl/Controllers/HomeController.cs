using System.Diagnostics;
using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Controllers;

public class HomeController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly LookupService _lookup;
    private readonly EligibilityService _elig;

    public HomeController(ApplicationDbContext db, LookupService lookup, EligibilityService elig)
    { _db = db; _lookup = lookup; _elig = elig; }

    public async Task<IActionResult> Index()
    {
        var donors = await _lookup.DonorsAsync();
        var open = await _db.BloodRequests.Include(r => r.Hospital).Include(r => r.Area).Include(r => r.Alerts)
            .Where(r => r.Status == RequestStatus.Open).ToListAsync();
        var since = DateTime.UtcNow.AddDays(-30);
        var donations = await _db.Donations.ToListAsync();
        var vm = new HomeViewModel
        {
            Donors = donors.Count,
            EligibleNow = donors.Count(d => _elig.Check(d).IsEligible),
            OpenRequests = open.Count,
            BagsLast30Days = donations.Where(d => d.DonatedOn >= since).Sum(d => d.Units),
            LivesHelped = await _db.BloodRequests.CountAsync(r => r.Status == RequestStatus.Fulfilled),
            Requests = open.OrderBy(r => r.Urgency).ThenBy(r => r.NeededBy).Take(6).ToList(),
            Stock = _lookup.Stock(donors),
            Map = await _lookup.MapAsync(donors, open),
            Activity = await _db.ActivityLogs
        .Where(a => a.Kind == "request" || a.Kind == "ok")
        .OrderByDescending(a => a.At)
        .Take(12)
        .ToListAsync()
        };
        return View(vm);
    }

    public IActionResult Eligibility() => View(_elig.Rules);

    public IActionResult About() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(model: Activity.Current?.Id ?? HttpContext.TraceIdentifier);
}
