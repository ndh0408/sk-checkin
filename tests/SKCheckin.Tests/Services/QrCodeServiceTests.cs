using SKCheckin.Infrastructure.Services;

namespace SKCheckin.Tests.Services;

public class QrCodeServiceTests
{
    private readonly QrCodeService _sut = new();
    private const string Secret = "TestQrSecret2024AtLeast32Chars!!";

    [Fact]
    public void GenerateQrToken_ReturnsValidFormat()
    {
        var eventId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var invCode = "INV-12345678";

        var token = _sut.GenerateQrToken(eventId, guestId, invCode, Secret);

        Assert.NotNull(token);
        var parts = token.Split('|');
        // v2 format: eventId|guestId|invitationCode|issuedUnix|expiresUnix|signature
        Assert.Equal(6, parts.Length);
        Assert.Equal(eventId.ToString(), parts[0]);
        Assert.Equal(guestId.ToString(), parts[1]);
        Assert.Equal(invCode, parts[2]);
        Assert.True(long.TryParse(parts[3], out var issued) && issued > 0, "issued must be a unix timestamp");
        Assert.True(long.TryParse(parts[4], out var expires) && expires > issued, "expires must be after issued");
        Assert.NotEmpty(parts[5]); // signature
    }

    [Fact]
    public void VerifyQrToken_ValidToken_ReturnsTrue()
    {
        var eventId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var invCode = "INV-ABCD1234";

        var token = _sut.GenerateQrToken(eventId, guestId, invCode, Secret);
        var valid = _sut.VerifyQrToken(token, Secret, out var eid, out var gid, out var ic);

        Assert.True(valid);
        Assert.Equal(eventId, eid);
        Assert.Equal(guestId, gid);
        Assert.Equal(invCode, ic);
    }

    [Fact]
    public void VerifyQrToken_TamperedSignature_ReturnsFalse()
    {
        var token = _sut.GenerateQrToken(Guid.NewGuid(), Guid.NewGuid(), "INV-X", Secret);
        var tampered = token[..^5] + "XXXXX";

        var valid = _sut.VerifyQrToken(tampered, Secret, out _, out _, out _);

        Assert.False(valid);
    }

    [Fact]
    public void VerifyQrToken_WrongSecret_ReturnsFalse()
    {
        var token = _sut.GenerateQrToken(Guid.NewGuid(), Guid.NewGuid(), "INV-X", Secret);

        var valid = _sut.VerifyQrToken(token, "WrongSecret!WrongSecret!WrongSecret!", out _, out _, out _);

        Assert.False(valid);
    }

    [Fact]
    public void VerifyQrToken_EmptyString_ReturnsFalse()
    {
        Assert.False(_sut.VerifyQrToken("", Secret, out _, out _, out _));
        Assert.False(_sut.VerifyQrToken(null!, Secret, out _, out _, out _));
    }

    [Fact]
    public void VerifyQrToken_InvalidGuid_ReturnsFalse()
    {
        var valid = _sut.VerifyQrToken("not-a-guid|also-not|inv|sig", Secret, out _, out _, out _);
        Assert.False(valid);
    }

    [Fact]
    public void GenerateQrImage_ReturnsPngBytes()
    {
        var token = _sut.GenerateQrToken(Guid.NewGuid(), Guid.NewGuid(), "INV-IMG", Secret);
        var bytes = _sut.GenerateQrImage(token, 300);

        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 100); // Minimum size for a PNG
        // PNG magic bytes
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal(0x50, bytes[1]); // P
        Assert.Equal(0x4E, bytes[2]); // N
        Assert.Equal(0x47, bytes[3]); // G
    }

    [Fact]
    public void GenerateQrToken_DifferentInputs_DifferentTokens()
    {
        var eventId = Guid.NewGuid();
        var t1 = _sut.GenerateQrToken(eventId, Guid.NewGuid(), "INV-1", Secret);
        var t2 = _sut.GenerateQrToken(eventId, Guid.NewGuid(), "INV-2", Secret);

        Assert.NotEqual(t1, t2);
    }
}
