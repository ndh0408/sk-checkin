using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class Device : BaseEntity
{
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceName { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public Guid? LastUserId { get; set; }
    public DeviceStatus Status { get; set; } = DeviceStatus.Offline;
    public string? UserAgent { get; set; }
    public string? IpAddress { get; set; }

    // Navigation
    public User? LastUser { get; set; }
}
