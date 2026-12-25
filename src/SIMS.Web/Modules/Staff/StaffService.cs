using ClosedXML.Excel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Core.Identity;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Staff;

public interface IStaffService
{
    Task<IReadOnlyList<StaffMemberViewModel>> GetStaffAsync(
        string? search = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default);
    Task<StaffPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default);
    Task<Guid> CreateStaffAccountAsync(CreateStaffAccountRequest request, CancellationToken cancellationToken = default);
    Task UpdateStaffAccountAsync(Guid membershipId, UpdateStaffAccountRequest request, CancellationToken cancellationToken = default);
    Task<Guid> AssignRoleAsync(AssignStaffRoleRequest request, CancellationToken cancellationToken = default);
    Task RevokeRoleAsync(Guid roleAssignmentId, CancellationToken cancellationToken = default);
    Task<byte[]> BuildImportTemplateAsync(CancellationToken cancellationToken = default);
    Task<StaffImportResult> ImportFromExcelAsync(Stream stream, CancellationToken cancellationToken = default);
}

public sealed class StaffService(
    SimsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl,
    TimeProvider timeProvider) : IStaffService
{
    public async Task<IReadOnlyList<StaffMemberViewModel>> GetStaffAsync(
        string? search = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("operator.users.read", cancellationToken);

        var query = dbContext.SchoolMemberships
            .AsNoTracking()
            .Include(x => x.User)
            .Where(x => x.SchoolId == schoolId);

        if (!includeInactive)
        {
            query = query.Where(x => x.IsActive);
        }

        var normalizedSearch = search?.Trim();
        if (!string.IsNullOrEmpty(normalizedSearch))
        {
            var lower = normalizedSearch.ToLowerInvariant();
            query = query.Where(x =>
                x.User.DisplayName.ToLower().Contains(lower) ||
                (x.User.Email != null && x.User.Email.ToLower().Contains(lower)) ||
                (x.EmployeeNumber != null && x.EmployeeNumber.ToLower().Contains(lower)));
        }

        var memberships = await query
            .OrderBy(x => x.User.DisplayName)
            .ToListAsync(cancellationToken);

        if (memberships.Count == 0)
        {
            return [];
        }

        var membershipIds = memberships.Select(x => x.Id).ToHashSet();
        var assignments = await dbContext.UserRoleAssignments
            .AsNoTracking()
            .Include(x => x.RoleDefinition)
            .Where(x => x.SchoolId == schoolId && membershipIds.Contains(x.MembershipId) && !x.IsRevoked)
            .OrderBy(x => x.RoleDefinition.Name)
            .ToListAsync(cancellationToken);

        var assignmentsByMembership = assignments
            .GroupBy(x => x.MembershipId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<StaffRoleAssignmentViewModel>)g.Select(a => new StaffRoleAssignmentViewModel(
                    a.Id,
                    a.RoleDefinition.Code,
                    a.RoleDefinition.Name,
                    a.ScopeKind,
                    a.AcademicYearId,
                    a.ScopeId,
                    a.IsRevoked)).ToArray());

        return memberships.Select(m => new StaffMemberViewModel(
            m.Id,
            m.UserId,
            m.User.DisplayName,
            m.User.Email ?? string.Empty,
            m.EmployeeNumber,
            m.IsActive,
            m.JoinedOn,
            assignmentsByMembership.TryGetValue(m.Id, out var roles) ? roles : [])).ToArray();
    }

    public async Task<StaffPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("operator.users.read", cancellationToken);

        var activeYear = await dbContext.AcademicYears
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active, cancellationToken);

        var roles = await dbContext.RoleDefinitions
            .AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.Name)
            .Select(x => new RoleOptionViewModel(x.Code, x.Name))
            .ToListAsync(cancellationToken);

        return new StaffPageOptions(activeYear?.Id, activeYear?.Name, roles);
    }

    public async Task<Guid> CreateStaffAccountAsync(CreateStaffAccountRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var actorUserId = requestContext.UserId
            ?? throw new UnauthorizedAccessException("An authenticated user context is required.");
        await RequirePermissionAsync("operator.users.manage", cancellationToken);

        var roleCodes = (request.RoleCodes ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (roleCodes.Length > 0)
        {
            await RequirePermissionAsync("operator.roles.assign", cancellationToken);
        }

        var displayName = (request.DisplayName ?? string.Empty).Trim();
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var employeeNumber = string.IsNullOrWhiteSpace(request.EmployeeNumber)
            ? null
            : request.EmployeeNumber.Trim().ToUpperInvariant();

        if (displayName.Length is 0 or > 150)
        {
            throw new ArgumentException("Nama lengkap wajib diisi dan maksimal 150 karakter.", nameof(request));
        }
        if (email.Length is 0 or > 256 || !email.Contains('@'))
        {
            throw new ArgumentException("Email yang valid wajib diisi.", nameof(request));
        }
        if (string.IsNullOrWhiteSpace(request.Password))
        {
            throw new ArgumentException("Password awal wajib diisi.", nameof(request));
        }

        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            throw new InvalidOperationException($"Email '{email}' sudah terdaftar di sistem.");
        }

        var roleDefinitions = roleCodes.Length == 0
            ? []
            : await dbContext.RoleDefinitions
                .Where(x => x.IsEnabled && roleCodes.Contains(x.Code))
                .ToListAsync(cancellationToken);

        if (roleDefinitions.Count != roleCodes.Length)
        {
            throw new ArgumentException("Satu atau lebih role yang dipilih tidak valid atau tidak aktif.", nameof(request));
        }

        var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        IDbContextTransaction? transaction = null;
        if (dbContext.Database.IsRelational())
        {
            transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                DisplayName = displayName,
                EmailConfirmed = true
            };

            var identityResult = await userManager.CreateAsync(user, request.Password);
            if (!identityResult.Succeeded)
            {
                var message = string.Join(" ", identityResult.Errors.Select(x => x.Description));
                throw new ArgumentException($"Gagal membuat akun: {message}", nameof(request));
            }

            var membership = new SchoolMembership
            {
                SchoolId = schoolId,
                UserId = user.Id,
                EmployeeNumber = employeeNumber,
                IsActive = true,
                JoinedOn = schoolDate
            };
            dbContext.SchoolMemberships.Add(membership);
            await dbContext.SaveChangesAsync(cancellationToken);

            var nowUtc = timeProvider.GetUtcNow();
            foreach (var role in roleDefinitions)
            {
                dbContext.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    SchoolId = schoolId,
                    MembershipId = membership.Id,
                    RoleDefinitionId = role.Id,
                    ScopeKind = DataScopeKind.School,
                    ValidFrom = schoolDate,
                    AssignedByUserId = actorUserId,
                    AssignedAtUtc = nowUtc,
                    IsRevoked = false
                });
            }

            if (roleDefinitions.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return membership.Id;
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task UpdateStaffAccountAsync(Guid membershipId, UpdateStaffAccountRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("operator.users.manage", cancellationToken);

        var membership = await dbContext.SchoolMemberships
            .Include(x => x.User)
            .SingleOrDefaultAsync(x => x.Id == membershipId && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Data akun guru/staf tidak ditemukan di sekolah aktif.");

        var displayName = (request.DisplayName ?? string.Empty).Trim();
        if (displayName.Length is 0 or > 150)
        {
            throw new ArgumentException("Nama lengkap wajib diisi dan maksimal 150 karakter.", nameof(request));
        }

        membership.User.DisplayName = displayName;
        membership.EmployeeNumber = string.IsNullOrWhiteSpace(request.EmployeeNumber)
            ? null
            : request.EmployeeNumber.Trim().ToUpperInvariant();
        membership.IsActive = request.IsActive;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> AssignRoleAsync(AssignStaffRoleRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var actorUserId = requestContext.UserId
            ?? throw new UnauthorizedAccessException("An authenticated user context is required.");
        await RequirePermissionAsync("operator.roles.assign", cancellationToken);

        var membershipExists = await dbContext.SchoolMemberships.AnyAsync(
            x => x.Id == request.MembershipId && x.SchoolId == schoolId,
            cancellationToken);
        if (!membershipExists)
        {
            throw new KeyNotFoundException("Akun guru/staf tidak ditemukan di sekolah aktif.");
        }

        var roleCode = (request.RoleCode ?? string.Empty).Trim().ToLowerInvariant();
        var role = await dbContext.RoleDefinitions
            .SingleOrDefaultAsync(x => x.Code == roleCode && x.IsEnabled, cancellationToken)
            ?? throw new KeyNotFoundException($"Role '{request.RoleCode}' tidak ditemukan atau tidak aktif.");

        var alreadyAssigned = await dbContext.UserRoleAssignments.AnyAsync(x =>
            x.SchoolId == schoolId &&
            x.MembershipId == request.MembershipId &&
            x.RoleDefinitionId == role.Id &&
            x.ScopeKind == request.ScopeKind &&
            x.AcademicYearId == request.AcademicYearId &&
            x.ScopeId == request.ScopeId &&
            !x.IsRevoked,
            cancellationToken);
        if (alreadyAssigned)
        {
            throw new InvalidOperationException($"Role '{role.Name}' sudah aktif pada akun ini.");
        }

        var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var assignment = new UserRoleAssignment
        {
            SchoolId = schoolId,
            MembershipId = request.MembershipId,
            RoleDefinitionId = role.Id,
            ScopeKind = request.ScopeKind,
            AcademicYearId = request.AcademicYearId,
            ScopeId = request.ScopeId,
            ValidFrom = schoolDate,
            AssignedByUserId = actorUserId,
            AssignedAtUtc = timeProvider.GetUtcNow(),
            IsRevoked = false
        };
        dbContext.UserRoleAssignments.Add(assignment);
        await dbContext.SaveChangesAsync(cancellationToken);
        return assignment.Id;
    }

    public async Task RevokeRoleAsync(Guid roleAssignmentId, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("operator.roles.assign", cancellationToken);

        var assignment = await dbContext.UserRoleAssignments
            .SingleOrDefaultAsync(x => x.Id == roleAssignmentId && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Penugasan role tidak ditemukan di sekolah aktif.");

        if (assignment.IsRevoked)
        {
            return;
        }

        assignment.IsRevoked = true;
        assignment.ValidTo = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<byte[]> BuildImportTemplateAsync(CancellationToken cancellationToken = default)
    {
        RequireSchoolId();
        await RequirePermissionAsync("operator.users.manage", cancellationToken);

        var roles = await dbContext.RoleDefinitions
            .AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        using var workbook = new XLWorkbook();
        var dataSheet = workbook.Worksheets.Add("Data Guru & Staf");
        var headers = new[]
        {
            "Nama Lengkap*",
            "Email*",
            "Password Awal*",
            "NIP / Kode Pegawai",
            "Kode Role"
        };
        for (var col = 1; col <= headers.Length; col++)
        {
            var cell = dataSheet.Cell(1, col);
            cell.Value = headers[col - 1];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E3EEE9");
            cell.Style.Font.FontColor = XLColor.FromHtml("#155845");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }

        dataSheet.Column(1).Width = 28;
        dataSheet.Column(2).Width = 28;
        dataSheet.Column(3).Width = 20;
        dataSheet.Column(4).Width = 20;
        dataSheet.Column(5).Width = 28;
        dataSheet.Column(4).Style.NumberFormat.Format = "@";
        dataSheet.SheetView.FreezeRows(1);

        var guideSheet = workbook.Worksheets.Add("Panduan & Role");
        guideSheet.Cell(1, 1).Value = "Panduan Pengisian Import Guru & Staf";
        guideSheet.Cell(1, 1).Style.Font.Bold = true;
        guideSheet.Cell(1, 1).Style.Font.FontSize = 13;

        var notes = new[]
        {
            ("Nama Lengkap*", "Wajib diisi, maksimal 150 karakter."),
            ("Email*", "Wajib diisi, format email valid dan belum terdaftar di sistem."),
            ("Password Awal*", "Wajib diisi, min. 12 karakter, mengandung huruf besar, kecil, angka, dan simbol."),
            ("NIP / Kode Pegawai", "Opsional, maksimal 40 karakter."),
            ("Kode Role", "Opsional. Lihat daftar kode role di bawah. Pisahkan dengan koma jika lebih dari satu (contoh: guru-mapel,wali-kelas).")
        };
        for (var i = 0; i < notes.Length; i++)
        {
            guideSheet.Cell(3 + i, 1).Value = notes[i].Item1;
            guideSheet.Cell(3 + i, 1).Style.Font.Bold = true;
            guideSheet.Cell(3 + i, 2).Value = notes[i].Item2;
        }

        guideSheet.Cell(10, 1).Value = "Kode Role";
        guideSheet.Cell(10, 2).Value = "Nama Role";
        guideSheet.Cell(10, 1).Style.Font.Bold = true;
        guideSheet.Cell(10, 2).Style.Font.Bold = true;
        guideSheet.Cell(10, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#E3EEE9");
        guideSheet.Cell(10, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#E3EEE9");
        for (var i = 0; i < roles.Count; i++)
        {
            guideSheet.Cell(11 + i, 1).Value = roles[i].Code;
            guideSheet.Cell(11 + i, 2).Value = roles[i].Name;
        }

        guideSheet.Column(1).Width = 28;
        guideSheet.Column(2).Width = 60;

        using var memory = new MemoryStream();
        workbook.SaveAs(memory);
        return memory.ToArray();
    }

    public async Task<StaffImportResult> ImportFromExcelAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var actorUserId = requestContext.UserId
            ?? throw new UnauthorizedAccessException("An authenticated user context is required.");
        await RequirePermissionAsync("operator.users.manage", cancellationToken);

        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception)
        {
            throw new ArgumentException("File tidak dapat dibaca sebagai workbook Excel (.xlsx) yang valid.");
        }

        using (workbook)
        {
            var worksheet = workbook.Worksheets.FirstOrDefault(w =>
                    string.Equals(w.Name.Trim(), "Data Guru & Staf", StringComparison.OrdinalIgnoreCase))
                ?? workbook.Worksheets.FirstOrDefault()
                ?? throw new ArgumentException("Workbook Excel tidak memiliki worksheet.");

            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
            if (lastRow < 1)
            {
                throw new ArgumentException("Worksheet Excel kosong. Gunakan tombol Download Format Excel.");
            }

            var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lastCol = worksheet.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            for (var col = 1; col <= lastCol; col++)
            {
                var h = worksheet.Row(1).Cell(col).GetString().Replace("*", string.Empty).Trim();
                if (!string.IsNullOrEmpty(h) && !headerMap.ContainsKey(h))
                {
                    headerMap[h] = col;
                }
            }

            if (!headerMap.TryGetValue("NAMA LENGKAP", out var nameCol) ||
                !headerMap.TryGetValue("EMAIL", out var emailCol) ||
                !headerMap.TryGetValue("PASSWORD AWAL", out var passCol))
            {
                throw new ArgumentException("Header kolom tidak sesuai template (wajib ada 'Nama Lengkap', 'Email', dan 'Password Awal').");
            }

            headerMap.TryGetValue("NIP / KODE PEGAWAI", out var nipCol);
            headerMap.TryGetValue("KODE ROLE", out var roleCol);

            var roleMap = await dbContext.RoleDefinitions
                .AsNoTracking()
                .Where(x => x.IsEnabled)
                .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
            var canAssignRoles = await accessControl.IsAllowedAsync("operator.roles.assign", new AccessTarget(), cancellationToken);

            var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var errors = new List<StaffImportRowError>();
            var pending = new List<CreateStaffAccountRequest>();
            var totalRows = 0;

            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var row = worksheet.Row(rowNumber);
                var name = row.Cell(nameCol).GetFormattedString().Trim();
                var email = row.Cell(emailCol).GetFormattedString().Trim().ToLowerInvariant();
                var password = row.Cell(passCol).GetFormattedString();
                var nip = nipCol > 0 ? row.Cell(nipCol).GetFormattedString().Trim() : string.Empty;
                var rawRoles = roleCol > 0 ? row.Cell(roleCol).GetFormattedString().Trim() : string.Empty;

                if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(email) &&
                    string.IsNullOrWhiteSpace(password) && string.IsNullOrWhiteSpace(nip) &&
                    string.IsNullOrWhiteSpace(rawRoles))
                {
                    continue;
                }

                totalRows++;
                var rowErrors = new List<string>();
                if (name.Length is 0 or > 150) rowErrors.Add("Nama Lengkap wajib diisi (maks 150 karakter).");
                if (email.Length is 0 or > 256 || !email.Contains('@')) rowErrors.Add("Email tidak valid.");
                else if (!seenEmails.Add(email)) rowErrors.Add($"Email '{email}' duplikat di dalam file.");
                else if (await userManager.FindByEmailAsync(email) is not null) rowErrors.Add($"Email '{email}' sudah terdaftar.");
                if (password.Length < 12) rowErrors.Add("Password minimal 12 karakter.");

                var parsedRoles = rawRoles
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                if (parsedRoles.Length > 0 && !canAssignRoles)
                {
                    rowErrors.Add("Akun Anda tidak memiliki izin menetapkan role.");
                }
                else
                {
                    var unknownRoles = parsedRoles.Where(r => !roleMap.ContainsKey(r)).ToArray();
                    if (unknownRoles.Length > 0)
                    {
                        rowErrors.Add($"Kode role tidak ditemukan: {string.Join(", ", unknownRoles)}.");
                    }
                }

                if (rowErrors.Count > 0)
                {
                    if (errors.Count < 50)
                    {
                        errors.Add(new StaffImportRowError(rowNumber, string.Join(" ", rowErrors)));
                    }
                    continue;
                }

                pending.Add(new CreateStaffAccountRequest(
                    name,
                    email,
                    password,
                    string.IsNullOrWhiteSpace(nip) ? null : nip,
                    parsedRoles));
            }

            if (totalRows == 0)
            {
                throw new ArgumentException("File Excel tidak berisi baris data guru/staf.");
            }
            if (errors.Count > 0)
            {
                return new StaffImportResult(false, totalRows, 0, errors);
            }

            foreach (var item in pending)
            {
                await CreateStaffAccountAsync(item, cancellationToken);
            }

            return new StaffImportResult(true, totalRows, pending.Count, []);
        }
    }

    private async Task<DateOnly> GetCurrentSchoolDateAsync(Guid schoolId, CancellationToken cancellationToken)
    {
        var timeZoneId = await dbContext.Schools
            .AsNoTracking()
            .Where(x => x.Id == schoolId)
            .Select(x => x.TimeZoneId)
            .SingleAsync(cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);
    }

    private async Task RequirePermissionAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var allowed = await accessControl.IsAllowedAsync(permissionCode, new AccessTarget(), cancellationToken);
        if (!allowed)
        {
            throw new UnauthorizedAccessException($"The active role cannot use permission '{permissionCode}'.");
        }
    }

    private Guid RequireSchoolId() =>
        requestContext.SchoolId ?? throw new UnauthorizedAccessException("An active school context is required.");
}
