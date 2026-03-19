using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class Gate : BaseEntity
{
    public Guid EventId { get; set; }
    public string GateName { get; set; } = string.Empty;
    public string GateCode { get; set; } = string.Empty;
    public string? Location { get; set; }
    public GateStatus Status { get; set; } = GateStatus.Active;
    public int SortOrder { get; set; }

    // Navigation
    public Event Event { get; set; } = null!;
}
