using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Exceptions;

namespace SKCheckin.Domain.Entities;

public class Event : BaseEntity
{
    public string EventCode { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime EventDate { get; set; }
    public DateTime? EventEndDate { get; set; }
    public string? Venue { get; set; }
    public string? BackgroundImageUrl { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Draft;
    public int TotalGuestCount { get; set; }
    public int TotalSlotCount { get; set; }
    // 256-bit hex (32 bytes from CSPRNG). Set on construction; rotation is performed
    // via Event.RotateQrSecret() which invalidates every previously-issued QR.
    public string QrSecret { get; set; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    public DateTime? CheckinStartTime { get; set; }
    public DateTime? CheckinEndTime { get; set; }

    // Navigation
    public ICollection<Guest> Guests { get; set; } = new List<Guest>();
    public ICollection<Gate> Gates { get; set; } = new List<Gate>();
    public ICollection<Checkin> Checkins { get; set; } = new List<Checkin>();
    public ICollection<EventUser> EventUsers { get; set; } = new List<EventUser>();

    // Domain methods with invariant enforcement

    public bool IsCheckinOpen()
    {
        if (Status is EventStatus.Completed or EventStatus.Cancelled) return false;
        var now = DateTime.UtcNow;
        var start = CheckinStartTime ?? EventDate.AddHours(-2);
        if (now < start) return false;
        var end = CheckinEndTime ?? EventEndDate ?? EventDate.AddHours(24);
        return now <= end;
    }

    public bool TryActivate()
    {
        if (Status != EventStatus.Draft) return false;
        var start = CheckinStartTime ?? EventDate.AddHours(-2);
        if (DateTime.UtcNow >= start)
        {
            Status = EventStatus.Active;
            return true;
        }
        return false;
    }

    public bool TryComplete()
    {
        if (Status != EventStatus.Active) return false;
        var end = CheckinEndTime ?? EventEndDate ?? EventDate.AddHours(24);
        if (DateTime.UtcNow > end)
        {
            Status = EventStatus.Completed;
            return true;
        }
        return false;
    }

    public void ValidateStatusTransition(EventStatus newStatus)
    {
        var allowed = Status switch
        {
            EventStatus.Draft => newStatus is EventStatus.Active or EventStatus.Cancelled,
            EventStatus.Active => newStatus is EventStatus.Completed or EventStatus.Cancelled,
            _ => false
        };
        if (!allowed)
            throw new DomainException($"Không thể chuyển trạng thái từ {Status} sang {newStatus}.");
    }

    public void IncrementGuestCount(int slotCount)
    {
        if (Status is EventStatus.Completed or EventStatus.Cancelled)
            throw new DomainException("Không thể thêm khách vào sự kiện đã kết thúc hoặc đã hủy.");
        TotalGuestCount++;
        TotalSlotCount += slotCount;
    }

    public void DecrementGuestCount(int slotCount)
    {
        TotalGuestCount = Math.Max(0, TotalGuestCount - 1);
        TotalSlotCount = Math.Max(0, TotalSlotCount - slotCount);
    }

    public bool CanDelete()
        => Status is not EventStatus.Active and not EventStatus.Completed;

    /// <summary>
    /// Rotate the per-event signing secret. After rotation every previously-issued
    /// QR token will fail verification — callers must regenerate guest QrToken
    /// values in the same transaction.
    /// </summary>
    public void RotateQrSecret()
    {
        QrSecret = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    }
}
