using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class AcademicMastersController(IAcademicMasterService academicMasterService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try
        {
            var classGroups = await academicMasterService.GetClassGroupsAsync(cancellationToken);
            var subjects = await academicMasterService.GetSubjectsAsync(cancellationToken);
            var previousYears = await academicMasterService.GetPreviousAcademicYearsAsync(cancellationToken);
            var copySources = await academicMasterService.GetCopySourcesAsync(cancellationToken);
            var canEdit = await academicMasterService.CanEditBeforeYearStartsAsync(cancellationToken);
            return View(new AcademicMasterPageViewModel(classGroups, subjects, previousYears, copySources, canEdit));
        }
        catch (InvalidOperationException exception)
        {
            TempData["ErrorMessage"] = exception.Message;
            return View(new AcademicMasterPageViewModel([], [], [], [], false));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateClassGroup(ClassGroupRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.CreateClassGroupAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Rombel berhasil ditambahkan.";
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            TempData["ErrorMessage"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateClassGroup(Guid id, ClassGroupRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.UpdateClassGroupAsync(id, request, cancellationToken);
            TempData["StatusMessage"] = "Rombel berhasil diperbarui.";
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
    public async Task<IActionResult> DeleteClassGroup(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.DeleteClassGroupAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Rombel berhasil dihapus.";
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
    public async Task<IActionResult> CreateSubject(SubjectRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.CreateSubjectAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Mata pelajaran berhasil ditambahkan.";
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            TempData["ErrorMessage"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSubject(Guid id, SubjectRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.UpdateSubjectAsync(id, request, cancellationToken);
            TempData["StatusMessage"] = "Mata pelajaran berhasil diperbarui.";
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
    public async Task<IActionResult> DeleteSubject(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.DeleteSubjectAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Mata pelajaran berhasil dihapus.";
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
    public async Task<IActionResult> CopyFromAcademicYear(
        Guid sourceAcademicYearId,
        IReadOnlyCollection<Guid>? classGroupIds,
        IReadOnlyCollection<Guid>? subjectIds,
        CancellationToken cancellationToken)
    {
        try
        {
            await academicMasterService.CopyFromAcademicYearAsync(
                new AcademicMasterCopySelection(
                    sourceAcademicYearId,
                    classGroupIds ?? [],
                    subjectIds ?? []),
                cancellationToken);
            TempData["StatusMessage"] = "Rombel dan mata pelajaran berhasil disalin dari tahun ajaran sumber.";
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
}

public sealed record AcademicMasterPageViewModel(
    IReadOnlyList<ClassGroupViewModel> ClassGroups,
    IReadOnlyList<SubjectViewModel> Subjects,
    IReadOnlyList<AcademicYearOptionViewModel> PreviousAcademicYears,
    IReadOnlyList<AcademicMasterCopySourceViewModel> CopySources,
    bool CanEditBeforeYearStarts);
