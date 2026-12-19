using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly LookupService _lookup;
    private readonly ApplicationDbContext _db;
    private readonly ActivityService _activity;
    private readonly EligibilityService _elig;

    public AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, LookupService lookup,
        ApplicationDbContext db, ActivityService activity, EligibilityService elig)
    { _users = users; _signIn = signIn; _lookup = lookup; _db = db; _activity = activity; _elig = elig; }

    [HttpGet]
    public async Task<IActionResult> Register()
    {
        if (_signIn.IsSignedIn(User)) return RedirectToAction("Index", "Dashboard");
        return View(new RegisterViewModel { Areas = await _lookup.AreasAsync() });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel vm)
    {
        vm.Phone = PhoneUtil.Normalize(vm.Phone);
        ModelState.Remove(nameof(vm.Phone));
        if (!System.Text.RegularExpressions.Regex.IsMatch(vm.Phone, PhoneUtil.Pattern))
            ModelState.AddModelError(nameof(vm.Phone), PhoneUtil.Message);
        else if (await _users.FindByNameAsync(vm.Phone) != null)
            ModelState.AddModelError(nameof(vm.Phone), "This number is already registered. Sign in instead.");
        if (vm.DateOfBirth > DateTime.Today.AddYears(-16))
            ModelState.AddModelError(nameof(vm.DateOfBirth), "Donors must be at least 18 years old.");
        if (vm.LastDonationDate > DateTime.Today)
            ModelState.AddModelError(nameof(vm.LastDonationDate), "This date is in the future.");

        if (ModelState.IsValid)
        {
            var user = new ApplicationUser
            {
                UserName = vm.Phone, PhoneNumber = vm.Phone, Email = vm.Email, FullName = vm.FullName.Trim(),
                BloodGroup = vm.BloodGroup!.Value, Gender = vm.Gender, DateOfBirth = vm.DateOfBirth!.Value.Date,
                WeightKg = vm.WeightKg!.Value, AreaId = vm.AreaId, Address = vm.Address,
                LastDonationDate = vm.LastDonationDate.HasValue ? BdTime.ToUtc(vm.LastDonationDate.Value.Date.AddHours(12)) : null, HealthDeclaration = vm.HealthDeclaration, IsAvailable = vm.ConsentAlerts
            };
            var res = await _users.CreateAsync(user, vm.Password);
            if (res.Succeeded)
            {
                await _users.AddToRoleAsync(user, DbSeeder.DonorRole);
                if (user.LastDonationDate is DateTime last)
                    _db.Donations.Add(new Donation { DonorId = user.Id, DonatedOn = last, Note = "Declared at registration" });
                await _activity.LogAsync("info", $"{user.FullName} ({user.BloodGroup.Label()}) registered as a donor.");
                await _db.SaveChangesAsync();
                await _signIn.SignInAsync(user, isPersistent: true);

                // Reverse match: tell the new donor about open requests they can serve right now.
                var hits = 0;
                if (_elig.Check(user).IsEligible)
                {
                    var compatible = user.BloodGroup.CanDonateTo().ToList();
                    var open = await _db.BloodRequests.Include(r => r.Alerts)
                        .Where(r => r.Status == RequestStatus.Open && compatible.Contains(r.BloodGroup)).ToListAsync();
                    var areas = await _db.Areas.ToListAsync();
                    foreach (var r in open.Where(r => r.AcceptedCount < r.Units))
                    {
                        _db.DonorAlerts.Add(new DonorAlert
                        {
                            BloodRequestId = r.Id, DonorId = user.Id,
                            DistanceMeters = MapGeometry.DistanceMeters(areas.FirstOrDefault(a => a.Id == user.AreaId), areas.FirstOrDefault(a => a.Id == r.AreaId))
                        });
                        hits++;
                    }
                    await _db.SaveChangesAsync();
                }
                TempData["Toast"] = hits > 0
                    ? $"Welcome, {user.FullName}! You match {hits} open request{(hits > 1 ? "s" : "")} right now."
                    : $"Welcome, {user.FullName}! You'll get an SMS when {user.BloodGroup.Label()} is needed.";
                return RedirectToAction("Index", "Dashboard");
            }
            foreach (var e in res.Errors) ModelState.AddModelError("", e.Description);
        }
        vm.Areas = await _lookup.AreasAsync(vm.AreaId);
        return View(vm);
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var phone = PhoneUtil.Normalize(vm.Phone);
        var user = await _users.FindByNameAsync(phone);
        if (user != null && !user.IsActive)
        {
            ModelState.AddModelError("", "This account has been deactivated. Contact the ward coordinator.");
            return View(vm);
        }
        var res = await _signIn.PasswordSignInAsync(phone, vm.Password, vm.RememberMe, lockoutOnFailure: true);
        if (res.Succeeded)
        {
            if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)) return LocalRedirect(vm.ReturnUrl);
            return user != null && await _users.IsInRoleAsync(user, DbSeeder.AdminRole)
                ? RedirectToAction("Index", "Dashboard", new { area = "Admin" })
                : RedirectToAction("Index", "Dashboard");
        }
        ModelState.AddModelError("", res.IsLockedOut
            ? "Too many failed attempts. Try again in 10 minutes."
            : "Mobile number or password is incorrect.");
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [Authorize, HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        var res = await _users.ChangePasswordAsync(user, vm.CurrentPassword, vm.NewPassword);
        if (!res.Succeeded)
        {
            foreach (var e in res.Errors) ModelState.AddModelError("", e.Description);
            return View(vm);
        }
        await _signIn.RefreshSignInAsync(user);
        TempData["Toast"] = "Password changed.";
        return RedirectToAction("Index", "Dashboard");
    }

    public IActionResult AccessDenied() => View();
}
