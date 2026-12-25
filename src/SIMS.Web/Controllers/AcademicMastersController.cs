using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class AcademicMastersController(
    IAcademicMasterService academicMasterService,
    IAccessControlService accessControl) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int classPage = 1, int subjectPage = 1, CancellationToken cancellationToken = default)
    {
        try
        {
            const int pageSize = 10;
            var allClassGroups = await academicMasterService.GetClassGroupsAsync(cancellationToken);
            var allSubjects = await academicMasterService.GetSubjectsAsync(cancellationToken);
            var previousYears = await academicMasterService.GetPreviousAcademicYearsAsync(cancellationToken);
            var copySources = await academicMasterService.GetCopySourcesAsync(cancellationToken);
            var canEdit = await academicMasterService.CanEditBeforeYearStartsAsync(cancellationToken);
            var canManageClasses = await accessControl.IsAllowedAsync("academic.class.manage", new AccessTarget(), cancellationToken);
            var canManageSubjects = await accessControl.IsAllowedAsync("academic.subject.manage", new AccessTarget(), cancellationToken);

            var classTotalPages = Math.Max(1, (int)Math.Ceiling(allClassGroups.Count / (double)pageSize));
            classPage = Math.Clamp(classPage, 1, classTotalPages);
            var subjectTotalPages = Math.Max(1, (int)Math.Ceiling(allSubjects.Count / (double)pageSize));
            subjectPage = Math.Clamp(subjectPage, 1, subjectTotalPages);

            return View(new AcademicMasterPageViewModel(
                allClassGroups.Skip((classPage - 1) * pageSize).Take(pageSize).ToArray(),
                allSubjects.Skip((subjectPage - 1) * pageSize).Take(pageSize).ToArray(),
                previousYears,
                copySources,
                canEdit,
                classPage,
                classTotalPages,
                allClassGroups.Count,
                subjectPage,
                subjectTotalPages,
                allSubjects.Count,
                canManageClasses,
                canManageSubjects));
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
    bool CanEditBeforeYearStarts,
    int ClassPage = 1,
    int ClassTotalPages = 1,
    int ClassTotalItems = 0,
    int SubjectPage = 1,
    int SubjectTotalPages = 1,
    int SubjectTotalItems = 0,
    bool CanManageClasses = false,
    bool CanManageSubjects = false);
