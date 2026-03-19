using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Auth.DTOs;

namespace SKCheckin.Application.Features.Auth;

public interface IAuthService
{
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, string? ipAddress = null);
    Task<Result> LogoutAsync(Guid userId);
    Task<Result> ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
    Task<Result<LoginResponse>> RefreshTokenAsync(string refreshToken);
}
