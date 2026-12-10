using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Onboarding;

public interface IAcademicYearService
{
    Task<IReadOnlyList<AcademicYearViewModel>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Guid> CreateAsync(AcademicYearRequest request, CancellationToken cancellationToken = default);
    Task ActivateAsync(Guid academicYearId, CancellationToken cancellationToken = default);
    Task CloseAsync(Guid academicYearId, CancellationToken cancellationToken = default);
}

public sealed partial class AcademicYearService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl) : IAcademicYearService
{
    private const int MinAcademicYear = 2000;
    private const int MaxAcademicYear = 2100;
    private const int MinDurationDays = 300;
    private const int MaxDurationDays = 380;

    [GeneratedRegex(@"^(\d{4})/(\d{4})$", RegexOptions.CultureInvariant)]
    private static partial Regex AcademicYearNameRegex();

    public async Task<IReadOnlyList<AcademicYearViewModel>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        return await dbContext.AcademicYears
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId)
            .OrderByDescending(x => x.StartsOn)
            .Select(x => new AcademicYearViewModel(x.Id, x.Name, x.StartsOn, x.EndsOn, x.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<Guid> CreateAsync(AcademicYearRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.year.manage", cancellationToken);

        var (name, startYear) = ValidateCreateRequestRules(request);
        var existingYears = await dbContext.AcademicYears
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId)
            .ToListAsync(cancellationToken);

        if (existingYears.Any(x => x.Name == name))
        {
            throw new InvalidOperationException($"Tahun ajaran {name} sudah terdaftar.");
        }

        var overlapping = existingYears
            .FirstOrDefault(x => request.StartsOn <= x.EndsOn && request.EndsOn >= x.StartsOn);
        if (overlapping is not null)
        {
            throw new InvalidOperationException(
                $"Rentang tanggal bertabrakan dengan tahun ajaran {overlapping.Name} ({overlapping.StartsOn:dd MMM yyyy} - {overlapping.EndsOn:dd MMM yyyy}).");
        }

        foreach (var existing in existingYears)
        {
            if (!TryParseAcademicYearStartYear(existing.Name, out var existingStartYear))
            {
                continue;
            }

            if (startYear > existingStartYear && request.StartsOn <= existing.EndsOn)
            {
                throw new InvalidOperationException(
                    $"Tahun ajaran {name} harus dimulai setelah tahun ajaran {existing.Name} selesai ({existing.EndsOn:dd MMM yyyy}).");
            }

            if (startYear < existingStartYear && request.EndsOn >= existing.StartsOn)
            {
                throw new InvalidOperationException(
                    $"Tahun ajaran {name} harus selesai sebelum tahun ajaran {existing.Name} dimulai ({existing.StartsOn:dd MMM yyyy}).");
            }
        }

        var academicYear = new AcademicYear
        {
            SchoolId = schoolId,
            Name = name,
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn,
            Status = AcademicYearStatus.Draft
        };
        dbContext.AcademicYears.Add(academicYear);
        await dbContext.SaveChangesAsync(cancellationToken);
        return academicYear.Id;
    }

    public async Task ActivateAsync(Guid academicYearId, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.year.manage", cancellationToken);

        IDbContextTransaction? transaction = null;
        if (dbContext.Database.IsRelational())
        {
            transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var selected = await dbContext.AcademicYears
                .SingleOrDefaultAsync(x => x.Id == academicYearId && x.SchoolId == schoolId, cancellationToken)
                ?? throw new KeyNotFoundException("Academic year was not found in the active school.");
            if (selected.Status == AcademicYearStatus.Closed)
            {
                throw new InvalidOperationException("A closed academic year cannot be activated.");
            }

            var activeYears = await dbContext.AcademicYears
                .Where(x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active && x.Id != academicYearId)
                .ToListAsync(cancellationToken);
            foreach (var activeYear in activeYears)
            {
                activeYear.Status = AcademicYearStatus.Closed;
            }

            selected.Status = AcademicYearStatus.Active;
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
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

    public async Task CloseAsync(Guid academicYearId, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.year.manage", cancellationToken);

        var academicYear = await dbContext.AcademicYears
            .SingleOrDefaultAsync(x => x.Id == academicYearId && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Academic year was not found in the active school.");
        academicYear.Status = AcademicYearStatus.Closed;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static (string Name, int StartYear) ValidateCreateRequestRules(AcademicYearRequest request)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (!TryParseAcademicYearStartYear(name, out var startYear))
        {
            throw new ArgumentException(
                "Nama tahun ajaran wajib berformat YYYY/YYYY yang berurutan (contoh: 2026/2027).",
                nameof(request));
        }

        var endYear = startYear + 1;
        if (request.StartsOn >= request.EndsOn)
        {
            throw new ArgumentException("Tanggal mulai harus lebih awal daripada tanggal selesai.", nameof(request));
        }
        if (request.StartsOn.Year != startYear || request.EndsOn.Year != endYear)
        {
            throw new ArgumentException(
                $"Tanggal mulai harus pada tahun {startYear} dan tanggal selesai pada tahun {endYear} sesuai periode {name}.",
                nameof(request));
        }
        if (request.StartsOn.Month is < 6 or > 8)
        {
            throw new ArgumentException(
                "Sesuai kalender pendidikan di Indonesia, tahun ajaran harus dimulai antara bulan Juni hingga Agustus.",
                nameof(request));
        }
        if (request.EndsOn.Month is < 5 or > 7)
        {
            throw new ArgumentException(
                "Sesuai kalender pendidikan di Indonesia, tahun ajaran harus berakhir antara bulan Mei hingga Juli tahun berikutnya.",
                nameof(request));
        }

        var durationDays = request.EndsOn.DayNumber - request.StartsOn.DayNumber + 1;
        if (durationDays is < MinDurationDays or > MaxDurationDays)
        {
            throw new ArgumentException(
                $"Durasi tahun ajaran harus antara {MinDurationDays} hingga {MaxDurationDays} hari.",
                nameof(request));
        }

        return (name, startYear);
    }

    private static bool TryParseAcademicYearStartYear(string name, out int startYear)
    {
        startYear = 0;
        var match = AcademicYearNameRegex().Match(name);
        if (!match.Success ||
            !int.TryParse(match.Groups[1].Value, out var parsedStart) ||
            !int.TryParse(match.Groups[2].Value, out var parsedEnd))
        {
            return false;
        }

        if (parsedStart is < MinAcademicYear or > MaxAcademicYear || parsedEnd != parsedStart + 1)
        {
            return false;
        }

        startYear = parsedStart;
        return true;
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
