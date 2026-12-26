using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Modules.Attendance;
using SIMS.Web.Core;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class TeachingSessionsController(
    ITeachingSessionService sessionService,
    /*IAccessControlService accessControl) : Controller*/
    IAccessControlService accessControl,
    ICurrentRequestContext requestContext) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(
        DateOnly? date,
        Guid? classGroupId,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        try
        {
            const int pageSize = 10;
            var allSessions = await sessionService.GetSessionsAsync(date, classGroupId, cancellationToken);
            var totalItems = allSessions.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            var paged = allSessions.Skip((page - 1) * pageSize).Take(pageSize).ToArray();

            var options = await sessionService.GetPageOptionsAsync(cancellationToken);
            var canManage = await accessControl.IsAllowedAsync("academic.assignment.manage", new AccessTarget(), cancellationToken);
            //var canReadAttendance = await accessControl.IsAllowedAsync("jurnal.presensi.read", new AccessTarget(), cancellationToken);
            var canReadAttendance = await accessControl.IsAllowedAsync("jurnal.presensi.read", new AccessTarget(), cancellationToken)
                || allSessions.Any(x => x.TeacherMembershipId == requestContext.MembershipId);
            return View(new TeachingSessionsPageViewModel(paged, options, date, classGroupId, canManage, canReadAttendance, page, totalPages, totalItems));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateTeachingSessionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await sessionService.CreateAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Jadwal / sesi mengajar berhasil ditambahkan.";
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
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await sessionService.CancelAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Sesi mengajar berhasil dibatalkan.";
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
            await sessionService.DeleteAsync(id, cancellationToken);
            TempData["StatusMessage"] = "Sesi mengajar berhasil dihapus.";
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

public sealed record TeachingSessionsPageViewModel(
    IReadOnlyList<TeachingSessionViewModel> Sessions,
    TeachingSessionPageOptions Options,
    DateOnly? Date,
    Guid? ClassGroupId,
    bool CanManage,
    bool CanReadAttendance,
    int Page = 1,
    int TotalPages = 1,
    int TotalItems = 0);
