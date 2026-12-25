using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Modules.Academics;

public interface ITeachingAssignmentService
{
    Task<IReadOnlyList<TeachingAssignmentViewModel>> GetAssignmentsAsync(
        Guid? classGroupId = null,
        Guid? teacherMembershipId = null,
        CancellationToken cancellationToken = default);
    Task<TeachingAssignmentPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default);
    Task<Guid> CreateAsync(CreateTeachingAssignmentRequest request, CancellationToken cancellationToken = default);
    Task UpdateAsync(Guid id, CreateTeachingAssignmentRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public sealed class TeachingAssignmentService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl,
    TimeProvider timeProvider) : ITeachingAssignmentService
{
    public async Task<IReadOnlyList<TeachingAssignmentViewModel>> GetAssignmentsAsync(
        Guid? classGroupId = null,
        Guid? teacherMembershipId = null,
        CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.read", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        if (activeYear is null)
        {
            return [];
        }

        var query = dbContext.TeachingAssignments
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id);

        if (classGroupId is Guid filterClassId)
        {
            query = query.Where(x => x.ClassGroupId == filterClassId);
        }

        if (teacherMembershipId is Guid filterTeacherId)
        {
            query = query.Where(x => x.TeacherMembershipId == filterTeacherId);
        }

        var assignments = await query.ToListAsync(cancellationToken);
        if (assignments.Count == 0)
        {
            return [];
        }

        var classIds = assignments.Select(x => x.ClassGroupId).ToHashSet();
        var subjectIds = assignments.Select(x => x.SubjectId).ToHashSet();
        var membershipIds = assignments.Select(x => x.TeacherMembershipId).ToHashSet();
        var assignmentIds = assignments.Select(x => x.Id).ToHashSet();

        var classes = await dbContext.ClassGroups
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id && classIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var subjects = await dbContext.Subjects
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id && subjectIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var teachers = await dbContext.SchoolMemberships
            .AsNoTracking()
            .Include(x => x.User)
            .Where(x => x.SchoolId == schoolId && membershipIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var usedAssignmentIds = await dbContext.TeachingSessions
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id && assignmentIds.Contains(x.TeachingAssignmentId))
            .Select(x => x.TeachingAssignmentId)
            .ToHashSetAsync(cancellationToken);

        return assignments
            .Where(x => classes.ContainsKey(x.ClassGroupId) && subjects.ContainsKey(x.SubjectId) && teachers.ContainsKey(x.TeacherMembershipId))
            .Select(x =>
            {
                var c = classes[x.ClassGroupId];
                var s = subjects[x.SubjectId];
                var t = teachers[x.TeacherMembershipId];
                return new TeachingAssignmentViewModel(
                    x.Id,
                    c.Id,
                    c.Code,
                    c.Name,
                    s.Id,
                    s.Code,
                    s.Name,
                    t.Id,
                    t.User.DisplayName,
                    t.User.Email ?? string.Empty,
                    x.StartsOn,
                    x.EndsOn,
                    usedAssignmentIds.Contains(x.Id));
            })
            .OrderBy(x => x.ClassGroupCode)
            .ThenBy(x => x.SubjectCode)
            .ThenBy(x => x.TeacherName)
            .ToArray();
    }

    public async Task<TeachingAssignmentPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.read", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        if (activeYear is null)
        {
            return new TeachingAssignmentPageOptions(null, null, null, null, null, [], [], []);
        }

        var classGroups = await dbContext.ClassGroups
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
            .OrderBy(x => x.GradeLevel)
            .ThenBy(x => x.Code)
            .Select(x => new ClassGroupViewModel(x.Id, x.Code, x.Name, x.GradeLevel))
            .ToListAsync(cancellationToken);

        var subjects = await dbContext.Subjects
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
            .OrderBy(x => x.Code)
            .Select(x => new SubjectViewModel(x.Id, x.Code, x.Name))
            .ToListAsync(cancellationToken);

        var teachers = await dbContext.SchoolMemberships
            .AsNoTracking()
            .Include(x => x.User)
            .Where(x => x.SchoolId == schoolId && x.IsActive)
            .OrderBy(x => x.User.DisplayName)
            .Select(x => new TeacherOptionViewModel(x.Id, x.User.DisplayName, x.User.Email ?? string.Empty, x.EmployeeNumber))
            .ToListAsync(cancellationToken);

        var currentDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var defaultStartsOn = currentDate < activeYear.StartsOn
            ? activeYear.StartsOn
            : currentDate > activeYear.EndsOn
                ? activeYear.EndsOn
                : currentDate;

        return new TeachingAssignmentPageOptions(
            activeYear.Id,
            activeYear.Name,
            activeYear.StartsOn,
            activeYear.EndsOn,
            defaultStartsOn,
            classGroups,
            subjects,
            teachers);
    }

    public async Task<Guid> CreateAsync(CreateTeachingAssignmentRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.manage", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken)
            ?? throw new InvalidOperationException("Aktifkan tahun ajaran terlebih dahulu sebelum membuat penugasan mengajar.");

        if (!await dbContext.ClassGroups.AnyAsync(
                x => x.Id == request.ClassGroupId && x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id,
                cancellationToken))
        {
            throw new KeyNotFoundException("Rombel tidak ditemukan pada tahun ajaran aktif.");
        }

        if (!await dbContext.Subjects.AnyAsync(
                x => x.Id == request.SubjectId && x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id,
                cancellationToken))
        {
            throw new KeyNotFoundException("Mata pelajaran tidak ditemukan pada tahun ajaran aktif.");
        }

        var teacherExists = await dbContext.SchoolMemberships.AnyAsync(
            x => x.Id == request.TeacherMembershipId && x.SchoolId == schoolId && x.IsActive,
            cancellationToken);
        if (!teacherExists)
        {
            throw new KeyNotFoundException("Akun guru yang dipilih tidak ditemukan atau berstatus nonaktif.");
        }

        if (request.StartsOn < activeYear.StartsOn || request.StartsOn > activeYear.EndsOn)
        {
            throw new ArgumentException(
                $"Tanggal mulai penugasan harus berada di dalam rentang tahun ajaran aktif {activeYear.Name}.",
                nameof(request));
        }

        if (request.EndsOn is DateOnly endsOn)
        {
            if (endsOn < request.StartsOn)
            {
                throw new ArgumentException("Tanggal selesai tidak boleh lebih awal dari tanggal mulai.", nameof(request));
            }
            if (endsOn > activeYear.EndsOn)
            {
                throw new ArgumentException(
                    $"Tanggal selesai tidak boleh melewati akhir tahun ajaran aktif {activeYear.Name}.",
                    nameof(request));
            }
        }

        var duplicate = await dbContext.TeachingAssignments.AnyAsync(x =>
            x.SchoolId == schoolId &&
            x.AcademicYearId == activeYear.Id &&
            x.ClassGroupId == request.ClassGroupId &&
            x.SubjectId == request.SubjectId &&
            x.TeacherMembershipId == request.TeacherMembershipId,
            cancellationToken);
        if (duplicate)
        {
            throw new InvalidOperationException("Penugasan mengajar untuk kombinasi rombel, mata pelajaran, dan guru tersebut sudah ada.");
        }

        var assignment = new TeachingAssignment
        {
            SchoolId = schoolId,
            AcademicYearId = activeYear.Id,
            ClassGroupId = request.ClassGroupId,
            SubjectId = request.SubjectId,
            TeacherMembershipId = request.TeacherMembershipId,
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn
        };
        dbContext.TeachingAssignments.Add(assignment);
        await dbContext.SaveChangesAsync(cancellationToken);
        return assignment.Id;
    }

    public async Task UpdateAsync(Guid id, CreateTeachingAssignmentRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.manage", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken)
            ?? throw new InvalidOperationException("Aktifkan tahun ajaran terlebih dahulu.");

        var assignment = await dbContext.TeachingAssignments
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Penugasan mengajar tidak ditemukan pada tahun ajaran aktif.");

        if (!await dbContext.ClassGroups.AnyAsync(
                x => x.Id == request.ClassGroupId && x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id,
                cancellationToken))
        {
            throw new KeyNotFoundException("Rombel tidak ditemukan pada tahun ajaran aktif.");
        }

        if (!await dbContext.Subjects.AnyAsync(
                x => x.Id == request.SubjectId && x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id,
                cancellationToken))
        {
            throw new KeyNotFoundException("Mata pelajaran tidak ditemukan pada tahun ajaran aktif.");
        }

        var teacherExists = await dbContext.SchoolMemberships.AnyAsync(
            x => x.Id == request.TeacherMembershipId && x.SchoolId == schoolId && x.IsActive,
            cancellationToken);
        if (!teacherExists)
        {
            throw new KeyNotFoundException("Akun guru yang dipilih tidak ditemukan atau berstatus nonaktif.");
        }

        if (request.StartsOn < activeYear.StartsOn || request.StartsOn > activeYear.EndsOn)
        {
            throw new ArgumentException(
                $"Tanggal mulai penugasan harus berada di dalam rentang tahun ajaran aktif {activeYear.Name}.",
                nameof(request));
        }

        if (request.EndsOn is DateOnly endsOn)
        {
            if (endsOn < request.StartsOn)
            {
                throw new ArgumentException("Tanggal selesai tidak boleh lebih awal dari tanggal mulai.", nameof(request));
            }
            if (endsOn > activeYear.EndsOn)
            {
                throw new ArgumentException(
                    $"Tanggal selesai tidak boleh melewati akhir tahun ajaran aktif {activeYear.Name}.",
                    nameof(request));
            }
        }

        var duplicate = await dbContext.TeachingAssignments.AnyAsync(x =>
            x.Id != id &&
            x.SchoolId == schoolId &&
            x.AcademicYearId == activeYear.Id &&
            x.ClassGroupId == request.ClassGroupId &&
            x.SubjectId == request.SubjectId &&
            x.TeacherMembershipId == request.TeacherMembershipId,
            cancellationToken);
        if (duplicate)
        {
            throw new InvalidOperationException("Penugasan mengajar untuk kombinasi rombel, mata pelajaran, dan guru tersebut sudah ada.");
        }

        assignment.ClassGroupId = request.ClassGroupId;
        assignment.SubjectId = request.SubjectId;
        assignment.TeacherMembershipId = request.TeacherMembershipId;
        assignment.StartsOn = request.StartsOn;
        assignment.EndsOn = request.EndsOn;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.manage", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken)
            ?? throw new InvalidOperationException("Aktifkan tahun ajaran terlebih dahulu.");

        var assignment = await dbContext.TeachingAssignments
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Penugasan mengajar tidak ditemukan pada tahun ajaran aktif.");

        var hasSessions = await dbContext.TeachingSessions.AnyAsync(
            x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id && x.TeachingAssignmentId == id,
            cancellationToken);
        if (hasSessions)
        {
            throw new InvalidOperationException("Penugasan mengajar tidak dapat dihapus karena sudah memiliki jadwal/sesi mengajar.");
        }

        dbContext.TeachingAssignments.Remove(assignment);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<AcademicYear?> TryGetActiveAcademicYearAsync(Guid schoolId, CancellationToken cancellationToken) =>
        await dbContext.AcademicYears
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active, cancellationToken);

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
