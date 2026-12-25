using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Modules.Onboarding;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class AcademicYearsController(
    IAcademicYearService academicYearService,
    IAccessControlService accessControl) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default)
    {
        const int pageSize = 10;
        var allYears = await academicYearService.GetAllAsync(cancellationToken);
        var totalItems = allYears.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);
        ViewData["Page"] = page;
        ViewData["TotalPages"] = totalPages;
        ViewData["TotalItems"] = totalItems;
        ViewData["CanManage"] = await accessControl.IsAllowedAsync("academic.year.manage", new AccessTarget(), cancellationToken);
        return View(allYears.Skip((page - 1) * pageSize).Take(pageSize).ToArray());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AcademicYearRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await ReRenderAsync(request, cancellationToken);
        }

        try
        {
            await academicYearService.CreateAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Tahun ajaran berhasil dibuat sebagai draft.";
            return RedirectToAction(nameof(Index));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return await ReRenderAsync(request, cancellationToken);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await academicYearService.ActivateAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Tahun ajaran aktif berhasil diperbarui.";
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            TempData["ErrorMessage"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await academicYearService.CloseAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Tahun ajaran berhasil ditutup.";
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            TempData["ErrorMessage"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> ReRenderAsync(AcademicYearRequest request, CancellationToken cancellationToken)
    {
        var academicYears = await academicYearService.GetAllAsync(cancellationToken);
        ViewData["Form"] = request;
        ViewData["CanManage"] = await accessControl.IsAllowedAsync("academic.year.manage", new AccessTarget(), cancellationToken);
        return View("Index", academicYears);
    }
}
