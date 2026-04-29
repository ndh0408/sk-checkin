using Moq;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Users;
using SKCheckin.Application.Features.Users.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Services;

namespace SKCheckin.Tests.Services;

public class UserServiceTests
{
    private readonly Mock<IUnitOfWork> _uowMock;
    private readonly Mock<ICurrentUserService> _currentUserMock;
    private readonly Mock<IEmailService> _emailMock;
    private readonly Mock<ILogger<UserService>> _loggerMock;
    private readonly Mock<IRepository<User>> _userRepoMock;
    private readonly UserService _sut;

    public UserServiceTests()
    {
        _uowMock = new Mock<IUnitOfWork>();
        _currentUserMock = new Mock<ICurrentUserService>();
        _emailMock = new Mock<IEmailService>();
        _loggerMock = new Mock<ILogger<UserService>>();
        _userRepoMock = new Mock<IRepository<User>>();
        var auditRepo = new Mock<IAuditLogRepository>();
        auditRepo.Setup(x => x.LogAsync(It.IsAny<AuditLog>())).Returns(Task.CompletedTask);
        _uowMock.Setup(x => x.Users).Returns(_userRepoMock.Object);
        _uowMock.Setup(x => x.AuditLogs).Returns(auditRepo.Object);
        _userRepoMock.Setup(x => x.Query()).Returns(TestHelpers.EmptyQueryable<User>());
        _uowMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _sut = new UserService(_uowMock.Object, _currentUserMock.Object, _emailMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task UpdateAsync_NonAdmin_CannotAssignAdminRole()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, Role = UserRole.NhanVien, Email = "test@test.com", FullName = "Test" };
        _userRepoMock.Setup(x => x.GetByIdAsync(userId)).ReturnsAsync(user);
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.QuanLy);

        var request = new UpdateUserRequest("test@test.com", "Test", UserRole.Admin, true);
        var result = await _sut.UpdateAsync(userId, request);

        Assert.False(result.Success);
        Assert.Contains("quyền", result.Message!);
    }

    [Fact]
    public async Task UpdateAsync_NonAdmin_CannotAssignQuanLyRole()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, Role = UserRole.NhanVien, Email = "test@test.com", FullName = "Test" };
        _userRepoMock.Setup(x => x.GetByIdAsync(userId)).ReturnsAsync(user);
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.QuanLy);

        var request = new UpdateUserRequest("test@test.com", "Test", UserRole.QuanLy, true);
        var result = await _sut.UpdateAsync(userId, request);

        Assert.False(result.Success);
    }

    [Fact]
    public async Task UpdateAsync_NonAdmin_CannotEditAdminUser()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, Role = UserRole.Admin, Email = "admin@test.com", FullName = "Admin" };
        _userRepoMock.Setup(x => x.GetByIdAsync(userId)).ReturnsAsync(user);
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.QuanLy);

        var request = new UpdateUserRequest("admin@test.com", "Admin", UserRole.DoiTac, true);
        var result = await _sut.UpdateAsync(userId, request);

        Assert.False(result.Success);
        Assert.Contains("quản trị viên", result.Message!);
    }

    [Fact]
    public async Task UpdateAsync_Admin_CanAssignAnyRole()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, Role = UserRole.NhanVien, Email = "test@test.com", FullName = "Test" };
        _userRepoMock.Setup(x => x.GetByIdAsync(userId)).ReturnsAsync(user);
        _userRepoMock.Setup(x => x.UpdateAsync(It.IsAny<User>())).Returns(Task.CompletedTask);
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.Admin);

        var request = new UpdateUserRequest("test@test.com", "Test", UserRole.Admin, true);
        var result = await _sut.UpdateAsync(userId, request);

        Assert.True(result.Success);
    }

    [Fact]
    public async Task UpdateAsync_NonAdmin_CanAssignDoiTac()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, Role = UserRole.NhanVien, Email = "test@test.com", FullName = "Test" };
        _userRepoMock.Setup(x => x.GetByIdAsync(userId)).ReturnsAsync(user);
        _userRepoMock.Setup(x => x.UpdateAsync(It.IsAny<User>())).Returns(Task.CompletedTask);
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.QuanLy);

        var request = new UpdateUserRequest("test@test.com", "Test", UserRole.DoiTac, true);
        var result = await _sut.UpdateAsync(userId, request);

        Assert.True(result.Success);
    }

    [Fact]
    public async Task CreateAsync_NonAdmin_CannotCreateAdmin()
    {
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.QuanLy);

        var request = new CreateUserRequest("Admin User", "admin@test.com", UserRole.Admin);
        var result = await _sut.CreateAsync(request);

        Assert.False(result.Success);
    }

    [Fact]
    public async Task CreateAsync_NonAdmin_CanCreateNhanVien()
    {
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.QuanLy);
        _userRepoMock.Setup(x => x.Query()).Returns(TestHelpers.EmptyQueryable<User>());
        _userRepoMock.Setup(x => x.AddAsync(It.IsAny<User>())).ReturnsAsync((User u) => u);

        var request = new CreateUserRequest("Staff", "staff@test.com", UserRole.NhanVien);
        var result = await _sut.CreateAsync(request);

        Assert.True(result.Success);
    }

    [Fact]
    public async Task UpdateAsync_NotFound_ReturnsFail()
    {
        _userRepoMock.Setup(x => x.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((User?)null);
        _currentUserMock.Setup(x => x.Role).Returns(UserRole.Admin);

        var result = await _sut.UpdateAsync(Guid.NewGuid(), new UpdateUserRequest("e@e.com", "N", UserRole.NhanVien, true));

        Assert.False(result.Success);
    }
}
