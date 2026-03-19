using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Users;
using SKCheckin.Application.Features.Users.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class UserService : IUserService
{
    private readonly IUnitOfWork _uow;
    private readonly ILogger<UserService> _logger;

    public UserService(IUnitOfWork uow, ILogger<UserService> logger)
    {
        _uow = uow;
        _logger = logger;
    }

    public async Task<PagedResult<UserListDto>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null)
    {
        var query = _uow.Users.Query();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u => u.FullName.Contains(search) || u.Username.Contains(search) || u.Email.Contains(search));

        var total = await query.CountAsync();
        var items = await query.OrderBy(u => u.FullName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserListDto(u.Id, u.Username, u.Email, u.FullName, u.Role, u.IsActive, u.LastLoginAt, u.CreatedAt))
            .ToListAsync();

        return PagedResult<UserListDto>.Ok(items, total, page, pageSize);
    }

    public async Task<Result<UserListDto>> GetByIdAsync(Guid id)
    {
        var u = await _uow.Users.GetByIdAsync(id);
        if (u == null) return Result<UserListDto>.Fail("User not found.");
        return Result<UserListDto>.Ok(new UserListDto(u.Id, u.Username, u.Email, u.FullName, u.Role, u.IsActive, u.LastLoginAt, u.CreatedAt));
    }

    public async Task<Result<UserListDto>> CreateAsync(CreateUserRequest request)
    {
        var exists = await _uow.Users.Query().AnyAsync(u => u.Username == request.Username || u.Email == request.Email);
        if (exists) return Result<UserListDto>.Fail("Username or email already exists.");

        var user = new User
        {
            Username = request.Username,
            Email = request.Email,
            FullName = request.FullName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = request.Role,
            IsActive = true
        };

        await _uow.Users.AddAsync(user);
        await _uow.SaveChangesAsync();

        _logger.LogInformation("User {Username} created with role {Role}", request.Username, request.Role);
        return Result<UserListDto>.Ok(new UserListDto(user.Id, user.Username, user.Email, user.FullName, user.Role, user.IsActive, user.LastLoginAt, user.CreatedAt));
    }

    public async Task<Result> UpdateAsync(Guid id, UpdateUserRequest request)
    {
        var user = await _uow.Users.GetByIdAsync(id);
        if (user == null) return Result.Fail("User not found.");

        user.Email = request.Email;
        user.FullName = request.FullName;
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        await _uow.Users.UpdateAsync(user);
        await _uow.SaveChangesAsync();
        return Result.Ok("User updated.");
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        await _uow.Users.SoftDeleteAsync(id);
        await _uow.SaveChangesAsync();
        return Result.Ok("User deleted.");
    }
}
