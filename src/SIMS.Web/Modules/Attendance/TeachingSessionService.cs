using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Attendance;

public interface ITeachingSessionService
{
    Task<IReadOnlyList<TeachingSessionViewModel>> GetSessionsAsync(
        DateOnly? date = null,
        Guid? classGroupId = null,
        CancellationToken cancellationToken = default);
    Task<TeachingSessionPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default);
    Task<Guid> CreateAsync(CreateTeachingSessionRequest request, CancellationToken cancellationToken = default);
    Task CancelAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<AttendanceSheetViewModel> GetAttendanceSheetAsync(Guid teachingSessionId, CancellationToken cancellationToken = default);
}

public sealed class TeachingSessionService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl,
    TimeProvider timeProvider) : ITeachingSessionService
{
    public async Task<IReadOnlyList<TeachingSessionViewModel>> GetSessionsAsync(
        DateOnly? date = null,
        Guid? classGroupId = null,
        CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        /*var canRead = await accessControl.IsAllowedAsync("jurnal.presensi.read", new AccessTarget(), cancellationToken)
            || await accessControl.IsAllowedAsync("academic.assignment.read", new AccessTarget(), cancellationToken);
        if (!canRead)
        {*/
        var canReadAll = await accessControl.IsAllowedAsync("jurnal.presensi.read", new AccessTarget(), cancellationToken)
            || await accessControl.IsAllowedAsync("academic.assignment.manage", new AccessTarget(), cancellationToken);
        if (!canReadAll &&
            !await accessControl.IsAllowedAsync("academic.assignment.read", new AccessTarget(), cancellationToken))
        {
            throw new UnauthorizedAccessException("The active role cannot read teaching sessions.");
        }

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        if (activeYear is null)
        {
            return [];
        }

        var query = dbContext.TeachingSessions
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id);
        
        if (!canReadAll)
        {
            var membershipId = requestContext.MembershipId;
            query = query.Where(x => dbContext.TeachingAssignments.Any(t =>
                t.Id == x.TeachingAssignmentId && t.TeacherMembershipId == membershipId));
        }

        if (date is DateOnly filterDate)
        {
            query = query.Where(x => x.SessionDate == filterDate);
        }

        if (classGroupId is Guid filterClassId)
        {
            query = query.Where(x => x.ClassGroupId == filterClassId);
        }

        var sessions = await query
            .OrderByDescending(x => x.SessionDate)
            .ThenBy(x => x.SessionNumber)
            .ThenBy(x => x.StartsAt)
            .ToListAsync(cancellationToken);

        if (sessions.Count == 0)
        {
            return [];
        }

        var assignmentIds = sessions.Select(x => x.TeachingAssignmentId).ToHashSet();
        var sessionIds = sessions.Select(x => x.Id).ToHashSet();

        var assignments = await dbContext.TeachingAssignments
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id && assignmentIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var classIds = assignments.Values.Select(x => x.ClassGroupId).ToHashSet();
        var subjectIds = assignments.Values.Select(x => x.SubjectId).ToHashSet();
        var membershipIds = assignments.Values.Select(x => x.TeacherMembershipId).ToHashSet();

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

        var attendanceCounts = await dbContext.AttendanceRecords
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && sessionIds.Contains(x.TeachingSessionId))
            .GroupBy(x => x.TeachingSessionId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return sessions
            .Where(s => assignments.ContainsKey(s.TeachingAssignmentId))
            .Select(s =>
            {
                var a = assignments[s.TeachingAssignmentId];
                var c = classes[a.ClassGroupId];
                var sub = subjects[a.SubjectId];
                var t = teachers[a.TeacherMembershipId];
                return new TeachingSessionViewModel(
                    s.Id,
                    a.Id,
                    c.Id,
                    c.Code,
                    c.Name,
                    sub.Id,
                    sub.Code,
                    sub.Name,
                    t.Id,
                    t.User.DisplayName,
                    s.SessionDate,
                    s.SessionNumber,
                    s.StartsAt,
                    s.EndsAt,
                    s.Status,
                    attendanceCounts.GetValueOrDefault(s.Id));
            })
            .ToArray();
    }

    public async Task<TeachingSessionPageOptions> GetPageOptionsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken);
        if (activeYear is null)
        {
            return new TeachingSessionPageOptions(null, null, null, null, null, [], []);
        }

        var classGroups = await dbContext.ClassGroups
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
            .OrderBy(x => x.GradeLevel)
            .ThenBy(x => x.Code)
            .Select(x => new ClassGroupViewModel(x.Id, x.Code, x.Name, x.GradeLevel))
            .ToListAsync(cancellationToken);

        var rawAssignments = await dbContext.TeachingAssignments
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
            .ToListAsync(cancellationToken);

        var classes = classGroups.ToDictionary(x => x.Id);
        var subjects = await dbContext.Subjects
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == activeYear.Id)
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var teacherIds = rawAssignments.Select(x => x.TeacherMembershipId).ToHashSet();
        var teachers = await dbContext.SchoolMemberships
            .AsNoTracking()
            .Include(x => x.User)
            .Where(x => x.SchoolId == schoolId && teacherIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var assignments = rawAssignments
            .Where(a => classes.ContainsKey(a.ClassGroupId) && subjects.ContainsKey(a.SubjectId) && teachers.ContainsKey(a.TeacherMembershipId))
            .Select(a =>
            {
                var c = classes[a.ClassGroupId];
                var s = subjects[a.SubjectId];
                var t = teachers[a.TeacherMembershipId];
                return new TeachingAssignmentViewModel(
                    a.Id, c.Id, c.Code, c.Name,
                    s.Id, s.Code, s.Name,
                    t.Id, t.User.DisplayName, t.User.Email ?? string.Empty,
                    a.StartsOn, a.EndsOn, false);
            })
            .OrderBy(x => x.ClassGroupCode)
            .ThenBy(x => x.SubjectCode)
            .ToArray();

        var schoolDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        var defaultDate = schoolDate < activeYear.StartsOn
            ? activeYear.StartsOn
            : schoolDate > activeYear.EndsOn
                ? activeYear.EndsOn
                : schoolDate;

        return new TeachingSessionPageOptions(
            activeYear.Id,
            activeYear.Name,
            activeYear.StartsOn,
            activeYear.EndsOn,
            defaultDate,
            classGroups,
            assignments);
    }

    public async Task<Guid> CreateAsync(CreateTeachingSessionRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.manage", cancellationToken);

        var activeYear = await TryGetActiveAcademicYearAsync(schoolId, cancellationToken)
            ?? throw new InvalidOperationException("Aktifkan tahun ajaran terlebih dahulu.");

        var assignment = await dbContext.TeachingAssignments
            .AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.Id == request.TeachingAssignmentId &&
                x.SchoolId == schoolId &&
                x.AcademicYearId == activeYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Penugasan mengajar tidak ditemukan pada tahun ajaran aktif.");

        var maxDate = assignment.EndsOn ?? activeYear.EndsOn;
        if (request.SessionDate < assignment.StartsOn || request.SessionDate > maxDate)
        {
            throw new ArgumentException(
                $"Tanggal sesi harus berada dalam rentang penugasan ({assignment.StartsOn:dd MMM yyyy} - {maxDate:dd MMM yyyy}).",
                nameof(request));
        }

        if (request.SessionNumber < 1 || request.SessionNumber > 20)
        {
            throw new ArgumentException("Nomor sesi / jam pelajaran harus antara 1 sampai 20.", nameof(request));
        }

        if (request.StartsAt >= request.EndsAt)
        {
            throw new ArgumentException("Jam mulai harus lebih awal dari jam selesai.", nameof(request));
        }

        var duplicateNumber = await dbContext.TeachingSessions.AnyAsync(x =>
            x.SchoolId == schoolId &&
            x.ClassGroupId == assignment.ClassGroupId &&
            x.SessionDate == request.SessionDate &&
            x.SessionNumber == request.SessionNumber &&
            x.Status != TeachingSessionStatus.Cancelled,
            cancellationToken);
        if (duplicateNumber)
        {
            throw new InvalidOperationException($"Sesi ke-{request.SessionNumber} pada tanggal {request.SessionDate:dd MMM yyyy} untuk rombel tersebut sudah ada.");
        }

        var overlap = await dbContext.TeachingSessions.AnyAsync(x =>
            x.SchoolId == schoolId &&
            x.ClassGroupId == assignment.ClassGroupId &&
            x.SessionDate == request.SessionDate &&
            x.Status != TeachingSessionStatus.Cancelled &&
            x.StartsAt < request.EndsAt &&
            x.EndsAt > request.StartsAt,
            cancellationToken);
        if (overlap)
        {
            throw new InvalidOperationException("Jam sesi bertabrakan dengan sesi mengajar lain pada rombel dan tanggal yang sama.");
        }

        var session = new TeachingSession
        {
            SchoolId = schoolId,
            AcademicYearId = activeYear.Id,
            ClassGroupId = assignment.ClassGroupId,
            TeachingAssignmentId = assignment.Id,
            SessionDate = request.SessionDate,
            SessionNumber = request.SessionNumber,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Status = TeachingSessionStatus.Scheduled
        };
        dbContext.TeachingSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        return session.Id;
    }

    public async Task CancelAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.manage", cancellationToken);

        var session = await dbContext.TeachingSessions
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Sesi mengajar tidak ditemukan.");

        if (await dbContext.AttendanceRecords.AnyAsync(x => x.SchoolId == schoolId && x.TeachingSessionId == id, cancellationToken))
        {
            throw new InvalidOperationException("Sesi tidak dapat dibatalkan karena sudah memiliki data presensi.");
        }

        session.Status = TeachingSessionStatus.Cancelled;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.assignment.manage", cancellationToken);

        var session = await dbContext.TeachingSessions
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Sesi mengajar tidak ditemukan.");

        if (await dbContext.AttendanceRecords.AnyAsync(x => x.SchoolId == schoolId && x.TeachingSessionId == id, cancellationToken))
        {
            throw new InvalidOperationException("Sesi tidak dapat dihapus karena sudah memiliki data presensi.");
        }

        dbContext.TeachingSessions.Remove(session);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<AttendanceSheetViewModel> GetAttendanceSheetAsync(Guid teachingSessionId, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        /*var canRead = await accessControl.IsAllowedAsync("jurnal.presensi.read", new AccessTarget(), cancellationToken);
        if (!canRead)
        {
            throw new UnauthorizedAccessException("The active role cannot read attendance.");
        }*/

        var session = await dbContext.TeachingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == teachingSessionId && x.SchoolId == schoolId, cancellationToken)
            ?? throw new KeyNotFoundException("Sesi mengajar tidak ditemukan.");
        var canRead = await accessControl.IsAllowedAsync(
            "jurnal.presensi.read",
            new AccessTarget(
                AcademicYearId: session.AcademicYearId,
                ClassGroupId: session.ClassGroupId,
                TeachingAssignmentId: session.TeachingAssignmentId),
            cancellationToken);
        if (!canRead)
        {
            throw new UnauthorizedAccessException("The active role cannot read attendance.");
        }
        
        var assignment = await dbContext.TeachingAssignments
            .AsNoTracking()
            .SingleAsync(x => x.Id == session.TeachingAssignmentId && x.SchoolId == schoolId, cancellationToken);
        var classGroup = await dbContext.ClassGroups
            .AsNoTracking()
            .SingleAsync(x => x.Id == assignment.ClassGroupId && x.SchoolId == schoolId, cancellationToken);
        var subject = await dbContext.Subjects
            .AsNoTracking()
            .SingleAsync(x => x.Id == assignment.SubjectId && x.SchoolId == schoolId, cancellationToken);
        var teacher = await dbContext.SchoolMemberships
            .AsNoTracking()
            .Include(x => x.User)
            .SingleAsync(x => x.Id == assignment.TeacherMembershipId && x.SchoolId == schoolId, cancellationToken);

        var existingRecords = await dbContext.AttendanceRecords
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.TeachingSessionId == session.Id)
            .ToDictionaryAsync(x => x.EnrollmentId, cancellationToken);

        var enrollments = await dbContext.StudentEnrollments
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId &&
                        x.AcademicYearId == session.AcademicYearId &&
                        x.ClassGroupId == session.ClassGroupId &&
                        x.StartsOn <= session.SessionDate &&
                        (x.EndsOn == null || x.EndsOn >= session.SessionDate))
            .Join(
                dbContext.Students.AsNoTracking().Where(s => s.SchoolId == schoolId),
                enrollment => enrollment.StudentId,
                student => student.Id,
                (enrollment, student) => new { enrollment.Id, StudentId = student.Id, student.LocalStudentNumber, student.FullName })
            .OrderBy(x => x.FullName)
            .ToListAsync(cancellationToken);

        var rows = enrollments.Select(e =>
        {
            existingRecords.TryGetValue(e.Id, out var rec);
            return new SessionStudentAttendanceRow(
                e.Id,
                e.StudentId,
                e.LocalStudentNumber,
                e.FullName,
                rec?.Status,
                rec?.Note);
        }).ToArray();

        var canRecord = session.Status != TeachingSessionStatus.Cancelled &&
            await accessControl.IsAllowedAsync(
                "jurnal.presensi.create",
                new AccessTarget(
                    AcademicYearId: session.AcademicYearId,
                    ClassGroupId: session.ClassGroupId,
                    TeachingAssignmentId: session.TeachingAssignmentId),
                cancellationToken);

        var vm = new TeachingSessionViewModel(
            session.Id,
            assignment.Id,
            classGroup.Id,
            classGroup.Code,
            classGroup.Name,
            subject.Id,
            subject.Code,
            subject.Name,
            teacher.Id,
            teacher.User.DisplayName,
            session.SessionDate,
            session.SessionNumber,
            session.StartsAt,
            session.EndsAt,
            session.Status,
            existingRecords.Count);

        return new AttendanceSheetViewModel(vm, rows, canRecord);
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
