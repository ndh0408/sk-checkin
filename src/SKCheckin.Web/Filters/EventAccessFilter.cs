using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Web.Filters;

/// <summary>
/// Action filter that checks event-level access.
/// Looks for "eventId" in route data or query string.
/// SuperAdmin/EventAdmin always pass. Others need an EventUser record.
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
        Guid? eventId = null;

        if (context.ActionArguments.TryGetValue("eventId", out var val) && val is Guid id)
        {
            eventId = id;
        }
        else if (context.RouteData.Values.TryGetValue("eventId", out var routeVal) &&
                 Guid.TryParse(routeVal?.ToString(), out var routeId))
        {
            eventId = routeId;
        }
        else
        {
            eventId = ExtractEventIdFromBody(context.ActionArguments.Values);
        }

        if (eventId.HasValue && !await _eventAuth.CanAccessEventAsync(eventId.Value))
        {
            context.Result = new ForbidResult();
            return;
        }

        await next();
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
