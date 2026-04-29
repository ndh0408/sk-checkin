using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Tests.Domain;

public class GuestTests
{
    [Fact]
    public void MarkCheckedIn_SetsStatusAndTime()
    {
        var guest = new Guest();
        guest.MarkCheckedIn("Gate A", "admin");

        Assert.Equal(CheckinStatus.CheckedIn, guest.CheckinStatus);
        Assert.NotNull(guest.CheckinTime);
        Assert.Equal("Gate A", guest.CheckinGate);
        Assert.Equal("admin", guest.CheckinBy);
    }

    [Fact]
    public void CanCheckin_NotCheckedIn_ReturnsTrue()
    {
        var guest = new Guest { CheckinStatus = CheckinStatus.NotCheckedIn };
        Assert.True(guest.CanCheckin());
    }

    [Fact]
    public void CanCheckin_AlreadyCheckedIn_ReturnsFalse()
    {
        var guest = new Guest { CheckinStatus = CheckinStatus.CheckedIn };
        Assert.False(guest.CanCheckin());
    }

    [Fact]
    public void CanCheckin_Cancelled_ReturnsFalse()
    {
        var guest = new Guest { CheckinStatus = CheckinStatus.Cancelled };
        Assert.False(guest.CanCheckin());
    }

    [Fact]
    public void MarkCheckedIn_UpdatesAllFields()
    {
        var guest = new Guest
        {
            CheckinStatus = CheckinStatus.NotCheckedIn,
            CheckinTime = null,
            CheckinGate = null,
            CheckinBy = null
        };

        var before = DateTime.UtcNow;
        guest.MarkCheckedIn("VIP Gate", "operator1");

        Assert.Equal(CheckinStatus.CheckedIn, guest.CheckinStatus);
        Assert.NotNull(guest.CheckinTime);
        Assert.True(guest.CheckinTime >= before);
        Assert.Equal("VIP Gate", guest.CheckinGate);
        Assert.Equal("operator1", guest.CheckinBy);
    }

    [Fact]
    public void RevokeQr_ClearsTokenAndDate()
    {
        var guest = new Guest
        {
            QrToken = "some-token",
            QrGeneratedAt = DateTime.UtcNow
        };

        guest.RevokeQr();

        Assert.Equal(string.Empty, guest.QrToken);
        Assert.Null(guest.QrGeneratedAt);
    }
}
