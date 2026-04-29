using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Web.Filters;

/// <summary>
/// Marks an action as opt-OUT of <see cref="EventAccessFilter"/>. Use only when the
/// action genuinely doesn't operate on a single event (e.g. global lists).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class SkipEventAccessAttribute : Attribute { }

/// <summary>
/// Marks an action with the parameter name that carries the eventId AND optionally a
/// minimum EventRole. When applied, the filter resolves the eventId from that exact
/// parameter (route, query, body, or property of the body DTO) instead of guessing.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class EventScopedAttribute : Attribute
{
    public string ParameterName { get; }
    public EventRole? MinimumRole { get; }

    public EventScopedAttribute(string parameterName = "eventId", EventRole minimumRole = EventRole.Viewer)
    {
        ParameterName = parameterName;
        MinimumRole = minimumRole;
    }
}

/// <summary>
/// Action filter that enforces event-level access control.
///
/// Resolution order for the eventId:
///   1. Action argument named per <see cref="EventScopedAttribute.ParameterName"/>
///      (default "eventId").
///   2. Route value of the same name.
///   3. Query value of the same name.
///   4. Property "EventId" on any body DTO action argument.
///
/// Fail-closed: if no eventId can be resolved AND the action is NOT decorated with
/// <see cref="SkipEventAccessAttribute"/>, the request is REJECTED with 403. This
/// closes the prior silent-pass behavior where any action under a filter-decorated
/// controller without an EventId-bearing argument was unprotected.
///
/// Minimum role: <see cref="EventScopedAttribute.MinimumRole"/> (default Viewer).
/// System-Admin always passes. Per-event Admin > Operator > Staff > Viewer.
/// </summary>
public class EventAccessFilter : IAsyncActionFilter
{
    private readonly IEventAuthorizationService _eventAuth;

    public EventAccessFilter(IEventAuthorizationService eventAuth)
    {
        _eventAuth = eventAuth;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var actionDescriptor = context.ActionDescriptor as Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor;
        var skipAttr = actionDescriptor?.MethodInfo
            .GetCustomAttributes(typeof(SkipEventAccessAttribute), inherit: true)
            .FirstOrDefault() as SkipEventAccessAttribute;
        if (skipAttr != null)
        {
            await next();
            return;
        }

        var scopedAttr = actionDescriptor?.MethodInfo
            .GetCustomAttributes(typeof(EventScopedAttribute), inherit: true)
            .FirstOrDefault() as EventScopedAttribute;

        var paramName = scopedAttr?.ParameterName ?? "eventId";
        var minimumRole = scopedAttr?.MinimumRole ?? EventRole.Viewer;

        var eventId = ResolveEventId(context, paramName);

        if (!eventId.HasValue || eventId.Value == Guid.Empty)
        {
            // Fail-closed: an action under EventAccessFilter without a resolvable
            // eventId is a contract violation — reject rather than passing through.
            context.Result = new ObjectResult(new { success = false, message = "Yêu cầu thiếu eventId hoặc eventId không hợp lệ." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        if (!await _eventAuth.CanAccessEventAsync(eventId.Value))
        {
            context.Result = new ForbidResult();
            return;
        }

        if (minimumRole != EventRole.Viewer)
        {
            // EventRole numeric ordering: Admin=0 < Operator=1 < Staff=2 < Viewer=3.
            // Lower number == higher privilege, so requiring "minimumRole=Operator"
            // means the user's role must be <= Operator (i.e. Admin or Operator).
            var role = await _eventAuth.GetEventRoleAsync(eventId.Value);
            if (role == null || (int)role > (int)minimumRole)
            {
                context.Result = new ForbidResult();
                return;
            }
        }

        // Stash the resolved eventId so downstream code can trust it without
        // re-extracting (e.g. for audit logging).
        context.HttpContext.Items["EventId"] = eventId.Value;

        await next();
    }

    private static Guid? ResolveEventId(ActionExecutingContext context, string paramName)
    {
        if (context.ActionArguments.TryGetValue(paramName, out var val))
        {
            if (val is Guid g) return g;
            if (Guid.TryParse(val?.ToString(), out var parsed)) return parsed;
        }

        if (context.RouteData.Values.TryGetValue(paramName, out var routeVal) &&
            Guid.TryParse(routeVal?.ToString(), out var routeId))
            return routeId;

        if (context.HttpContext.Request.Query.TryGetValue(paramName, out var queryVal) &&
            Guid.TryParse(queryVal.ToString(), out var queryId))
            return queryId;

        return ExtractEventIdFromBody(context.ActionArguments.Values);
    }

    private static Guid? ExtractEventIdFromBody(IEnumerable<object?> values)
    {
        foreach (var value in values)
        {
            if (value == null) continue;

            var prop = value.GetType().GetProperty("EventId");
            if (prop?.PropertyType == typeof(Guid) && prop.GetValue(value) is Guid guid && guid != Guid.Empty)
                return guid;
        }

        return null;
    }
}
