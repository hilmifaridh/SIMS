using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Attendance;

public sealed record AttendanceInput(Guid EnrollmentId, AttendanceStatus Status, string? Note = null);

public interface IAttendanceService
{
    Task RecordAsync(
        Guid teachingSessionId,
        IReadOnlyCollection<AttendanceInput> attendance,
        CancellationToken cancellationToken = default);
}

public sealed class AttendanceService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl) : IAttendanceService
{
    public async Task RecordAsync(
        Guid teachingSessionId,
        IReadOnlyCollection<AttendanceInput> attendance,
        CancellationToken cancellationToken = default)
    {
        if (attendance.Count == 0)
        {
            throw new ArgumentException("At least one student attendance status is required.", nameof(attendance));
        }

        if (attendance.Select(x => x.EnrollmentId).Distinct().Count() != attendance.Count)
        {
            throw new ArgumentException("An enrollment can appear only once per session.", nameof(attendance));
        }

        if (attendance.Any(x => !Enum.IsDefined(x.Status) || x.Note?.Length > 500))
        {
            throw new ArgumentException("Attendance status or note is invalid.", nameof(attendance));
        }

        if (requestContext.SchoolId is not Guid schoolId || requestContext.MembershipId is not Guid actorId)
        {
            throw new UnauthorizedAccessException("An active school membership is required.");
        }

        var session = await dbContext.TeachingSessions
            .SingleOrDefaultAsync(x => x.Id == teachingSessionId, cancellationToken)
            ?? throw new KeyNotFoundException("Teaching session was not found in the active school.");

        if (session.Status == TeachingSessionStatus.Cancelled)
        {
            throw new InvalidOperationException("Attendance cannot be recorded for a cancelled session.");
        }

        var yearIsOpen = await dbContext.AcademicYears.AnyAsync(x =>
            x.Id == session.AcademicYearId &&
            x.Status == AcademicYearStatus.Active &&
            x.StartsOn <= session.SessionDate &&
            session.SessionDate <= x.EndsOn,
            cancellationToken);
        if (!yearIsOpen)
        {
            throw new InvalidOperationException("Attendance can only be recorded in an active academic year.");
        }

        /*var allowed = await accessControl.IsAllowedAsync(
            "jurnal.presensi.create",
            new AccessTarget(
                AcademicYearId: session.AcademicYearId,
                ClassGroupId: session.ClassGroupId,
                TeachingAssignmentId: session.TeachingAssignmentId),
            cancellationToken);
        if (!allowed)
        {
            throw new UnauthorizedAccessException("The active role is not assigned to this teaching session.");
        }

        var enrollmentIds = attendance.Select(x => x.EnrollmentId).ToArray();
        var enrollments = await dbContext.StudentEnrollments
            .Where(x => enrollmentIds.Contains(x.Id) &&
                        x.AcademicYearId == session.AcademicYearId &&
                        x.ClassGroupId == session.ClassGroupId &&
                        x.StartsOn <= session.SessionDate &&
                        (x.EndsOn == null || x.EndsOn >= session.SessionDate))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (enrollments.Count != attendance.Count)
        {
            throw new InvalidOperationException("Every student must have an enrollment valid for this class and session date.");
        }

        var records = attendance.Select(input => new AttendanceRecord
        {
            SchoolId = schoolId,
            AcademicYearId = session.AcademicYearId,
            ClassGroupId = session.ClassGroupId,
            TeachingSessionId = session.Id,
            EnrollmentId = input.EnrollmentId,
            StudentId = enrollments[input.EnrollmentId].StudentId,
            Status = input.Status,
            Note = input.Note,
            RecordedByMembershipId = actorId
        });

        dbContext.AttendanceRecords.AddRange(records);
        await dbContext.SaveChangesAsync(cancellationToken);*/
        var enrollmentIds = attendance.Select(x => x.EnrollmentId).ToArray();
        var enrollments = await dbContext.StudentEnrollments
            .Where(x => enrollmentIds.Contains(x.Id) &&
                        x.AcademicYearId == session.AcademicYearId &&
                        x.ClassGroupId == session.ClassGroupId &&
                        x.StartsOn <= session.SessionDate &&
                        (x.EndsOn == null || x.EndsOn >= session.SessionDate))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (enrollments.Count != attendance.Count)
        {
            throw new InvalidOperationException("Every student must have an enrollment valid for this class and session date.");
        }

        var existing = await dbContext.AttendanceRecords
            .Where(x => x.TeachingSessionId == session.Id)
            .ToDictionaryAsync(x => x.EnrollmentId, cancellationToken);

        var newInputs = attendance.Where(x => !existing.ContainsKey(x.EnrollmentId)).ToArray();
        var corrections = attendance
            .Where(x => existing.TryGetValue(x.EnrollmentId, out var record) &&
                        (record.Status != x.Status || record.Note != x.Note))
            .ToArray();

        var target = new AccessTarget(
            AcademicYearId: session.AcademicYearId,
            ClassGroupId: session.ClassGroupId,
            TeachingAssignmentId: session.TeachingAssignmentId);

        if (newInputs.Length > 0 &&
            !await accessControl.IsAllowedAsync("jurnal.presensi.create", target, cancellationToken))
        {
            throw new UnauthorizedAccessException("The active role is not assigned to this teaching session.");
        }

        if (corrections.Length > 0 &&
            !await accessControl.IsAllowedAsync("jurnal.presensi.update", target, cancellationToken))
        {
            throw new UnauthorizedAccessException("The active role cannot correct attendance for this session.");
        }

        foreach (var input in corrections)
        {
            var record = existing[input.EnrollmentId];
            record.Status = input.Status;
            record.Note = input.Note;
        }

        dbContext.AttendanceRecords.AddRange(newInputs.Select(input => new AttendanceRecord
        {
            SchoolId = schoolId,
            AcademicYearId = session.AcademicYearId,
            ClassGroupId = session.ClassGroupId,
            TeachingSessionId = session.Id,
            EnrollmentId = input.EnrollmentId,
            StudentId = enrollments[input.EnrollmentId].StudentId,
            Status = input.Status,
            Note = input.Note,
            RecordedByMembershipId = actorId
        }));

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}