using FourFiftyMl.Data;
using FourFiftyMl.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FourFiftyMl.Services;

/// <summary>
/// Runs every 5 minutes:
///  1. Escalation – an open Critical/Urgent request that still lacks donors after EscalateAfterMinutes
///     alerts the next batch of matching donors.
///  2. Expiry – open requests more than ExpireHoursAfterNeededBy past their deadline are closed as Expired.
/// </summary>
public class EscalationService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<EscalationService> _log;
    private readonly AlertingOptions _opt;

    public EscalationService(IServiceScopeFactory scopes, ILogger<EscalationService> log, IOptions<AlertingOptions> opt)
    { _scopes = scopes; _log = log; _opt = opt.Value; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try { await RunOnceAsync(); }
            catch (Exception ex) { _log.LogError(ex, "Escalation run failed"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var matching = scope.ServiceProvider.GetRequiredService<MatchingService>();
        var activity = scope.ServiceProvider.GetRequiredService<ActivityService>();

        var open = await db.BloodRequests.Include(r => r.Alerts).Include(r => r.Hospital)
            .Where(r => r.Status == RequestStatus.Open).ToListAsync();
        var now = DateTime.UtcNow;

        foreach (var r in open)
        {
            if (r.NeededBy.AddHours(_opt.ExpireHoursAfterNeededBy) < now)
            {
                r.Status = RequestStatus.Expired;
                r.ClosedAt = now;
                await activity.LogAsync("info", $"{r.PatientName}'s {r.BloodGroup.Label()} request expired.");
                continue;
            }
            if (r.Urgency == Urgency.Planned || r.AcceptedCount >= r.Units) continue;
            var last = r.LastEscalatedAt ?? r.CreatedAt;
            if ((now - last).TotalMinutes < _opt.EscalateAfterMinutes) continue;

            var sent = await matching.AlertDonorsAsync(r, _opt.EscalateBatchSize);
            if (sent > 0)
                await activity.LogAsync("request", $"Escalated: {sent} more donors alerted for {r.PatientName} ({r.BloodGroup.Label()}).");
            else
                r.LastEscalatedAt = now; // nobody left; wait another cycle before checking again
        }
        await db.SaveChangesAsync();
    }
}
