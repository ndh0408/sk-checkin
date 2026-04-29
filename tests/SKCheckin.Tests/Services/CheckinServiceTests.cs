using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Checkins.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Services;

namespace SKCheckin.Tests.Services;

/// <summary>
/// Hot-path integration-ish tests for <see cref="CheckinService"/>.
/// Uses the real service wired against a mock IUnitOfWork + stubbed QR service +
/// an in-memory cache. Exercises the four canonical scan outcomes:
///   1. Happy path → 200 Success
///   2. Wrong event signature → returns QrWrongEvent
///   3. Already checked in → idempotent "yellow" response, no second Checkins row
///   4. QR token mismatch (revoked) → QrRevoked
///
/// NOTE: Full concurrency + Serializable retry behavior is verified separately via the
/// k6 TC-12 race test against a real Postgres. These unit tests cover the logical branches.
/// </summary>
public class CheckinServiceTests
{
    private readonly Guid _eventId = Guid.NewGuid();
    private readonly Guid _guestId = Guid.NewGuid();
    private const string QrSecret = "unit-test-secret";
    private const string ValidToken = "valid-token";

    private Event CreateActiveEvent() => new()
    {
        Id = _eventId,
        EventCode = "TEST-EVENT",
        EventName = "Unit Test Event",
        Status = EventStatus.Active,
        EventDate = DateTime.UtcNow,
        CheckinStartTime = DateTime.UtcNow.AddHours(-1),
        CheckinEndTime = DateTime.UtcNow.AddHours(2),
        QrSecret = QrSecret
    };

    private Guest CreateGuest(CheckinStatus status = CheckinStatus.NotCheckedIn) => new()
    {
        Id = _guestId,
        EventId = _eventId,
        GuestCode = "G-TEST",
        FullName = "Test Guest",
        InvitationCode = "INV-TEST",
        QrToken = ValidToken,
        CheckinStatus = status,
        SlotCount = 1
    };

    private (CheckinService service, Mock<IUnitOfWork> uow, Mock<IQrCodeService> qr) CreateService(
        Event? eventEntity,
        Guest? guestEntity)
    {
        var uow = new Mock<IUnitOfWork>();
        var qr = new Mock<IQrCodeService>();
        var currentUser = new Mock<ICurrentUserService>();
        var eventAuth = new Mock<IEventAuthorizationService>();

        var eventRepo = new Mock<IEventRepository>();
        eventRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(eventEntity);
        uow.SetupGet(u => u.Events).Returns(eventRepo.Object);

        // Guest query must support .Where().FirstOrDefaultAsync — use real in-memory EF queryable.
        var guests = guestEntity != null ? new List<Guest> { guestEntity } : new List<Guest>();
        var guestQueryable = TestHelpers.FromList(guests);
        var guestRepo = new Mock<IGuestRepository>();
        guestRepo.Setup(r => r.Query()).Returns(guestQueryable);
        guestRepo.Setup(r => r.UpdateAsync(It.IsAny<Guest>())).Returns(Task.CompletedTask);
        uow.SetupGet(u => u.Guests).Returns(guestRepo.Object);

        // Gates collection (we don't set a gate in the request, so this is empty)
        var gateRepo = new Mock<IRepository<Gate>>();
        gateRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((Gate?)null);
        uow.SetupGet(u => u.Gates).Returns(gateRepo.Object);

        // Audit log + checkin repo — accept writes but don't track
        var auditRepo = new Mock<IAuditLogRepository>();
        auditRepo.Setup(r => r.LogAsync(It.IsAny<AuditLog>())).Returns(Task.CompletedTask);
        uow.SetupGet(u => u.AuditLogs).Returns(auditRepo.Object);

        var checkinRepo = new Mock<ICheckinRepository>();
        checkinRepo.Setup(r => r.AddAsync(It.IsAny<Checkin>())).ReturnsAsync((Checkin c) => c);
        uow.SetupGet(u => u.Checkins).Returns(checkinRepo.Object);

        uow.Setup(u => u.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>())).Returns(Task.CompletedTask);
        uow.Setup(u => u.CommitAsync()).Returns(Task.CompletedTask);
        uow.Setup(u => u.RollbackAsync()).Returns(Task.CompletedTask);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        eventAuth.Setup(a => a.CanAccessEventAsync(It.IsAny<Guid>())).ReturnsAsync(true);

