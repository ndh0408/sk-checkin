using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Tests.Domain;

public class EventTests
{
    [Fact]
    public void IsCheckinOpen_ActiveEvent_DuringEventWindow_ReturnsTrue()
    {
        // EventDate = now, no explicit checkin times → window is EventDate-2h to EventDate+24h
        var ev = new Event { Status = EventStatus.Active, EventDate = DateTime.UtcNow };
        Assert.True(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_DraftEvent_InWindow_ReturnsTrue()
    {
        // Draft events also allow checkin when time arrives (auto-activate)
        var ev = new Event { Status = EventStatus.Draft, EventDate = DateTime.UtcNow };
        Assert.True(ev.IsCheckinOpen());
    }

    [Fact]
    public void TryActivate_DraftInWindow_BecomesActive()
    {
        var ev = new Event { Status = EventStatus.Draft, EventDate = DateTime.UtcNow };
        Assert.True(ev.TryActivate());
        Assert.Equal(EventStatus.Active, ev.Status);
    }

    [Fact]
    public void TryActivate_DraftNotYet_StaysDraft()
    {
        var ev = new Event { Status = EventStatus.Draft, EventDate = DateTime.UtcNow.AddDays(1) };
        Assert.False(ev.TryActivate());
        Assert.Equal(EventStatus.Draft, ev.Status);
    }

    [Fact]
    public void IsCheckinOpen_EventNotStartedYet_ReturnsFalse()
    {
        // Event is tomorrow, no CheckinStartTime → default start = EventDate - 2h = still future
        var ev = new Event
        {
            Status = EventStatus.Active,
            EventDate = DateTime.UtcNow.AddDays(1)
        };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_BeforeExplicitStartTime_ReturnsFalse()
    {
        var ev = new Event
        {
            Status = EventStatus.Active,
            EventDate = DateTime.UtcNow,
            CheckinStartTime = DateTime.UtcNow.AddHours(1)
        };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_AfterExplicitEndTime_ReturnsFalse()
    {
        var ev = new Event
        {
            Status = EventStatus.Active,
            EventDate = DateTime.UtcNow.AddHours(-5),
            CheckinEndTime = DateTime.UtcNow.AddHours(-1)
        };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_EventEndDatePassed_ReturnsFalse()
    {
        // EventDate was yesterday, EventEndDate was yesterday too, no explicit checkin times
        var ev = new Event
        {
            Status = EventStatus.Active,
            EventDate = DateTime.UtcNow.AddDays(-2),
            EventEndDate = DateTime.UtcNow.AddDays(-1)
        };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_WithinExplicitWindow_ReturnsTrue()
    {
        var ev = new Event
        {
            Status = EventStatus.Active,
            EventDate = DateTime.UtcNow,
            CheckinStartTime = DateTime.UtcNow.AddHours(-1),
            CheckinEndTime = DateTime.UtcNow.AddHours(1)
        };
        Assert.True(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_CompletedEvent_ReturnsFalse()
    {
        var ev = new Event { Status = EventStatus.Completed, EventDate = DateTime.UtcNow };
        Assert.False(ev.IsCheckinOpen());
    }

    [Fact]
    public void IsCheckinOpen_2HoursBeforeEvent_ReturnsTrue()
    {
        // Event in 1.5h → default start = EventDate - 2h = 0.5h ago → should be open
        var ev = new Event
        {
            Status = EventStatus.Active,
            EventDate = DateTime.UtcNow.AddHours(1.5)
        };
        Assert.True(ev.IsCheckinOpen());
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
    public void DecrementGuestCount_NeverGoesBelowZero()
    {
        var ev = new Event { TotalGuestCount = 0, TotalSlotCount = 0 };
        ev.DecrementGuestCount(5);
        Assert.Equal(0, ev.TotalGuestCount);
        Assert.Equal(0, ev.TotalSlotCount);
    }
}
