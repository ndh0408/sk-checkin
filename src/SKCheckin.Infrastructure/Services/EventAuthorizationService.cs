using Microsoft.Extensions.Caching.Memory;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

/// <summary>
/// Authorization service with two-tier cache:
/// 1) Per-request Dictionary (fast path, avoids repeated checks within one request)
/// 2) Cross-request IMemoryCache with 60s TTL (reduces DB load across requests for same user/event)
/// </summary>
public class EventAuthorizationService : IEventAuthorizationService
{
    private readonly ICurrentUserService _currentUser;
    private readonly IEventUserRepository _eventUserRepo;
    private readonly IMemoryCache _cache;

    // Per-request cache
    private readonly Dictionary<Guid, bool> _accessCache = new();
    private readonly Dictionary<Guid, EventRole?> _eventRoleCache = new();

    // Short cache TTL: revocation propagates within seconds across replicas even
    // if InvalidateAccess is forgotten on some path. Longer TTLs are a real-world
    // attack window because per-event access changes during live events.
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(10);

    public EventAuthorizationService(
        ICurrentUserService currentUser,
        IEventUserRepository eventUserRepo,
        IMemoryCache cache)
    {
        _currentUser = currentUser;
        _eventUserRepo = eventUserRepo;
        _cache = cache;
    }

    public async Task<bool> CanAccessEventAsync(Guid eventId)
    {
        var role = _currentUser.Role;
        if (role == UserRole.Admin) return true;

        if (_accessCache.TryGetValue(eventId, out var cached))
            return cached;

        var userId = _currentUser.UserId;
        if (!userId.HasValue) return false;

        var memCacheKey = $"evt-access:{userId}:{eventId}";
        if (_cache.TryGetValue<bool>(memCacheKey, out var memCached))
        {
            _accessCache[eventId] = memCached;
            return memCached;
        }

        var result = await _eventUserRepo.HasAccessAsync(eventId, userId.Value);

        _accessCache[eventId] = result;
        _cache.Set(memCacheKey, result, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheTtl
        });
        return result;
    }

    public async Task<bool> CanManageEventAsync(Guid eventId)
    {
        var role = _currentUser.Role;
        if (role == UserRole.Admin) return true;

        var eventRole = await GetEventRoleAsync(eventId);
        return eventRole == EventRole.Admin;
    }

    public async Task<EventRole?> GetEventRoleAsync(Guid eventId)
    {
        var role = _currentUser.Role;
        if (role == UserRole.Admin) return EventRole.Admin;

        if (!_currentUser.UserId.HasValue) return null;
        return await GetCachedEventRoleAsync(eventId, _currentUser.UserId.Value);
    }

    public void InvalidateAccess(Guid eventId, Guid userId)
    {
        // Remove both tiers — per-request dict (in case same request then reads it again)
        // and cross-request IMemoryCache (so other concurrent requests see the change).
        _accessCache.Remove(eventId);
        _cache.Remove($"evt-access:{userId}:{eventId}");
    }

    private async Task<EventRole?> GetCachedEventRoleAsync(Guid eventId, Guid userId)
    {
        if (_eventRoleCache.TryGetValue(eventId, out var cachedRole))
            return cachedRole;

        var memCacheKey = $"evt-role:{userId}:{eventId}";
        if (_cache.TryGetValue<EventRole?>(memCacheKey, out var memCached))
        {
            _eventRoleCache[eventId] = memCached;
            return memCached;
        }

        var eu = await _eventUserRepo.GetByEventAndUserAsync(eventId, userId);
        var eventRole = eu?.Role;

        _eventRoleCache[eventId] = eventRole;
        _cache.Set(memCacheKey, eventRole, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheTtl
        });
        return eventRole;
    }
}