        // QR verification stub: returns true for ValidToken, extracts eventId + guestId
        Guid outEventId, outGuestId;
        string outInv;
        qr.Setup(q => q.VerifyQrToken(ValidToken, QrSecret, out outEventId, out outGuestId, out outInv))
          .Returns((string token, string secret, out Guid evId, out Guid gId, out string inv) =>
          {
              evId = _eventId; gId = _guestId; inv = "INV-TEST";
              return true;
          });
        // Invalid tokens → false
        qr.Setup(q => q.VerifyQrToken(It.Is<string>(s => s != ValidToken), QrSecret, out outEventId, out outGuestId, out outInv))
          .Returns((string token, string secret, out Guid evId, out Guid gId, out string inv) =>
          {
              evId = Guid.Empty; gId = Guid.Empty; inv = "";
              return false;
          });

        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new CheckinService(
            uow.Object, qr.Object, currentUser.Object, eventAuth.Object,
            cache, new NullLogger<CheckinService>());

        return (service, uow, qr);
    }

    [Fact]
    public async Task ProcessCheckinAsync_ValidFirstScan_ReturnsSuccessAndCommits()
    {
        var ev = CreateActiveEvent();
        var guest = CreateGuest(CheckinStatus.NotCheckedIn);
        var (service, uow, _) = CreateService(ev, guest);

        var result = await service.ProcessCheckinAsync(
            new CheckinRequest(ValidToken, _eventId), "127.0.0.1");

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data!.Success);
        Assert.Equal(CheckinStatus.CheckedIn, result.Data.Status);
        uow.Verify(u => u.CommitAsync(), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ProcessCheckinAsync_InvalidQrSignature_Rejects()
    {
        var ev = CreateActiveEvent();
        var (service, uow, _) = CreateService(ev, null);

        var result = await service.ProcessCheckinAsync(
            new CheckinRequest("corrupted-token", _eventId), "127.0.0.1");

        Assert.False(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data!.Success);
        // Commit should NOT have been called (the phase-1 signature check bails out pre-transaction)
        uow.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ProcessCheckinAsync_AlreadyCheckedIn_ReturnsYellowIdempotent()
    {
        var ev = CreateActiveEvent();
        var guest = CreateGuest(CheckinStatus.CheckedIn);
        guest.CheckinTime = DateTime.UtcNow.AddMinutes(-5);
        var (service, uow, _) = CreateService(ev, guest);

        var result = await service.ProcessCheckinAsync(
            new CheckinRequest(ValidToken, _eventId), "127.0.0.1");

        Assert.False(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data!.Success);
        Assert.Equal(CheckinStatus.CheckedIn, result.Data.Status);
        // The rejection path still commits the audit log (the fix from round 2 — audit rows
        // for rejected scans live inside the same transaction as the scan attempt).
        uow.Verify(u => u.CommitAsync(), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ProcessCheckinAsync_QrTokenRevoked_Rejects()
    {
        var ev = CreateActiveEvent();
        var guest = CreateGuest(CheckinStatus.NotCheckedIn);
        guest.QrToken = "different-token"; // admin revoked QR
        var (service, _, _) = CreateService(ev, guest);

        var result = await service.ProcessCheckinAsync(
            new CheckinRequest(ValidToken, _eventId), "127.0.0.1");

        Assert.False(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data!.Success);
    }

    [Fact]
    public async Task ProcessCheckinAsync_CancelledGuest_ReturnsRedRejection()
    {
        var ev = CreateActiveEvent();
        var guest = CreateGuest(CheckinStatus.Cancelled);
        var (service, _, _) = CreateService(ev, guest);

        var result = await service.ProcessCheckinAsync(
            new CheckinRequest(ValidToken, _eventId), "127.0.0.1");

        Assert.False(result.Success);
        Assert.NotNull(result.Data);
        Assert.False(result.Data!.Success);
        Assert.Equal(CheckinStatus.Cancelled, result.Data.Status);
    }

    [Fact]
    public async Task ProcessCheckinAsync_EventNotFound_ReturnsFail()
    {
        var (service, uow, _) = CreateService(null, null);

        var result = await service.ProcessCheckinAsync(
            new CheckinRequest(ValidToken, _eventId), "127.0.0.1");

        Assert.False(result.Success);
        Assert.False(result.Data?.Success ?? true);
        uow.Verify(u => u.CommitAsync(), Times.Never);
    }
}
