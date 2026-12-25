using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Modules.Attendance;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class AttendanceController(
    ITeachingSessionService sessionService,
    IAttendanceService attendanceService) : Controller
{
    [HttpGet]
    public IActionResult Index() => RedirectToAction("Index", "TeachingSessions");

    [HttpGet]
    public async Task<IActionResult> Session(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var sheet = await sessionService.GetAttendanceSheetAsync(id, cancellationToken);
            return View(sheet);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            TempData["ErrorMessage"] = exception.Message;
            return RedirectToAction("Index", "TeachingSessions");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Record(
        Guid teachingSessionId,
        List<AttendanceFormRow>? rows,
        CancellationToken cancellationToken)
    {
        try
        {
            var inputs = (rows ?? [])
                .Select(x => new AttendanceInput(x.EnrollmentId, x.Status, string.IsNullOrWhiteSpace(x.Note) ? null : x.Note.Trim()))
                .ToArray();

            await attendanceService.RecordAsync(teachingSessionId, inputs, cancellationToken);
            TempData["StatusMessage"] = $"Presensi berhasil disimpan untuk {inputs.Length} siswa.";
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            TempData["ErrorMessage"] = exception.Message;
        }

        return RedirectToAction(nameof(Session), new { id = teachingSessionId });
    }
}

public sealed class AttendanceFormRow
{
    public Guid EnrollmentId { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
    public string? Note { get; set; }
}
