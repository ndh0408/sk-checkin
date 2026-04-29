using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Auth.DTOs;

namespace SKCheckin.Application.Features.Auth;

public interface IAuthService
{
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, string? ipAddress = null);
    Task<Result> LogoutAsync(Guid userId);
    Task<Result> ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
    Task<Result<LoginResponse>> RefreshTokenAsync(string refreshToken);
    Task<Result<string>> ForgotPasswordAsync(string email);
    Task<Result> ResetPasswordAsync(ResetPasswordRequest request);

    /// <summary>Build ClaimsPrincipal from login response for cookie auth.</summary>
    System.Security.Claims.ClaimsPrincipal BuildClaimsPrincipal(LoginResponse loginResponse);
}
