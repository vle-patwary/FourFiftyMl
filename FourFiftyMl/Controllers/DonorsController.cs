using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Controllers;

/// <summary>Public donor directory. Phone numbers are always masked; contact goes through alerts.</summary>
public class DonorsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly EligibilityService _elig;
    private readonly LookupService _lookup;

    public DonorsController(ApplicationDbContext db, EligibilityService elig, LookupService lookup)
    { _db = db; _elig = elig; _lookup = lookup; }

    public async Task<IActionResult> Index([FromQuery] DonorSearchViewModel vm)
    {
        var q = _db.Users.Include(u => u.Area).Include(u => u.Donations).Where(u => u.IsActive);
        if (vm.Group != null) q = q.Where(u => u.BloodGroup == vm.Group);
        if (vm.ForPatient != null)
        {
            var ok = vm.ForPatient.Value.CanReceiveFrom().ToList();
            q = q.Where(u => ok.Contains(u.BloodGroup));
        }
        if (vm.AreaId != null) q = q.Where(u => u.AreaId == vm.AreaId);
        if (!string.IsNullOrWhiteSpace(vm.Q)) q = q.Where(u => u.FullName.Contains(vm.Q));
        var list = (await q.ToListAsync()).Select(d => (d, _elig.Check(d))).ToList();
        if (vm.EligibleOnly) list = list.Where(x => x.Item2.IsEligible).ToList();
        vm.Results = list.OrderByDescending(x => x.Item2.IsEligible).ThenBy(x => x.d.FullName).ToList();
        vm.Total = await _db.Users.CountAsync(u => u.IsActive);
        vm.Areas = await _lookup.AreasAsync(vm.AreaId);
        return View(vm);
    }
}
