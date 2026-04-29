using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Exceptions;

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
    public ICollection<GuestSeatAssignment> SeatAssignments { get; set; } = new List<GuestSeatAssignment>();

    // Domain methods with invariant enforcement
    public void MarkCheckedIn(string? gate, string? checkedBy)
    {
        if (!CanCheckin())
            throw new DomainException($"Khách '{FullName}' không thể check-in (trạng thái: {CheckinStatus}).");

        CheckinStatus = CheckinStatus.CheckedIn;
        CheckinTime = DateTime.UtcNow;
        CheckinGate = gate;
        CheckinBy = checkedBy;
    }

    public bool CanCheckin()
        => CheckinStatus == CheckinStatus.NotCheckedIn;

    public void RevokeQr()
    {
        QrToken = string.Empty;
        QrGeneratedAt = null;
    }

    public void SetSlotCount(int slots)
    {
        if (slots < 1)
            throw new DomainException("Số vé phải lớn hơn hoặc bằng 1.");
        if (CheckinStatus == CheckinStatus.CheckedIn)
            throw new DomainException("Không thể thay đổi số vé khi khách đã check-in.");
        SlotCount = slots;
    }

    public void SetCompanionCount(int companions)
    {
        if (companions < 0)
            throw new DomainException("Số người đi kèm không được âm.");
        CompanionCount = companions;
    }
}
