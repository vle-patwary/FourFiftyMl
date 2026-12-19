using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Services;

/// <summary>Dropdown lists and ward-wide figures shared by several pages.</summary>
public class LookupService
{
    private readonly ApplicationDbContext _db;
    private readonly EligibilityService _elig;
    public LookupService(ApplicationDbContext db, EligibilityService elig) { _db = db; _elig = elig; }

    public async Task<List<SelectListItem>> AreasAsync(int? selected = null) =>
        (await _db.Areas.Where(a => a.IsActive).OrderBy(a => a.Name).ToListAsync())
        .Select(a => new SelectListItem(a.NameBn == null ? a.Name : $"{a.Name} · {a.NameBn}", a.Id.ToString(), a.Id == selected)).ToList();

    public async Task<List<SelectListItem>> HospitalsAsync(int? selected = null) =>
        (await _db.Hospitals.Where(h => h.IsActive).OrderBy(h => h.DistanceKm ?? 999).ToListAsync())
        .Select(h => new SelectListItem(h.Name, h.Id.ToString(), h.Id == selected)).ToList();

    public async Task<List<ApplicationUser>> DonorsAsync() =>
        await _db.Users.Where(u => u.IsActive).ToListAsync();

    public List<GroupStock> Stock(List<ApplicationUser> donors) =>
        BloodGroups.All.Select(g =>
        {
            var all = donors.Where(d => d.BloodGroup == g).ToList();
            return new GroupStock(g, all.Count(d => _elig.Check(d).IsEligible), all.Count);
        }).ToList();

    public async Task<WardMapModel> MapAsync(List<ApplicationUser> donors, List<BloodRequest> openRequests)
    {
        var areas = await _db.Areas.Where(a => a.IsActive).ToListAsync();
        return new WardMapModel
        {
            Pins = areas.Select(a =>
            {
                var here = donors.Where(d => d.AreaId == a.Id).ToList();
                var eligibleHere = here.Where(d => _elig.Check(d).IsEligible).ToList();
                return new AreaPin(a, eligibleHere.Count, here.Count,
                    openRequests.Where(r => r.AreaId == a.Id).ToList(),
                    eligibleHere.GroupBy(d => d.BloodGroup).ToDictionary(g => g.Key.SmsLabel(), g => g.Count()));
            }).ToList()
        };
    }
}
