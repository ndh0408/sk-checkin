using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Distributed;

namespace SKCheckin.Web.Filters;

/// <summary>
/// Server-side idempotency for mutating endpoints. Clients send an `Idempotency-Key`
/// header (UUID v4 per user action). The first request for a (user, route, key) tuple
/// runs normally and its status + body are cached in Redis for 24h. Replay attempts
/// within that window return the cached response without re-executing the handler —
/// so a network-retry or double-click never creates two records.
///
/// Apply via [ServiceFilter(typeof(IdempotencyFilter))] on specific POST endpoints.
/// Requests without the header pass through unchanged (opt-in).
/// </summary>
public sealed class IdempotencyFilter : IAsyncActionFilter
{
    private const string HeaderName = "Idempotency-Key";
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly IDistributedCache _cache;
    private readonly ILogger<IdempotencyFilter> _logger;

    public IdempotencyFilter(IDistributedCache cache, ILogger<IdempotencyFilter> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!http.Request.Headers.TryGetValue(HeaderName, out var keyValues) || string.IsNullOrWhiteSpace(keyValues))
        {
            await next();
            return;
        }

        var rawKey = keyValues.ToString();
        // Reject absurd keys — UUID is ~36 chars; 200 is generous.
        if (rawKey.Length < 8 || rawKey.Length > 200)
        {
            context.Result = new BadRequestObjectResult(new
            {
                success = false,
                message = "Idempotency-Key must be between 8 and 200 characters."
            });
            return;
        }

        var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anon";
        var route = $"{http.Request.Method}:{http.Request.Path}";
        var cacheKey = $"idem:{userId}:{route}:{rawKey}";

        // Replay? Return the cached response verbatim.
        var cached = await _cache.GetAsync(cacheKey);
        if (cached != null)
        {
            _logger.LogInformation("Idempotency replay for {Route} key={Key}", route, rawKey);
            http.Response.Headers["Idempotency-Replayed"] = "true";
            var snapshot = CachedResponse.Deserialize(cached);
            context.Result = new ContentResult
            {
                StatusCode = snapshot.StatusCode,
                ContentType = snapshot.ContentType,
                Content = snapshot.Body,
            };
            return;
        }

        // First request — run the action, capture the response body, cache it.
        var originalBody = http.Response.Body;
        using var buffer = new MemoryStream();
        http.Response.Body = buffer;

        ActionExecutedContext executed;
        try
        {
            executed = await next();
        }
        finally
        {
            http.Response.Body = originalBody;
        }

        // Only cache successful / deterministic responses. 5xx is never cached — retry should re-run.
        if (executed.Exception == null && http.Response.StatusCode < 500)
        {
            buffer.Position = 0;
            var bodyBytes = buffer.ToArray();
            await buffer.CopyToAsync(originalBody);

            var snapshot = new CachedResponse(
                http.Response.StatusCode,
                http.Response.ContentType ?? "application/json",
                Encoding.UTF8.GetString(bodyBytes));
            await _cache.SetAsync(cacheKey, snapshot.Serialize(),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Ttl });
        }
        else
        {
            // Replay the original response body without caching.
            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody);
        }
    }

    private sealed record CachedResponse(int StatusCode, string ContentType, string Body)
    {
        public byte[] Serialize()
            => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(this);
        public static CachedResponse Deserialize(byte[] bytes)
            => System.Text.Json.JsonSerializer.Deserialize<CachedResponse>(bytes)!;
    }
}
