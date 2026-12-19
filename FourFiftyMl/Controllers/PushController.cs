using FourFiftyMl.Data;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Controllers;

[Authorize]
public class PushController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly PushService _push;
    private readonly UserManager<ApplicationUser> _users;

    public PushController(ApplicationDbContext db, PushService push, UserManager<ApplicationUser> users)
    { _db = db; _push = push; _users = users; }

    [HttpGet]
    public async Task<IActionResult> Key() => Content(await _push.PublicKeyAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Subscribe(string endpoint)
    {
        if (!PushService.IsAllowed(endpoint)) return BadRequest();
        var sub = await _db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint);
        if (sub == null) _db.PushSubscriptions.Add(sub = new PushSubscription { Endpoint = endpoint });
        sub.UserId = _users.GetUserId(User)!;
        await _db.SaveChangesAsync();
        return Ok();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test() => Content((await _push.SendAsync(new[] { _users.GetUserId(User)! })).ToString());
}