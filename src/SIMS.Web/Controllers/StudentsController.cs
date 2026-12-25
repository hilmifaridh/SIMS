using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class StudentsController(
    IStudentEnrollmentService studentEnrollmentService,
    IAccessControlService accessControl) : Controller
{
    private const long MaxExcelUploadBytes = 5 * 1024 * 1024;
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        Guid? classGroupId,
        bool includeInactive = false,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        StudentImportResult? importResult = null;
        if (TempData["ImportResultJson"] is string importResultJson)
        {
            importResult = JsonSerializer.Deserialize<StudentImportResult>(importResultJson);
        }

        try
        {
            const int pageSize = 10;
            var allStudents = await studentEnrollmentService.GetStudentsAsync(search, classGroupId, includeInactive, cancellationToken);
            var totalItems = allStudents.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            var pagedStudents = allStudents.Skip((page - 1) * pageSize).Take(pageSize).ToArray();

            var options = await studentEnrollmentService.GetPageOptionsAsync(cancellationToken);
            var canManage = await accessControl.IsAllowedAsync("academic.student.manage", new AccessTarget(), cancellationToken);
            return View(new StudentsPageViewModel(pagedStudents, options, search, classGroupId, includeInactive, canManage, importResult, page, totalPages, totalItems));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            TempData["ErrorMessage"] = exception.Message;
            return View(new StudentsPageViewModel(
                [],
                new StudentEnrollmentPageOptions(null, null, null, null, null, []),
                search,
                classGroupId,
                includeInactive,
                false,
                importResult));
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadTemplate(CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await studentEnrollmentService.BuildImportTemplateAsync(cancellationToken);
            return File(bytes, ExcelContentType, "template-import-siswa.xlsx");
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportExcel(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            TempData["ErrorMessage"] = "Pilih file Excel (.xlsx) terlebih dahulu.";
            return RedirectToAction(nameof(Index));
        }

        if (file.Length > MaxExcelUploadBytes)
        {
            TempData["ErrorMessage"] = "Ukuran file maksimal 5 MB.";
            return RedirectToAction(nameof(Index));
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            TempData["ErrorMessage"] = "Format file harus .xlsx (Excel Workbook).";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await studentEnrollmentService.ImportFromExcelAsync(stream, cancellationToken);
            TempData["ImportResultJson"] = JsonSerializer.Serialize(result);

            if (result.Succeeded)
            {
                var actorName = User.Identity?.Name ?? "Pengguna";
                TempData["StatusMessage"] = result.EnrolledCount > 0
                    ? $"Impor oleh {actorName} berhasil: {result.ImportedCount} siswa ditambahkan dan {result.EnrolledCount} ditempatkan ke rombel."
                    : $"Impor oleh {actorName} berhasil: {result.ImportedCount} siswa ditambahkan.";
            }
            else
            {
                TempData["ErrorMessage"] =
                    $"Impor dibatalkan karena ditemukan kesalahan pada {result.Errors.Count} baris. Tidak ada data yang disimpan.";
            }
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
    public async Task<IActionResult> CreateStudent(
        StudentRequest request,
        Guid? initialClassGroupId,
        DateOnly? initialStartsOn,
        CancellationToken cancellationToken)
    {
        try
        {
            await studentEnrollmentService.CreateStudentAsync(request, initialClassGroupId, initialStartsOn, cancellationToken);
            TempData["StatusMessage"] = initialClassGroupId is not null
                ? "Siswa baru berhasil ditambahkan dan ditempatkan ke rombel."
                : "Data siswa berhasil ditambahkan.";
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
    public async Task<IActionResult> UpdateStudent(Guid id, StudentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await studentEnrollmentService.UpdateStudentAsync(id, request, cancellationToken);
            TempData["StatusMessage"] = "Data siswa berhasil diperbarui.";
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
    public async Task<IActionResult> Enroll(EnrollStudentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await studentEnrollmentService.EnrollAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Siswa berhasil ditempatkan ke rombel.";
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
    public async Task<IActionResult> Transfer(Guid enrollmentId, TransferEnrollmentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await studentEnrollmentService.TransferAsync(enrollmentId, request, cancellationToken);
            TempData["StatusMessage"] = "Perpindahan rombel siswa berhasil dicatat.";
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
    public async Task<IActionResult> CloseEnrollment(Guid enrollmentId, CloseEnrollmentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await studentEnrollmentService.CloseEnrollmentAsync(enrollmentId, request, cancellationToken);
            TempData["StatusMessage"] = "Penempatan rombel siswa berhasil diakhiri.";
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

public sealed record StudentsPageViewModel(
    IReadOnlyList<StudentViewModel> Students,
    StudentEnrollmentPageOptions Options,
    string? Search,
    Guid? ClassGroupId,
    bool IncludeInactive,
    bool CanManage,
    StudentImportResult? ImportResult = null,
    int Page = 1,
    int TotalPages = 1,
    int TotalItems = 0);
