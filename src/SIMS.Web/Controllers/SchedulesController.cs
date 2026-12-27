using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Modules.Scheduling;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class SchedulesController(IScheduleService scheduleService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try
        {
            return View(await scheduleService.GetPageAsync(cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AddEvent(CreateCalendarEventRequest request, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var removed = await scheduleService.AddEventAsync(request, cancellationToken);
            return $"Kalender disimpan. {removed} sesi kosong pada tanggal tersebut dihapus.";
        });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> DeleteEvent(Guid id, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            await scheduleService.DeleteEventAsync(id, cancellationToken);
            return "Kegiatan dihapus. Klik Buat Sesi lagi untuk mengisi tanggal tersebut.";
        });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> AddSchedule(CreateWeeklyScheduleRequest request, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            await scheduleService.AddScheduleAsync(request, cancellationToken);
            return "Jadwal mingguan ditambahkan.";
        });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> DeleteSchedule(Guid id, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var removed = await scheduleService.DeleteScheduleAsync(id, cancellationToken);
            return $"Jadwal dihapus, beserta {removed} sesi kosong yang akan datang.";
        });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Generate(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var result = await scheduleService.GenerateAsync(from, to, cancellationToken);
            return $"{result.Created} sesi dibuat. Dilewati: {result.SkippedByCalendar} karena libur/ujian, " +
                   $"{result.SkippedExisting} karena sudah ada.";
        });

    private async Task<IActionResult> RunAsync(Func<Task<string>> action)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Lengkapi semua isian dengan benar.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            TempData["StatusMessage"] = await action();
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
