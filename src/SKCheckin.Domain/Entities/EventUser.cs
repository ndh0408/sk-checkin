using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class EventUser : BaseEntity
{
    public Guid EventId { get; set; }
    public Guid UserId { get; set; }
    public EventRole Role { get; set; } = EventRole.Viewer;

    // Navigation
    public Event Event { get; set; } = null!;
    public User User { get; set; } = null!;
}
