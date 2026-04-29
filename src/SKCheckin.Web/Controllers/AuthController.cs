using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Auth;
using SKCheckin.Application.Features.Auth.DTOs;
using SKCheckin.Application.Features.Users;
using SKCheckin.Application.Features.Users.DTOs;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Web.Controllers;

public class AuthController : Controller
{
    private readonly IAuthService _authService;
    private readonly IUserService _userService;
    private readonly IEmailService _emailService;

    public AuthController(IAuthService authService, IUserService userService, IEmailService emailService)
    {
        _authService = authService;
        _userService = userService;
        _emailService = emailService;
    }

    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string username, string password, bool rememberMe = false, string? returnUrl = null)
    {
        var result = await _authService.LoginAsync(new LoginRequest(username, password), HttpContext.Connection.RemoteIpAddress?.ToString());
        if (!result.Success)
        {
            ViewBag.Error = result.Message;
            ViewBag.ReturnUrl = returnUrl;
            ViewBag.Username = username;
            ViewBag.RememberMe = rememberMe;
            return View();
        }

        var principal = _authService.BuildClaimsPrincipal(result.Data!);
        var expiry = rememberMe ? TimeSpan.FromDays(30) : TimeSpan.FromHours(8);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = rememberMe, ExpiresUtc = DateTimeOffset.UtcNow.Add(expiry) });

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        if (result.Data!.User.Role == UserRole.NhanVien)
            return RedirectToAction("Index", "Scanner");

        return RedirectToAction("Index", "Dashboard");
    }

    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userId, out var id)) return RedirectToAction("Login");

        var result = await _userService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [Authorize]
    public IActionResult Activity()
    {
        // Renders a page that fetches /api/audit?userId={currentUserId} via JS.
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userId, out var id))
            await _authService.LogoutAsync(id);

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    [AllowAnonymous]
    public IActionResult SetPassword(string? token = null)
    {
        if (string.IsNullOrEmpty(token))
            return RedirectToAction("Login");

        ViewBag.Token = token;
        return View();
    }

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPassword(SetPasswordRequest request)
    {
        var result = await _userService.SetPasswordAsync(request);
        if (!result.Success)
        {
            ViewBag.Token = request.Token;
            ViewBag.Error = result.Message;
            return View();
        }

        TempData["Success"] = result.Message;
        return RedirectToAction("Login");
    }

    [AllowAnonymous]
    public IActionResult ForgotPassword() => View();

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        var result = await _authService.ForgotPasswordAsync(email);

        if (result.Success && result.Data != null)
        {
            var resetUrl = $"{Request.Scheme}://{Request.Host}/Auth/ResetPassword?token={result.Data}";
            var user = await _userService.GetByEmailAsync(email);
            var fullName = user?.Data?.FullName ?? email;
            await _emailService.SendResetPasswordEmailAsync(email, fullName, resetUrl);
        }

        // Always show success to prevent email enumeration
        ViewBag.Success = true;
        ViewBag.Email = email;
        return View();
    }

    [AllowAnonymous]
    public IActionResult ResetPassword(string? token = null)
    {
        if (string.IsNullOrEmpty(token))
            return RedirectToAction("Login");

        ViewBag.Token = token;
        return View();
    }

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        var result = await _authService.ResetPasswordAsync(request);
        if (!result.Success)
        {
            ViewBag.Token = request.Token;
            ViewBag.Error = result.Message;
            return View();
        }

        TempData["Success"] = result.Message;
        return RedirectToAction("Login");
    }

    [Authorize]
    public IActionResult ChangePassword() => View();

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
    {
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
            return RedirectToAction("Login");
        var result = await _authService.ChangePasswordAsync(userId, new ChangePasswordRequest(currentPassword, newPassword, confirmPassword));
        ViewBag.Message = result.Message;
        ViewBag.Success = result.Success;
        return View();
    }
}
