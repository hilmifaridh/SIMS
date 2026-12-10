using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Modules.Academics;

public interface IStudentEnrollmentService
{
    Task<IReadOnlyList<StudentViewModel>> GetStudentsAsync(
        string? search = null,
        Guid? classGroupId = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default);
    Task<StudentEnrollmentPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default);
    Task<Guid> CreateStudentAsync(
        StudentRequest request,
        Guid? initialClassGroupId = null,
        DateOnly? initialStartsOn = null,
        CancellationToken cancellationToken = default);
    Task UpdateStudentAsync(Guid studentId, StudentRequest request, CancellationToken cancellationToken = default);
    Task<Guid> EnrollAsync(EnrollStudentRequest request, CancellationToken cancellationToken = default);
    Task<Guid> TransferAsync(Guid enrollmentId, TransferEnrollmentRequest request, CancellationToken cancellationToken = default);
    Task CloseEnrollmentAsync(Guid enrollmentId, CloseEnrollmentRequest request, CancellationToken cancellationToken = default);
    Task<byte[]> BuildImportTemplateAsync(CancellationToken cancellationToken = default);
    Task<StudentImportResult> ImportFromExcelAsync(Stream stream, CancellationToken cancellationToken = default);
}

public sealed partial class StudentEnrollmentService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl,
    TimeProvider timeProvider) : IStudentEnrollmentService
{
    [GeneratedRegex(@"^\d{10}$", RegexOptions.CultureInvariant)]
    private static partial Regex NisnRegex();

    public async Task<IReadOnlyList<StudentViewModel>> GetStudentsAsync(
        string? search = null,
        Guid? classGroupId = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.read", cancellationToken);

        var studentQuery = dbContext.Students
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId);

        if (!includeInactive)
        {
            studentQuery = studentQuery.Where(x => x.IsActive);
        }

        var normalizedSearch = search?.Trim();
        if (!string.IsNullOrEmpty(normalizedSearch))
        {
            var upperSearch = normalizedSearch.ToUpperInvariant();
            var lowerSearch = normalizedSearch.ToLowerInvariant();
            studentQuery = studentQuery.Where(x =>
                x.LocalStudentNumber.ToUpper().Contains(upperSearch) ||
                (x.Nisn != null && x.Nisn.Contains(normalizedSearch)) ||
                x.FullName.ToLower().Contains(lowerSearch));
        }

        var students = await studentQuery
            .OrderBy(x => x.FullName)
            .ThenBy(x => x.LocalStudentNumber)
            .ToListAsync(cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        Dictionary<Guid, List<StudentEnrollmentViewModel>> enrollmentsByStudent = [];

        if (activeYear is not null && students.Count > 0)
        {
            var studentIds = students.Select(x => x.Id).ToHashSet();
            var enrollmentRows = await dbContext.StudentEnrollments
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId &&
                            x.AcademicYearId == activeYear.Id &&
                            studentIds.Contains(x.StudentId))
                .Join(
                    dbContext.ClassGroups.AsNoTracking().Where(c => c.SchoolId == schoolId && c.AcademicYearId == activeYear.Id),
                    enrollment => enrollment.ClassGroupId,
                    classGroup => classGroup.Id,
                    (enrollment, classGroup) => new
                    {
                        enrollment.StudentId,
                        ViewModel = new StudentEnrollmentViewModel(
                            enrollment.Id,
                            classGroup.Id,
                            classGroup.Code,
                            classGroup.Name,
                            enrollment.StartsOn,
                            enrollment.EndsOn,
                            enrollment.Status)
                    })
                .ToListAsync(cancellationToken);

            foreach (var row in enrollmentRows)
            {
                if (!enrollmentsByStudent.TryGetValue(row.StudentId, out var list))
                {
                    list = [];
                    enrollmentsByStudent[row.StudentId] = list;
                }
                list.Add(row.ViewModel);
            }
        }

        var result = new List<StudentViewModel>(students.Count);
        foreach (var student in students)
        {
            var history = enrollmentsByStudent.TryGetValue(student.Id, out var list)
                ? list.OrderByDescending(x => x.Status == EnrollmentStatus.Active)
                      .ThenByDescending(x => x.StartsOn)
                      .ToArray()
                : [];
            var activeEnrollment = history.FirstOrDefault(x => x.Status == EnrollmentStatus.Active);

            if (classGroupId is Guid filterClassId && activeEnrollment?.ClassGroupId != filterClassId)
            {
                continue;
            }

            result.Add(new StudentViewModel(
                student.Id,
                student.LocalStudentNumber,
                student.Nisn,
                student.FullName,
                student.BirthDate,
                student.IsActive,
                activeEnrollment,
                history));
        }

        return result;
    }

    public async Task<StudentEnrollmentPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.read", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        if (activeYear is null)
        {
            return new StudentEnrollmentPageOptions(null, null, null, null, null, []);
        }

        var classGroups = await dbContext.ClassGroups
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
            .OrderBy(x => x.GradeLevel)
            .ThenBy(x => x.Code)
            .Select(x => new ClassGroupViewModel(x.Id, x.Code, x.Name, x.GradeLevel))
            .ToListAsync(cancellationToken);

        var currentDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var defaultEffectiveDate = ClampToAcademicYear(currentDate, activeYear);

        return new StudentEnrollmentPageOptions(
            activeYear.Id,
            activeYear.Name,
            activeYear.StartsOn,
            activeYear.EndsOn,
            defaultEffectiveDate,
            classGroups);
    }

    public async Task<Guid> CreateStudentAsync(
        StudentRequest request,
        Guid? initialClassGroupId = null,
        DateOnly? initialStartsOn = null,
        CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

        var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var (nis, nisn, fullName) = ValidateAndNormalizeStudentRequest(request, schoolDate);

        if (initialClassGroupId is not null && !request.IsActive)
        {
            throw new ArgumentException("Siswa berstatus nonaktif tidak dapat langsung ditempatkan ke rombel.", nameof(request));
        }

        await EnsureUniqueStudentIdentifiersAsync(schoolId, null, nis, nisn, cancellationToken);

        IDbContextTransaction? transaction = null;
        if (initialClassGroupId is not null && dbContext.Database.IsRelational())
        {
            transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var student = new Student
            {
                SchoolId = schoolId,
                LocalStudentNumber = nis,
                Nisn = nisn,
                FullName = fullName,
                BirthDate = request.BirthDate,
                IsActive = request.IsActive
            };
            dbContext.Students.Add(student);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (initialClassGroupId is Guid classGroupId)
            {
                var activeYear = await RequireActiveAcademicYearAsync(schoolId, cancellationToken);
                var startsOn = initialStartsOn ?? ClampToAcademicYear(schoolDate, activeYear);
                await AddInitialEnrollmentAsync(schoolId, activeYear, student.Id, classGroupId, startsOn, cancellationToken);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return student.Id;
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

    public async Task UpdateStudentAsync(Guid studentId, StudentRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

        var student = await dbContext.Students
            .SingleOrDefaultAsync(x => x.Id == studentId && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Data siswa tidak ditemukan di sekolah aktif.");

        var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var (nis, nisn, fullName) = ValidateAndNormalizeStudentRequest(request, schoolDate);
        await EnsureUniqueStudentIdentifiersAsync(schoolId, studentId, nis, nisn, cancellationToken);

        student.LocalStudentNumber = nis;
        student.Nisn = nisn;
        student.FullName = fullName;
        student.BirthDate = request.BirthDate;
        student.IsActive = request.IsActive;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> EnrollAsync(EnrollStudentRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

        var activeYear = await RequireActiveAcademicYearAsync(schoolId, cancellationToken);
        var student = await dbContext.Students
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == request.StudentId && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Data siswa tidak ditemukan di sekolah aktif.");
        if (!student.IsActive)
        {
            throw new InvalidOperationException("Siswa berstatus nonaktif tidak dapat ditempatkan ke rombel.");
        }

        return await AddInitialEnrollmentAsync(schoolId, activeYear, student.Id, request.ClassGroupId, request.StartsOn, cancellationToken);
    }

    public async Task<Guid> TransferAsync(Guid enrollmentId, TransferEnrollmentRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

        var activeYear = await RequireActiveAcademicYearAsync(schoolId, cancellationToken);
        var current = await dbContext.StudentEnrollments
            .SingleOrDefaultAsync(x =>
                x.Id == enrollmentId &&
                x.SchoolId == schoolId &&
                x.AcademicYearId == activeYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Data penempatan rombel tidak ditemukan pada tahun ajaran aktif.");

        if (current.Status != EnrollmentStatus.Active)
        {
            throw new InvalidOperationException("Hanya penempatan rombel berstatus aktif yang dapat dipindahkan.");
        }
        if (current.ClassGroupId == request.TargetClassGroupId)
        {
            throw new ArgumentException("Pilih rombel tujuan yang berbeda dari rombel saat ini.", nameof(request));
        }

        await EnsureClassGroupExistsInYearAsync(schoolId, activeYear.Id, request.TargetClassGroupId, cancellationToken);
        EnsureDateInAcademicYear(request.EffectiveDate, activeYear, "Tanggal efektif pindah rombel");

        if (request.EffectiveDate < current.StartsOn)
        {
            throw new ArgumentException(
                $"Tanggal efektif pindah ({request.EffectiveDate:dd MMM yyyy}) tidak boleh lebih awal dari tanggal mulai rombel saat ini ({current.StartsOn:dd MMM yyyy}).",
                nameof(request));
        }

        if (await HasAttendanceAsync(current.Id, request.EffectiveDate, inclusive: true, cancellationToken))
        {
            throw new InvalidOperationException(
                "Tidak dapat memindahkan rombel pada tanggal tersebut karena sudah ada presensi pada rombel sebelumnya di tanggal yang sama atau setelahnya.");
        }

        var previousEndsOn = request.EffectiveDate > current.StartsOn
            ? request.EffectiveDate.AddDays(-1)
            : current.StartsOn;

        IDbContextTransaction? transaction = null;
        if (dbContext.Database.IsRelational())
        {
            transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            current.Status = EnrollmentStatus.Transferred;
            current.EndsOn = previousEndsOn;
            await dbContext.SaveChangesAsync(cancellationToken);

            var replacement = new StudentEnrollment
            {
                SchoolId = schoolId,
                AcademicYearId = activeYear.Id,
                ClassGroupId = request.TargetClassGroupId,
                StudentId = current.StudentId,
                StartsOn = request.EffectiveDate,
                EndsOn = null,
                Status = EnrollmentStatus.Active
            };
            dbContext.StudentEnrollments.Add(replacement);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return replacement.Id;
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

    public async Task CloseEnrollmentAsync(Guid enrollmentId, CloseEnrollmentRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

        if (request.Status is not (EnrollmentStatus.Withdrawn or EnrollmentStatus.Graduated))
        {
            throw new ArgumentException("Status penutupan penempatan hanya boleh Keluar atau Lulus.", nameof(request));
        }

        var activeYear = await RequireActiveAcademicYearAsync(schoolId, cancellationToken);
        var current = await dbContext.StudentEnrollments
            .SingleOrDefaultAsync(x =>
                x.Id == enrollmentId &&
                x.SchoolId == schoolId &&
                x.AcademicYearId == activeYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Data penempatan rombel tidak ditemukan pada tahun ajaran aktif.");

        if (current.Status != EnrollmentStatus.Active)
        {
            throw new InvalidOperationException("Hanya penempatan rombel berstatus aktif yang dapat diakhiri.");
        }

        EnsureDateInAcademicYear(request.EndsOn, activeYear, "Tanggal berakhir penempatan");
        if (request.EndsOn < current.StartsOn)
        {
            throw new ArgumentException(
                $"Tanggal berakhir ({request.EndsOn:dd MMM yyyy}) tidak boleh lebih awal dari tanggal mulai ({current.StartsOn:dd MMM yyyy}).",
                nameof(request));
        }

        if (await HasAttendanceAsync(current.Id, request.EndsOn, inclusive: false, cancellationToken))
        {
            throw new InvalidOperationException(
                "Tidak dapat mengakhiri penempatan pada tanggal tersebut karena sudah ada presensi setelah tanggal berakhir.");
        }

        current.Status = request.Status;
        current.EndsOn = request.EndsOn;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<byte[]> BuildImportTemplateAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        var classGroups = activeYear is null
            ? []
            : await dbContext.ClassGroups
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
                .OrderBy(x => x.GradeLevel)
                .ThenBy(x => x.Code)
                .ToListAsync(cancellationToken);
        var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var defaultStart = activeYear is null ? schoolDate : ClampToAcademicYear(schoolDate, activeYear);

        using var workbook = new XLWorkbook();

        var dataSheet = workbook.Worksheets.Add("Data Siswa");
        var headers = new[]
        {
            "NIS*",
            "NISN",
            "Nama Lengkap*",
            "Tanggal Lahir",
            "Kode Rombel",
            "Tanggal Mulai Penempatan"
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

        // Format kolom sebagai teks untuk NIS, NISN, dan Kode Rombel agar nol di depan tidak hilang di Excel
        dataSheet.Column(1).Style.NumberFormat.Format = "@";
        dataSheet.Column(2).Style.NumberFormat.Format = "@";
        dataSheet.Column(4).Style.DateFormat.Format = "yyyy-mm-dd";
        dataSheet.Column(5).Style.NumberFormat.Format = "@";
        dataSheet.Column(6).Style.DateFormat.Format = "yyyy-mm-dd";

        dataSheet.Column(1).Width = 18;
        dataSheet.Column(2).Width = 16;
        dataSheet.Column(3).Width = 32;
        dataSheet.Column(4).Width = 18;
        dataSheet.Column(5).Width = 18;
        dataSheet.Column(6).Width = 26;
        dataSheet.SheetView.FreezeRows(1);

        var guideSheet = workbook.Worksheets.Add("Panduan & Rombel");
        guideSheet.Cell(1, 1).Value = "Panduan Pengisian Import Siswa";
        guideSheet.Cell(1, 1).Style.Font.Bold = true;
        guideSheet.Cell(1, 1).Style.Font.FontSize = 13;

        var notes = new[]
        {
            ("NIS*", "Wajib diisi, maksimal 40 karakter, dan unik dalam sekolah (contoh: 2027001)."),
            ("NISN", "Opsional. Jika diisi, wajib tepat 10 digit angka dan unik (contoh: 0123456789)."),
            ("Nama Lengkap*", "Wajib diisi, maksimal 200 karakter."),
            ("Tanggal Lahir", "Opsional. Format YYYY-MM-DD atau DD/MM/YYYY (contoh: 2011-05-14)."),
            ("Kode Rombel", "Opsional. Isi sesuai daftar Kode Rombel di bawah jika ingin langsung menempatkan siswa ke rombel tahun aktif."),
            ("Tanggal Mulai Penempatan", $"Opsional (dipakai jika Kode Rombel diisi). Default: {defaultStart:yyyy-MM-dd}. Harus di dalam rentang tahun ajaran aktif.")
        };

        for (var i = 0; i < notes.Length; i++)
        {
            var row = i + 3;
            guideSheet.Cell(row, 1).Value = notes[i].Item1;
            guideSheet.Cell(row, 1).Style.Font.Bold = true;
            guideSheet.Cell(row, 2).Value = notes[i].Item2;
        }

        guideSheet.Cell(10, 1).Value = "Contoh Baris Data (salin format ke sheet 'Data Siswa', jangan isi di sheet ini)";
        guideSheet.Cell(10, 1).Style.Font.Bold = true;
        for (var col = 1; col <= headers.Length; col++)
        {
            guideSheet.Cell(11, col).Value = headers[col - 1];
            guideSheet.Cell(11, col).Style.Font.Bold = true;
            guideSheet.Cell(11, col).Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F0");
        }
        var sampleClassCode = classGroups.FirstOrDefault()?.Code ?? "X-A";
        guideSheet.Cell(12, 1).Value = "2027001";
        guideSheet.Cell(12, 2).Value = "'0123456789";
        guideSheet.Cell(12, 3).Value = "Ahmad Fauzan";
        guideSheet.Cell(12, 4).Value = "2011-05-14";
        guideSheet.Cell(12, 5).Value = sampleClassCode;
        guideSheet.Cell(12, 6).Value = defaultStart.ToString("yyyy-MM-dd");

        guideSheet.Cell(14, 1).Value = activeYear is null
            ? "Belum ada tahun ajaran aktif (Kode Rombel belum tersedia)"
            : $"Daftar Kode Rombel Tahun Ajaran Aktif ({activeYear.Name})";
        guideSheet.Cell(14, 1).Style.Font.Bold = true;

        guideSheet.Cell(15, 1).Value = "Kode Rombel";
        guideSheet.Cell(15, 2).Value = "Nama Rombel";
        guideSheet.Cell(15, 3).Value = "Tingkat";
        for (var col = 1; col <= 3; col++)
        {
            guideSheet.Cell(15, col).Style.Font.Bold = true;
            guideSheet.Cell(15, col).Style.Fill.BackgroundColor = XLColor.FromHtml("#E3EEE9");
        }

        if (classGroups.Count == 0)
        {
            guideSheet.Cell(16, 1).Value = "-";
            guideSheet.Cell(16, 2).Value = "Belum ada rombel pada tahun ajaran aktif";
        }
        else
        {
            for (var i = 0; i < classGroups.Count; i++)
            {
                var row = 16 + i;
                guideSheet.Cell(row, 1).Value = classGroups[i].Code;
                guideSheet.Cell(row, 2).Value = classGroups[i].Name;
                guideSheet.Cell(row, 3).Value = classGroups[i].GradeLevel;
            }
        }

        guideSheet.Column(1).Width = 28;
        guideSheet.Column(2).Width = 56;
        guideSheet.Column(3).Width = 24;
        guideSheet.Column(4).Width = 18;
        guideSheet.Column(5).Width = 18;
        guideSheet.Column(6).Width = 26;

        using var memory = new MemoryStream();
        workbook.SaveAs(memory);
        return memory.ToArray();
    }

    public async Task<StudentImportResult> ImportFromExcelAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.student.manage", cancellationToken);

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
                    string.Equals(w.Name.Trim(), "Data Siswa", StringComparison.OrdinalIgnoreCase))
                ?? workbook.Worksheets.FirstOrDefault()
                ?? throw new ArgumentException("Workbook Excel tidak memiliki worksheet.");

            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
            if (lastRow < 1)
            {
                throw new ArgumentException("Worksheet Excel kosong. Gunakan tombol Download Format Excel untuk mengunduh template.");
            }

            var headerMap = BuildImportHeaderMap(worksheet.Row(1));
            if (!headerMap.TryGetValue("NIS", out var nisCol) ||
                !headerMap.TryGetValue("NAMA LENGKAP", out var nameCol))
            {
                throw new ArgumentException(
                    "Header kolom tidak sesuai template (wajib ada kolom 'NIS' dan 'Nama Lengkap'). Gunakan Download Format Excel.");
            }

            headerMap.TryGetValue("NISN", out var nisnCol);
            headerMap.TryGetValue("TANGGAL LAHIR", out var birthDateCol);
            headerMap.TryGetValue("KODE ROMBEL", out var classCodeCol);
            headerMap.TryGetValue("TANGGAL MULAI PENEMPATAN", out var startsOnCol);

            var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
            var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
            var classGroupsByCode = activeYear is null
                ? new Dictionary<string, ClassGroup>(StringComparer.OrdinalIgnoreCase)
                : await dbContext.ClassGroups
                    .AsNoTracking()
                    .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
                    .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);

            var existingNis = await dbContext.Students
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId)
                .Select(x => x.LocalStudentNumber)
                .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, cancellationToken);
            var existingNisn = (await dbContext.Students
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId && x.Nisn != null)
                .Select(x => x.Nisn!)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

            var seenNis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenNisn = new HashSet<string>(StringComparer.Ordinal);
            var pendingRows = new List<(Student Student, Guid? ClassGroupId, DateOnly? StartsOn)>();
            var errors = new List<StudentImportRowError>();
            const int maxRows = 2000;
            var totalDataRows = 0;

            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var row = worksheet.Row(rowNumber);
                var rawNis = ReadCellAsText(row.Cell(nisCol));
                var rawNisn = nisnCol > 0 ? ReadCellAsText(row.Cell(nisnCol)) : string.Empty;
                var rawName = ReadCellAsText(row.Cell(nameCol));
                var rawClassCode = classCodeCol > 0 ? ReadCellAsText(row.Cell(classCodeCol)) : string.Empty;
                var birthCell = birthDateCol > 0 ? row.Cell(birthDateCol) : null;
                var startsCell = startsOnCol > 0 ? row.Cell(startsOnCol) : null;

                var isCompletelyEmpty = string.IsNullOrWhiteSpace(rawNis) &&
                    string.IsNullOrWhiteSpace(rawNisn) &&
                    string.IsNullOrWhiteSpace(rawName) &&
                    string.IsNullOrWhiteSpace(rawClassCode) &&
                    (birthCell is null || birthCell.IsEmpty()) &&
                    (startsCell is null || startsCell.IsEmpty());
                if (isCompletelyEmpty)
                {
                    continue;
                }

                totalDataRows++;
                if (totalDataRows > maxRows)
                {
                    throw new ArgumentException($"Jumlah baris melebihi batas maksimal {maxRows} siswa per unggahan.");
                }

                var rowErrors = new List<string>();
                DateOnly? birthDate = null;
                if (birthCell is not null && !birthCell.IsEmpty())
                {
                    if (!TryReadCellAsDate(birthCell, out var parsedBirth))
                    {
                        rowErrors.Add("Format Tanggal Lahir tidak valid (gunakan YYYY-MM-DD atau DD/MM/YYYY).");
                    }
                    else
                    {
                        birthDate = parsedBirth;
                    }
                }

                string normalizedNis = string.Empty;
                string? normalizedNisn = null;
                string normalizedName = string.Empty;
                try
                {
                    (normalizedNis, normalizedNisn, normalizedName) = ValidateAndNormalizeStudentRequest(
                        new StudentRequest(rawNis, rawNisn, rawName, birthDate),
                        schoolDate);
                }
                catch (ArgumentException ex)
                {
                    rowErrors.Add(ex.Message);
                }

                if (!string.IsNullOrEmpty(normalizedNis))
                {
                    if (!seenNis.Add(normalizedNis))
                    {
                        rowErrors.Add($"NIS {normalizedNis} duplikat di dalam file Excel.");
                    }
                    else if (existingNis.Contains(normalizedNis))
                    {
                        rowErrors.Add($"NIS {normalizedNis} sudah terdaftar di sekolah.");
                    }
                }

                if (normalizedNisn is not null)
                {
                    if (!seenNisn.Add(normalizedNisn))
                    {
                        rowErrors.Add($"NISN {normalizedNisn} duplikat di dalam file Excel.");
                    }
                    else if (existingNisn.Contains(normalizedNisn))
                    {
                        rowErrors.Add($"NISN {normalizedNisn} sudah terdaftar di sekolah.");
                    }
                }

                Guid? targetClassGroupId = null;
                DateOnly? targetStartsOn = null;
                if (!string.IsNullOrWhiteSpace(rawClassCode))
                {
                    var classCode = rawClassCode.Trim().ToUpperInvariant();
                    if (activeYear is null)
                    {
                        rowErrors.Add("Tidak dapat menempatkan ke rombel karena belum ada tahun ajaran aktif.");
                    }
                    else if (!classGroupsByCode.TryGetValue(classCode, out var classGroup))
                    {
                        rowErrors.Add($"Kode rombel '{classCode}' tidak ditemukan pada tahun ajaran aktif {activeYear.Name}.");
                    }
                    else
                    {
                        targetClassGroupId = classGroup.Id;
                        if (startsCell is not null && !startsCell.IsEmpty())
                        {
                            if (!TryReadCellAsDate(startsCell, out var parsedStartsOn))
                            {
                                rowErrors.Add("Format Tanggal Mulai Penempatan tidak valid.");
                            }
                            else if (parsedStartsOn < activeYear.StartsOn || parsedStartsOn > activeYear.EndsOn)
                            {
                                rowErrors.Add($"Tanggal Mulai Penempatan harus di dalam rentang {activeYear.Name}.");
                            }
                            else
                            {
                                targetStartsOn = parsedStartsOn;
                            }
                        }
                        else
                        {
                            targetStartsOn = ClampToAcademicYear(schoolDate, activeYear);
                        }
                    }
                }

                if (rowErrors.Count > 0)
                {
                    if (errors.Count < 50)
                    {
                        errors.Add(new StudentImportRowError(rowNumber, string.Join(" ", rowErrors)));
                    }
                    continue;
                }

                pendingRows.Add((
                    new Student
                    {
                        SchoolId = schoolId,
                        LocalStudentNumber = normalizedNis,
                        Nisn = normalizedNisn,
                        FullName = normalizedName,
                        BirthDate = birthDate,
                        IsActive = true
                    },
                    targetClassGroupId,
                    targetStartsOn));
            }

            if (totalDataRows == 0)
            {
                throw new ArgumentException("File Excel tidak berisi baris data siswa.");
            }

            if (errors.Count > 0)
            {
                return new StudentImportResult(false, totalDataRows, 0, 0, activeYear?.Name, errors);
            }

            IDbContextTransaction? transaction = null;
            if (dbContext.Database.IsRelational())
            {
                transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            }

            try
            {
                dbContext.Students.AddRange(pendingRows.Select(x => x.Student));
                await dbContext.SaveChangesAsync(cancellationToken);

                var enrolledCount = 0;
                if (activeYear is not null)
                {
                    foreach (var row in pendingRows.Where(x => x.ClassGroupId is not null))
                    {
                        dbContext.StudentEnrollments.Add(new StudentEnrollment
                        {
                            SchoolId = schoolId,
                            AcademicYearId = activeYear.Id,
                            ClassGroupId = row.ClassGroupId!.Value,
                            StudentId = row.Student.Id,
                            StartsOn = row.StartsOn!.Value,
                            EndsOn = null,
                            Status = EnrollmentStatus.Active
                        });
                        enrolledCount++;
                    }

                    if (enrolledCount > 0)
                    {
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }
                }

                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return new StudentImportResult(true, totalDataRows, pendingRows.Count, enrolledCount, activeYear?.Name, []);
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
    }

    private async Task<Guid> AddInitialEnrollmentAsync(
        Guid schoolId,
        AcademicYear activeYear,
        Guid studentId,
        Guid classGroupId,
        DateOnly startsOn,
        CancellationToken cancellationToken)
    {
        await EnsureClassGroupExistsInYearAsync(schoolId, activeYear.Id, classGroupId, cancellationToken);
        EnsureDateInAcademicYear(startsOn, activeYear, "Tanggal mulai penempatan");

        var existingEnrollments = await dbContext.StudentEnrollments
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId &&
                        x.AcademicYearId == activeYear.Id &&
                        x.StudentId == studentId)
            .ToListAsync(cancellationToken);

        if (existingEnrollments.Any(x => x.Status == EnrollmentStatus.Active))
        {
            throw new InvalidOperationException(
                "Siswa sudah memiliki penempatan rombel aktif pada tahun ajaran ini. Gunakan fitur Pindah Rombel untuk memindahkan siswa.");
        }

        var latestClosedEnd = existingEnrollments
            .Select(x => x.EndsOn ?? x.StartsOn)
            .DefaultIfEmpty()
            .Max();
        if (existingEnrollments.Count > 0 && startsOn <= latestClosedEnd)
        {
            throw new InvalidOperationException(
                $"Tanggal mulai penempatan ({startsOn:dd MMM yyyy}) bentrok dengan riwayat penempatan sebelumnya yang berakhir pada {latestClosedEnd:dd MMM yyyy}.");
        }

        var enrollment = new StudentEnrollment
        {
            SchoolId = schoolId,
            AcademicYearId = activeYear.Id,
            ClassGroupId = classGroupId,
            StudentId = studentId,
            StartsOn = startsOn,
            EndsOn = null,
            Status = EnrollmentStatus.Active
        };
        dbContext.StudentEnrollments.Add(enrollment);
        await dbContext.SaveChangesAsync(cancellationToken);
        return enrollment.Id;
    }

    private async Task EnsureUniqueStudentIdentifiersAsync(
        Guid schoolId,
        Guid? excludingStudentId,
        string nis,
        string? nisn,
        CancellationToken cancellationToken)
    {
        if (await dbContext.Students.AnyAsync(x =>
                x.SchoolId == schoolId &&
                x.Id != excludingStudentId &&
                x.LocalStudentNumber == nis,
            cancellationToken))
        {
            throw new InvalidOperationException($"NIS {nis} sudah digunakan oleh siswa lain di sekolah ini.");
        }

        if (nisn is not null && await dbContext.Students.AnyAsync(x =>
                x.SchoolId == schoolId &&
                x.Id != excludingStudentId &&
                x.Nisn == nisn,
            cancellationToken))
        {
            throw new InvalidOperationException($"NISN {nisn} sudah digunakan oleh siswa lain di sekolah ini.");
        }
    }

    private async Task EnsureClassGroupExistsInYearAsync(
        Guid schoolId,
        Guid academicYearId,
        Guid classGroupId,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.ClassGroups.AnyAsync(x =>
            x.Id == classGroupId &&
            x.SchoolId == schoolId &&
            x.AcademicYearId == academicYearId,
            cancellationToken);
        if (!exists)
        {
            throw new KeyNotFoundException("Rombel tidak ditemukan pada tahun ajaran aktif.");
        }
    }

    private Task<bool> HasAttendanceAsync(Guid enrollmentId, DateOnly date, bool inclusive, CancellationToken cancellationToken) =>
        dbContext.AttendanceRecords
            .Join(dbContext.TeachingSessions,
                record => record.TeachingSessionId,
                session => session.Id,
                (record, session) => new { record.EnrollmentId, session.SessionDate })
            .AnyAsync(x => x.EnrollmentId == enrollmentId &&
                           (inclusive ? x.SessionDate >= date : x.SessionDate > date),
                cancellationToken);

    private async Task<AcademicYear?> TryGetActiveAcademicYearAsync(Guid schoolId, CancellationToken cancellationToken) =>
        await dbContext.AcademicYears
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active, cancellationToken);

    private async Task<AcademicYear> RequireActiveAcademicYearAsync(Guid schoolId, CancellationToken cancellationToken) =>
        await TryGetActiveAcademicYearAsync(schoolId, cancellationToken)
        ?? throw new InvalidOperationException("Aktifkan tahun ajaran terlebih dahulu sebelum menempatkan siswa ke rombel.");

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

    private static (string Nis, string? Nisn, string FullName) ValidateAndNormalizeStudentRequest(
        StudentRequest request,
        DateOnly schoolDate)
    {
        var nis = (request.LocalStudentNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (nis.Length is 0 or > 40)
        {
            throw new ArgumentException("NIS wajib diisi dan maksimal 40 karakter.", nameof(request));
        }

        var rawNisn = request.Nisn?.Trim();
        string? nisn = string.IsNullOrEmpty(rawNisn) ? null : rawNisn;
        if (nisn is not null && !NisnRegex().IsMatch(nisn))
        {
            throw new ArgumentException("NISN harus terdiri dari tepat 10 digit angka.", nameof(request));
        }

        var fullName = (request.FullName ?? string.Empty).Trim();
        if (fullName.Length is 0 or > 200)
        {
            throw new ArgumentException("Nama lengkap siswa wajib diisi dan maksimal 200 karakter.", nameof(request));
        }

        if (request.BirthDate is DateOnly birthDate &&
            (birthDate < new DateOnly(1900, 1, 1) || birthDate > schoolDate))
        {
            throw new ArgumentException("Tanggal lahir siswa tidak valid.", nameof(request));
        }

        return (nis, nisn, fullName);
    }

    private static void EnsureDateInAcademicYear(DateOnly date, AcademicYear academicYear, string label)
    {
        if (date < academicYear.StartsOn || date > academicYear.EndsOn)
        {
            throw new ArgumentException(
                $"{label} harus berada di dalam rentang tahun ajaran aktif {academicYear.Name} ({academicYear.StartsOn:dd MMM yyyy} - {academicYear.EndsOn:dd MMM yyyy}).");
        }
    }

    private static DateOnly ClampToAcademicYear(DateOnly date, AcademicYear academicYear) =>
        date < academicYear.StartsOn
            ? academicYear.StartsOn
            : date > academicYear.EndsOn
                ? academicYear.EndsOn
                : date;

    private static Dictionary<string, int> BuildImportHeaderMap(IXLRow headerRow)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var lastCol = headerRow.LastCellUsed()?.Address.ColumnNumber ?? 0;
        for (var col = 1; col <= lastCol; col++)
        {
            var header = headerRow.Cell(col).GetString().Replace("*", string.Empty).Trim();
            if (!string.IsNullOrEmpty(header) && !map.ContainsKey(header))
            {
                map[header] = col;
            }
        }

        return map;
    }

    private static string ReadCellAsText(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return string.Empty;
        }

        if (cell.DataType == XLDataType.Number)
        {
            var number = cell.GetDouble();
            if (Math.Abs(number % 1) < double.Epsilon)
            {
                return number.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        return cell.GetFormattedString().Trim();
    }

    private static bool TryReadCellAsDate(IXLCell cell, out DateOnly date)
    {
        date = default;
        if (cell.IsEmpty())
        {
            return false;
        }

        if (cell.DataType == XLDataType.DateTime)
        {
            date = DateOnly.FromDateTime(cell.GetDateTime());
            return true;
        }

        if (cell.DataType == XLDataType.Number)
        {
            try
            {
                date = DateOnly.FromDateTime(DateTime.FromOADate(cell.GetDouble()));
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        var text = cell.GetFormattedString().Trim();
        string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy/MM/dd"];
        return DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }
}
