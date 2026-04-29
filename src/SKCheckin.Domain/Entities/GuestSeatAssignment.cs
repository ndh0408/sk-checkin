using SKCheckin.Domain.Common;

namespace SKCheckin.Domain.Entities;

public class GuestSeatAssignment : BaseEntity
{
    public Guid EventId { get; set; }
    public Guid GuestId { get; set; }
    public string SeatLabel { get; set; } = string.Empty;
    public int SeatOrder { get; set; }

    public Event Event { get; set; } = null!;
    public Guest Guest { get; set; } = null!;
}
