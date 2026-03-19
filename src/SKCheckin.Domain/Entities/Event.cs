using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class Event : BaseEntity
{
    public string EventCode { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime EventDate { get; set; }
    public DateTime? EventEndDate { get; set; }
    public string? Venue { get; set; }
    public string? VenueAddress { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Draft;
    public Guid? DefaultTemplateId { get; set; }
    public int TotalGuestCount { get; set; }
    public int TotalSlotCount { get; set; }
    public int MaxCheckinPerGuest { get; set; } = 1;
    public bool AllowMultipleCheckin { get; set; }
    public string QrSecret { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime? CheckinStartTime { get; set; }
    public DateTime? CheckinEndTime { get; set; }

    // Navigation
    public Template? DefaultTemplate { get; set; }
    public ICollection<Guest> Guests { get; set; } = new List<Guest>();
    public ICollection<Gate> Gates { get; set; } = new List<Gate>();
    public ICollection<Checkin> Checkins { get; set; } = new List<Checkin>();
    public ICollection<EventUser> EventUsers { get; set; } = new List<EventUser>();

    // Domain methods
    public bool IsCheckinOpen()
    {
        if (Status != EventStatus.Active) return false;
        var now = DateTime.UtcNow;
        if (CheckinStartTime.HasValue && now < CheckinStartTime.Value) return false;
        if (CheckinEndTime.HasValue && now > CheckinEndTime.Value) return false;
        return true;
    }

    public void IncrementGuestCount(int slotCount)
    {
        TotalGuestCount++;
        TotalSlotCount += slotCount;
    }

    public void DecrementGuestCount(int slotCount)
    {
        TotalGuestCount = Math.Max(0, TotalGuestCount - 1);
        TotalSlotCount = Math.Max(0, TotalSlotCount - slotCount);
    }
}
