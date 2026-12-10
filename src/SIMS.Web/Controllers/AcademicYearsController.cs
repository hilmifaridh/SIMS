using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Modules.Onboarding;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class AcademicYearsController(IAcademicYearService academicYearService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var academicYears = await academicYearService.GetAllAsync(cancellationToken);
        return View(academicYears);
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
        return View("Index", academicYears);
    }
}
