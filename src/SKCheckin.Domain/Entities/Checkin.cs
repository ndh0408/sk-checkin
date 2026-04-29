using SKCheckin.Domain.Common;

namespace SKCheckin.Domain.Entities;

public class Checkin : BaseEntity
{
    public Guid EventId { get; set; }
    public Guid? GuestId { get; set; }
    public Guid? GateId { get; set; }
    public Guid? DeviceId { get; set; }
    public string ScannedBy { get; set; } = string.Empty;
    public DateTime ScannedAt { get; set; } = DateTime.UtcNow;
    public string QrData { get; set; } = string.Empty;
    public bool IsValid { get; set; }
    public string? FailReason { get; set; }
    public string? IpAddress { get; set; }

    // Navigation
    public Event Event { get; set; } = null!;
    public Guest? Guest { get; set; }
    public Gate? Gate { get; set; }
    public Device? Device { get; set; }
}
