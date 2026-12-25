using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Modules.Staff;

namespace SIMS.Web.Controllers;

[Authorize]
public sealed class StaffController(
    IStaffService staffService,
    IAccessControlService accessControl) : Controller
{
    private const long MaxExcelUploadBytes = 5 * 1024 * 1024;
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        bool includeInactive = false,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        StaffImportResult? importResult = null;
        if (TempData["ImportResultJson"] is string importResultJson)
        {
            importResult = JsonSerializer.Deserialize<StaffImportResult>(importResultJson);
        }

        try
        {
            const int pageSize = 10;
            var allStaff = await staffService.GetStaffAsync(search, includeInactive, cancellationToken);
            var totalItems = allStaff.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            var pagedStaff = allStaff.Skip((page - 1) * pageSize).Take(pageSize).ToArray();

            var options = await staffService.GetPageOptionsAsync(cancellationToken);
            var canManageUsers = await accessControl.IsAllowedAsync("operator.users.manage", new AccessTarget(), cancellationToken);
            var canAssignRoles = await accessControl.IsAllowedAsync("operator.roles.assign", new AccessTarget(), cancellationToken);
            return View(new StaffPageViewModel(pagedStaff, options, search, includeInactive, canManageUsers, canAssignRoles, page, totalPages, totalItems, importResult));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadTemplate(CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await staffService.BuildImportTemplateAsync(cancellationToken);
            return File(bytes, ExcelContentType, "template-import-guru-staf.xlsx");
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
            var result = await staffService.ImportFromExcelAsync(stream, cancellationToken);
            TempData["ImportResultJson"] = JsonSerializer.Serialize(result);

            if (result.Succeeded)
            {
                TempData["StatusMessage"] = $"Impor berhasil: {result.ImportedCount} akun guru/staf ditambahkan.";
            }
            else
            {
                TempData["ErrorMessage"] = $"Impor dibatalkan ({result.Errors.Count} kesalahan ditemukan). Tidak ada akun yang disimpan.";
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
    public async Task<IActionResult> Create(CreateStaffAccountRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await staffService.CreateStaffAccountAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Akun guru/staf berhasil dibuat.";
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
    public async Task<IActionResult> Update(Guid membershipId, UpdateStaffAccountRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await staffService.UpdateStaffAccountAsync(membershipId, request, cancellationToken);
            TempData["StatusMessage"] = "Data akun guru/staf berhasil diperbarui.";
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
    public async Task<IActionResult> AssignRole(AssignStaffRoleRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await staffService.AssignRoleAsync(request, cancellationToken);
            TempData["StatusMessage"] = "Role berhasil ditambahkan.";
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
    public async Task<IActionResult> RevokeRole(Guid roleAssignmentId, CancellationToken cancellationToken)
    {
        try
        {
            await staffService.RevokeRoleAsync(roleAssignmentId, cancellationToken);
            TempData["StatusMessage"] = "Role berhasil dicabut.";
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

public sealed record StaffPageViewModel(
    IReadOnlyList<StaffMemberViewModel> Staff,
    StaffPageOptions Options,
    string? Search,
    bool IncludeInactive,
    bool CanManageUsers,
    bool CanAssignRoles,
    int Page = 1,
    int TotalPages = 1,
    int TotalItems = 0,
    StaffImportResult? ImportResult = null);
