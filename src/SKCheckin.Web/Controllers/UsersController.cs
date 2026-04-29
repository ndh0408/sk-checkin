using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Users;
using SKCheckin.Application.Features.Users.DTOs;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.OrgOwner)]
public class UsersController : Controller
{
    private readonly IUserService _userService;
    private readonly ICurrentUserService _currentUser;

    public UsersController(IUserService userService, ICurrentUserService currentUser)
    {
        _userService = userService;
        _currentUser = currentUser;
    }

    public async Task<IActionResult> Index(int page = 1, int pageSize = 20, string? search = null)
    {
        var isSuperAdmin = _currentUser.Role == UserRole.Admin;
        var createdBy = isSuperAdmin ? null : _currentUser.UserName;

        var result = await _userService.GetAllAsync(page, pageSize, search, createdBy);
        ViewBag.Search = search;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalPages = result.TotalPages;
        ViewBag.IsSuperAdmin = isSuperAdmin;
        return View(result.Data);
    }

    [HttpGet]
    public IActionResult Create()
    {
        ViewBag.IsSuperAdmin = _currentUser.Role == UserRole.Admin;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserRequest request)
    {
        var isSuperAdmin = _currentUser.Role == UserRole.Admin;

        if (!isSuperAdmin && request.Role != UserRole.DoiTac && request.Role != UserRole.NhanVien)
            request = request with { Role = UserRole.DoiTac };

        if (!ModelState.IsValid)
        {
            ViewBag.IsSuperAdmin = isSuperAdmin;
            return View(request);
        }

        var result = await _userService.CreateAsync(request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Tạo lời mời thất bại.");
            ViewBag.IsSuperAdmin = isSuperAdmin;
            return View(request);
        }

        var data = result.Data!;
        var inviteUrl = $"{Request.Scheme}://{Request.Host}/Auth/SetPassword?token={data.Token}";
        await _userService.TrySendInvitationEmailAsync(data.Email, data.FullName, inviteUrl);
        TempData["Success"] = $"Đã tạo lời mời cho {data.FullName} và gửi email kích hoạt.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendInvitation(Guid id)
    {
        var result = await _userService.ResendInvitationAsync(id);
        if (!result.Success)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        var data = result.Data!;
        var inviteUrl = $"{Request.Scheme}://{Request.Host}/Auth/SetPassword?token={data.Token}";
        await _userService.TrySendInvitationEmailAsync(data.Email, data.FullName, inviteUrl);
        TempData["Success"] = $"Đã gửi lại lời mời cho {data.FullName}.";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var result = await _userService.GetByIdAsync(id);
        if (!result.Success) return NotFound();

        var isSuperAdmin = _currentUser.Role == UserRole.Admin;
        if (!isSuperAdmin && result.Data!.Role != UserRole.DoiTac && result.Data.Role != UserRole.NhanVien)
            return Forbid();

        ViewBag.IsSuperAdmin = isSuperAdmin;
        return View(result.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, UpdateUserRequest request)
    {
        var existing = await _userService.GetByIdAsync(id);
        if (!existing.Success) return NotFound();

        var isSuperAdmin = _currentUser.Role == UserRole.Admin;
        if (!isSuperAdmin)
            request = request with { Role = existing.Data!.Role };

        var result = await _userService.UpdateAsync(id, request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Cập nhật thất bại.");
            ViewBag.IsSuperAdmin = isSuperAdmin;
            return View(existing.Data);
        }

        TempData["Success"] = "Cập nhật thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var existing = await _userService.GetByIdAsync(id);
        if (!existing.Success)
        {
            TempData["Error"] = "Không tìm thấy người dùng.";
            return RedirectToAction(nameof(Index));
        }

        var isSuperAdmin = _currentUser.Role == UserRole.Admin;
        if (!isSuperAdmin && existing.Data!.Role != UserRole.DoiTac && existing.Data.Role != UserRole.NhanVien)
        {
            TempData["Error"] = "Không có quyền xóa.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _userService.DeleteAsync(id);
        TempData[result.Success ? "Success" : "Error"] = result.Success ? "Đã xóa tài khoản." : result.Message;
        return RedirectToAction(nameof(Index));
    }
}
