using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class TeachingAssignmentsController(
    ITeachingAssignmentService teachingAssignmentService,
    IAccessControlService accessControl) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(
        Guid? classGroupId,
        Guid? teacherMembershipId,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        try
        {
            const int pageSize = 10;
            var allAssignments = await teachingAssignmentService.GetAssignmentsAsync(classGroupId, teacherMembershipId, cancellationToken);
            var totalItems = allAssignments.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            var pagedAssignments = allAssignments.Skip((page - 1) * pageSize).Take(pageSize).ToArray();

            var options = await teachingAssignmentService.GetPageOptionsAsync(cancellationToken);
            var canManage = await accessControl.IsAllowedAsync("academic.assignment.manage", new AccessTarget(), cancellationToken);
            return View(new TeachingAssignmentsPageViewModel(pagedAssignments, options, classGroupId, teacherMembershipId, canManage, page, totalPages, totalItems));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateTeachingAssignmentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await teachingAssignmentService.CreateAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Penugasan mengajar berhasil ditambahkan.";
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
    public async Task<IActionResult> Update(Guid id, CreateTeachingAssignmentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await teachingAssignmentService.UpdateAsync(id, request, cancellationToken);
            TempData["StatusMessage"] = "Penugasan mengajar berhasil diperbarui.";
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
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await teachingAssignmentService.DeleteAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Penugasan mengajar berhasil dihapus.";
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

public sealed record TeachingAssignmentsPageViewModel(
    IReadOnlyList<TeachingAssignmentViewModel> Assignments,
    TeachingAssignmentPageOptions Options,
    Guid? ClassGroupId,
    Guid? TeacherMembershipId,
    bool CanManage,
    int Page = 1,
    int TotalPages = 1,
    int TotalItems = 0);
