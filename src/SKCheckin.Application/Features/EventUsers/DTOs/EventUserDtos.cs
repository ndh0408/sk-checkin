using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.EventUsers.DTOs;

public record EventUserDto(
    Guid Id, Guid EventId, Guid UserId,
    string? UserName, string? FullName, string? Email,
    EventRole Role
);

public record AvailableUserDto(Guid Id, string Username, string FullName, string Email);

public record AssignEventUserRequest(Guid UserId, EventRole Role);
