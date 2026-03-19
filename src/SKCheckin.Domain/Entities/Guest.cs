using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class Guest : BaseEntity
{
    public Guid EventId { get; set; }
    public string GuestCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Company { get; set; }
    public string? Position { get; set; }
    public string? GuestGroup { get; set; }
    public string? TicketType { get; set; }
    public int SlotCount { get; set; } = 1;
    public int CompanionCount { get; set; }
    public string? TableNumber { get; set; }
    public string? SeatNumber { get; set; }
    public string? Zone { get; set; }
    public string InvitationCode { get; set; } = string.Empty;
    public string QrToken { get; set; } = string.Empty;
    public DateTime? QrGeneratedAt { get; set; }
    public CheckinStatus CheckinStatus { get; set; } = CheckinStatus.NotCheckedIn;
    public DateTime? CheckinTime { get; set; }
    public string? CheckinGate { get; set; }
    public string? CheckinBy { get; set; }
    public string? Notes { get; set; }
    public string? AvatarUrl { get; set; }
    public bool IsVip { get; set; }

    // Navigation
    public Event Event { get; set; } = null!;
    public ICollection<Checkin> Checkins { get; set; } = new List<Checkin>();

    // Domain methods
    public void MarkCheckedIn(string? gate, string? checkedBy)
    {
        CheckinStatus = CheckinStatus.CheckedIn;
        CheckinTime = DateTime.UtcNow;
        CheckinGate = gate;
        CheckinBy = checkedBy;
    }

    public bool CanCheckin(int maxPerGuest, bool allowMultiple)
    {
        if (CheckinStatus == CheckinStatus.Cancelled) return false;
        if (!allowMultiple && CheckinStatus == CheckinStatus.CheckedIn) return false;
        if (allowMultiple && Checkins.Count(c => c.IsValid) >= maxPerGuest) return false;
        return true;
    }

    public void RevokeQr()
    {
        QrToken = string.Empty;
        QrGeneratedAt = null;
    }
}
