using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Tests.Domain;

public class EventTests
{
    [Fact]
    public void IsCheckinOpen_ActiveEvent_NoTimeRestrictions_ReturnsTrue()
    {
        var ev = new Event { Status = EventStatus.Active };
        Assert.True(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_DraftEvent_ReturnsFalse()
    {
        var ev = new Event { Status = EventStatus.Draft };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_BeforeStartTime_ReturnsFalse()
    {
        var ev = new Event
        {
            Status = EventStatus.Active,
            CheckinStartTime = DateTime.UtcNow.AddHours(1)
        };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_AfterEndTime_ReturnsFalse()
    {
        var ev = new Event
        {
            Status = EventStatus.Active,
            CheckinEndTime = DateTime.UtcNow.AddHours(-1)
        };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IncrementGuestCount_IncrementsCorrectly()
    {
        var ev = new Event { TotalGuestCount = 5, TotalSlotCount = 10 };
        ev.IncrementGuestCount(3);
        Assert.Equal(6, ev.TotalGuestCount);
        Assert.Equal(13, ev.TotalSlotCount);
    }

    [Fact]
    public void IsCheckinOpen_WithinTimeWindow_ReturnsTrue()
    {
        var ev = new Event
        {
            Status = EventStatus.Active,
            CheckinStartTime = DateTime.UtcNow.AddHours(-1),
            CheckinEndTime = DateTime.UtcNow.AddHours(1)
        };
        Assert.True(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_CompletedEvent_ReturnsFalse()
    {
        var ev = new Event { Status = EventStatus.Completed };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void AllowMultipleCheckin_DefaultsFalse()
    {
        var ev = new Event();
        Assert.False(ev.AllowMultipleCheckin);
        Assert.Equal(1, ev.MaxCheckinPerGuest);
    }

    [Fact]
    public void DecrementGuestCount_NeverGoesBelowZero()
    {
        var ev = new Event { TotalGuestCount = 0, TotalSlotCount = 0 };
        ev.DecrementGuestCount(5);
        Assert.Equal(0, ev.TotalGuestCount);
        Assert.Equal(0, ev.TotalSlotCount);
    }
}
