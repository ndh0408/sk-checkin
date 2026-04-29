using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Data;

namespace SKCheckin.Infrastructure.Services;

/// <summary>
/// Background service that automatically transitions event statuses:
/// Draft → Active (when checkin time arrives) and Active → Completed (when event ends).
/// Runs every 60 seconds to avoid side effects on read operations.
/// </summary>
public class EventAutoTransitionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EventAutoTransitionService> _logger;

    public EventAutoTransitionService(IServiceScopeFactory scopeFactory, ILogger<EventAutoTransitionService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("EventAutoTransitionService started");

        var baseDelay = TimeSpan.FromSeconds(60);
        var maxDelay = TimeSpan.FromMinutes(15);
        var currentDelay = baseDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TransitionEvents(stoppingToken);
                currentDelay = baseDelay;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in EventAutoTransitionService, backing off {Delay}s", currentDelay.TotalSeconds);
                currentDelay = TimeSpan.FromTicks(Math.Min(currentDelay.Ticks * 2, maxDelay.Ticks));
            }

            try { await Task.Delay(currentDelay, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task TransitionEvents(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Read only what needs checking — id + dates, not full entities.
        var candidates = await db.Events
            .AsNoTracking()
            .Where(e => (e.Status == EventStatus.Draft || e.Status == EventStatus.Active) && !e.IsDeleted)
            .Select(e => e.Id)
            .ToListAsync(ct);

        foreach (var id in candidates)
        {
            if (ct.IsCancellationRequested) break;
            await TryTransitionOne(scope.ServiceProvider, id, ct);
        }
    }

    /// <summary>
    /// Transitions a single event in its own scoped UnitOfWork + retry. Concurrent manual
    /// status changes by a user mid-transition will trigger a concurrency conflict which
    /// the retry helper handles — next attempt re-reads the event and sees the new status,
    /// TryActivate/TryComplete are idempotent so the transition is a no-op and we move on.
    /// </summary>
    private async Task TryTransitionOne(IServiceProvider rootScope, Guid eventId, CancellationToken ct)
    {
        try
        {
            // New scope per event so change-tracker doesn't leak between events.
            using var inner = rootScope.CreateScope();
            var uow = inner.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await uow.ExecuteInTransactionWithRetryAsync(async () =>
            {
                var ev = await uow.Events.GetByIdAsync(eventId);
                if (ev is null) return;

                if (ev.TryActivate() || ev.TryComplete())
                {
                    await uow.Events.UpdateAsync(ev);
                    _logger.LogInformation("Event {EventCode} auto-transitioned to {Status}", ev.EventCode, ev.Status);
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to auto-transition event {EventId}", eventId);
        }
    }
}
