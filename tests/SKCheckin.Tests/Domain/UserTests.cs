using SKCheckin.Domain.Entities;

namespace SKCheckin.Tests.Domain;

public class UserTests
{
    [Fact]
    public void IsLockedOut_NoLockout_ReturnsFalse()
    {
        var user = new User();
        Assert.False(user.IsLockedOut());
    }

    [Fact]
    public void IsLockedOut_FutureLockout_ReturnsTrue()
    {
        var user = new User { LockoutEnd = DateTime.UtcNow.AddMinutes(10) };
        Assert.True(user.IsLockedOut());
    }

    [Fact]
    public void IsLockedOut_PastLockout_ReturnsFalse()
    {
        var user = new User { LockoutEnd = DateTime.UtcNow.AddMinutes(-1) };
        Assert.False(user.IsLockedOut());
    }

    [Fact]
    public void RecordFailedLogin_LocksOutAfterMaxAttempts()
    {
        var user = new User();
        for (int i = 0; i < 5; i++)
            user.RecordFailedLogin(5, 15);

        Assert.True(user.IsLockedOut());
        Assert.Equal(5, user.FailedLoginCount);
    }

    [Fact]
    public void RecordSuccessfulLogin_ResetsCounterAndLockout()
    {
        var user = new User
        {
            FailedLoginCount = 4,
            LockoutEnd = DateTime.UtcNow.AddMinutes(10)
        };

        user.RecordSuccessfulLogin("127.0.0.1");

        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutEnd);
        Assert.NotNull(user.LastLoginAt);
        Assert.Equal("127.0.0.1", user.LastLoginIp);
    }
}
