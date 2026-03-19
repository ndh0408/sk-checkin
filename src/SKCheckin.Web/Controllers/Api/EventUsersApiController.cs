using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/events/{eventId:guid}/users")]
[Authorize(Policy = "EventAdmin")]
public class EventUsersApiController : ControllerBase
{
    private readonly IUnitOfWork _uow;

    public EventUsersApiController(IUnitOfWork uow) => _uow = uow;

    [HttpGet]
    public async Task<IActionResult> GetAll(Guid eventId)
    {
        var eventUsers = await _uow.EventUsers.GetByEventAsync(eventId);
        var result = eventUsers.Select(eu => new
        {
            eu.Id,
            eu.EventId,
            eu.UserId,
            UserName = eu.User?.FullName,
            UserEmail = eu.User?.Email,
            eu.Role
        });
        return Ok(new { success = true, data = result });
    }

    [HttpPost]
    public async Task<IActionResult> Assign(Guid eventId, [FromBody] AssignEventUserRequest request)
    {
        var existing = await _uow.EventUsers.GetByEventAndUserAsync(eventId, request.UserId);
        if (existing != null)
        {
            existing.Role = request.Role;
            await _uow.EventUsers.UpdateAsync(existing);
        }
        else
        {
            var eventUser = new EventUser
            {
                EventId = eventId,
                UserId = request.UserId,
                Role = request.Role
            };
            await _uow.EventUsers.AddAsync(eventUser);
        }

        await _uow.SaveChangesAsync();
        return Ok(new { success = true, message = "User assigned to event." });
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> Remove(Guid eventId, Guid userId)
    {
        var existing = await _uow.EventUsers.GetByEventAndUserAsync(eventId, userId);
        if (existing == null)
            return NotFound(new { success = false, message = "User not assigned to this event." });

        await _uow.EventUsers.DeleteAsync(existing.Id);
        await _uow.SaveChangesAsync();
        return Ok(new { success = true, message = "User removed from event." });
    }
}

public record AssignEventUserRequest(Guid UserId, EventRole Role);
