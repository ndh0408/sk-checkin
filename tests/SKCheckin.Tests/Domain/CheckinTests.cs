using SKCheckin.Domain.Entities;

namespace SKCheckin.Tests.Domain;

public class CheckinTests
{
    [Fact]
    public void Checkin_GuestId_IsNullable_DefaultsToNull()
    {
        var checkin = new Checkin();
        Assert.Null(checkin.GuestId);
    }

    [Fact]
    public void Checkin_WithGuestId_StoresValue()
    {
        var guestId = Guid.NewGuid();
        var checkin = new Checkin { GuestId = guestId };
        Assert.Equal(guestId, checkin.GuestId);
    }

    [Fact]
    public void Checkin_InvalidScan_CanHaveNullGuest()
    {
        var checkin = new Checkin
        {
            EventId = Guid.NewGuid(),
            GuestId = null,
            IsValid = false,
            FailReason = "Invalid QR code",
            QrData = "garbage-data",
            ScannedBy = "staff1"
        };

        Assert.Null(checkin.GuestId);
        Assert.Null(checkin.Guest);
        Assert.False(checkin.IsValid);
        Assert.Equal("Invalid QR code", checkin.FailReason);
    }

    [Fact]
    public void Checkin_ValidScan_HasGuestId()
    {
        var guestId = Guid.NewGuid();
        var checkin = new Checkin
        {
            EventId = Guid.NewGuid(),
            GuestId = guestId,
            IsValid = true,
            ScannedBy = "staff1"
        };

        Assert.Equal(guestId, checkin.GuestId);
        Assert.True(checkin.IsValid);
        Assert.Null(checkin.FailReason);
    }

    [Fact]
    public void Checkin_ScannedAt_DefaultsToUtcNow()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);
        var checkin = new Checkin();
        var after = DateTime.UtcNow.AddSeconds(1);

        Assert.InRange(checkin.ScannedAt, before, after);
    }
}
