using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Users;
using SKCheckin.Application.Features.Users.DTOs;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = "SuperAdmin")]
public class UsersController : Controller
{
    private readonly IUserService _userService;

    public UsersController(IUserService userService)
    {
        _userService = userService;
    }

    public async Task<IActionResult> Index(int page = 1, int pageSize = 20, string? search = null)
    {
        var result = await _userService.GetAllAsync(page, pageSize, search);
        ViewBag.Search = search;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalPages = result.TotalPages;
        return View(result.Data);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserRequest request)
    {
        if (!ModelState.IsValid) return View(request);

        var result = await _userService.CreateAsync(request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to create user.");
            return View(request);
        }

        TempData["Success"] = "User created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var result = await _userService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, UpdateUserRequest request)
    {
        if (!ModelState.IsValid)
        {
            var current = await _userService.GetByIdAsync(id);
            return View(current.Data);
        }

        var result = await _userService.UpdateAsync(id, request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to update user.");
            var current = await _userService.GetByIdAsync(id);
            return View(current.Data);
        }

        TempData["Success"] = "User updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var result = await _userService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var result = await _userService.DeleteAsync(id);
        if (!result.Success)
            TempData["Error"] = result.Message ?? "Failed to delete user.";
        else
            TempData["Success"] = "User deleted successfully.";

        return RedirectToAction(nameof(Index));
    }
}
