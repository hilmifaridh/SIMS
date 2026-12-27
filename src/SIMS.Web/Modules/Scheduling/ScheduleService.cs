using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Attendance;

namespace SIMS.Web.Modules.Scheduling;

public interface IScheduleService
{
    Task<SchedulePage> GetPageAsync(CancellationToken cancellationToken = default);
    Task<int> AddEventAsync(CreateCalendarEventRequest request, CancellationToken cancellationToken = default);
    Task DeleteEventAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddScheduleAsync(CreateWeeklyScheduleRequest request, CancellationToken cancellationToken = default);
    Task<int> DeleteScheduleAsync(Guid id, CancellationToken cancellationToken = default);
    Task<GenerateResult> GenerateAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

public sealed class ScheduleService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl,
    TimeProvider timeProvider) : IScheduleService
{
    public async Task<SchedulePage> GetPageAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = await RequireManagerAsync(cancellationToken);
        var year = await dbContext.AcademicYears.AsNoTracking().SingleOrDefaultAsync(
            x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active, cancellationToken);
        if (year is null)
        {
            return new SchedulePage(null, null, null, [], [], []);
        }

        var assignments = await dbContext.TeachingAssignments.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToListAsync(cancellationToken);
        var classes = await dbContext.ClassGroups.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToDictionaryAsync(x => x.Id, cancellationToken);
        var subjects = await dbContext.Subjects.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToDictionaryAsync(x => x.Id, cancellationToken);
        var teacherIds = assignments.Select(x => x.TeacherMembershipId).ToList();
        var teachers = await dbContext.SchoolMemberships.AsNoTracking().Include(x => x.User)
            .Where(x => x.SchoolId == schoolId && teacherIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var labels = assignments.ToDictionary(
            x => x.Id,
            x => $"{classes[x.ClassGroupId].Code} · {subjects[x.SubjectId].Name} · {teachers[x.TeacherMembershipId].User.DisplayName}");

        var schedules = await dbContext.WeeklySchedules.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToListAsync(cancellationToken);
        var events = await dbContext.CalendarEvents.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).OrderBy(x => x.StartsOn).ToListAsync(cancellationToken);

        return new SchedulePage(
            year.Name,
            year.StartsOn,
            year.EndsOn,
            labels.Select(x => new AssignmentOption(x.Key, x.Value)).OrderBy(x => x.Label).ToList(),
            // Senin diurutkan paling atas, Minggu paling bawah.
            schedules.OrderBy(x => ((int)x.Day + 6) % 7).ThenBy(x => x.StartsAt)
                .Select(x => new WeeklyScheduleRow(x.Id, x.Day, x.SessionNumber, x.StartsAt, x.EndsAt, labels[x.TeachingAssignmentId]))
                .ToList(),
            events);
    }

    public async Task<int> AddEventAsync(CreateCalendarEventRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = await RequireManagerAsync(cancellationToken);
        var year = await RequireActiveYearAsync(schoolId, cancellationToken);
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 120 || !Enum.IsDefined(request.Kind))
        {
            throw new ArgumentException("Nama kegiatan wajib diisi (maksimal 120 karakter).");
        }

        if (request.StartsOn > request.EndsOn || request.StartsOn < year.StartsOn || request.EndsOn > year.EndsOn)
        {
            throw new ArgumentException("Tanggal harus berurutan dan berada di dalam tahun ajaran aktif.");
        }

        dbContext.CalendarEvents.Add(new CalendarEvent
        {
            SchoolId = schoolId,
            AcademicYearId = year.Id,
            Name = name,
            Kind = request.Kind,
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn
        });

        // Sesi kosong yang sudah terlanjur dibuat pada tanggal ini ikut dihapus.
        var sessions = await dbContext.TeachingSessions
            .Where(x => x.AcademicYearId == year.Id &&
                        x.SessionDate >= request.StartsOn && x.SessionDate <= request.EndsOn &&
                        x.Status == TeachingSessionStatus.Scheduled)
            .ToListAsync(cancellationToken);
        var removed = await RemoveEmptySessionsAsync(sessions, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return removed;
    }

    public async Task DeleteEventAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await RequireManagerAsync(cancellationToken);
        var item = await dbContext.CalendarEvents.SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException("Kegiatan kalender tidak ditemukan.");
        dbContext.CalendarEvents.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddScheduleAsync(CreateWeeklyScheduleRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = await RequireManagerAsync(cancellationToken);
        var year = await RequireActiveYearAsync(schoolId, cancellationToken);
        var assignment = await dbContext.TeachingAssignments.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == request.TeachingAssignmentId && x.AcademicYearId == year.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Penugasan mengajar tidak ditemukan.");

        if (!Enum.IsDefined(request.Day) || request.SessionNumber is < 1 or > 20 || request.StartsAt >= request.EndsAt)
        {
            throw new ArgumentException("Hari, jam ke, atau rentang jam tidak valid.");
        }

        var sameDay = await dbContext.WeeklySchedules.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id && x.Day == request.Day)
            .ToListAsync(cancellationToken);
        var teacherAssignmentIds = await dbContext.TeachingAssignments.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id && x.TeacherMembershipId == assignment.TeacherMembershipId)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var clash = sameDay.Any(x =>
            (x.ClassGroupId == assignment.ClassGroupId || teacherAssignmentIds.Contains(x.TeachingAssignmentId)) &&
            ((x.StartsAt < request.EndsAt && x.EndsAt > request.StartsAt) ||
             (x.ClassGroupId == assignment.ClassGroupId && x.SessionNumber == request.SessionNumber)));
        if (clash)
        {
            throw new InvalidOperationException("Jadwal bentrok dengan jadwal rombel atau guru yang sama.");
        }

        dbContext.WeeklySchedules.Add(new WeeklySchedule
        {
            SchoolId = schoolId,
            AcademicYearId = year.Id,
            ClassGroupId = assignment.ClassGroupId,
            TeachingAssignmentId = assignment.Id,
            Day = request.Day,
            SessionNumber = request.SessionNumber,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> DeleteScheduleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var schoolId = await RequireManagerAsync(cancellationToken);
        var slot = await dbContext.WeeklySchedules.SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException("Jadwal tidak ditemukan.");
        dbContext.WeeklySchedules.Remove(slot);

        // Hanya sesi hari ini dan setelahnya yang masih kosong yang ikut dihapus.
        var today = await GetSchoolDateAsync(schoolId, cancellationToken);
        var upcoming = await dbContext.TeachingSessions
            .Where(x => x.TeachingAssignmentId == slot.TeachingAssignmentId &&
                        x.SessionNumber == slot.SessionNumber &&
                        x.SessionDate >= today &&
                        x.Status == TeachingSessionStatus.Scheduled)
            .ToListAsync(cancellationToken);
        var removed = await RemoveEmptySessionsAsync(
            upcoming.Where(x => x.SessionDate.DayOfWeek == slot.Day).ToList(), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return removed;
    }

    public async Task<GenerateResult> GenerateAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var schoolId = await RequireManagerAsync(cancellationToken);
        var year = await RequireActiveYearAsync(schoolId, cancellationToken);
        if (from > to || from < year.StartsOn || to > year.EndsOn)
        {
            throw new ArgumentException("Rentang tanggal harus berada di dalam tahun ajaran aktif.");
        }

        var slots = await dbContext.WeeklySchedules.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToListAsync(cancellationToken);
        if (slots.Count == 0)
        {
            throw new InvalidOperationException("Isi jadwal mingguan terlebih dahulu.");
        }

        var assignments = await dbContext.TeachingAssignments.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToDictionaryAsync(x => x.Id, cancellationToken);
        var events = await dbContext.CalendarEvents.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id).ToListAsync(cancellationToken);
        var sessions = await dbContext.TeachingSessions.AsNoTracking()
            .Where(x => x.AcademicYearId == year.Id && x.SessionDate >= from && x.SessionDate <= to)
            .ToListAsync(cancellationToken);
        var sessionsByDate = sessions.ToLookup(x => x.SessionDate);

        var created = 0;
        var skippedByCalendar = 0;
        var skippedExisting = 0;
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var blocked = events.Any(x => x.StartsOn <= date && date <= x.EndsOn);
            foreach (var slot in slots.Where(x => x.Day == date.DayOfWeek))
            {
                var assignment = assignments[slot.TeachingAssignmentId];
                if (date < assignment.StartsOn || date > (assignment.EndsOn ?? year.EndsOn))
                {
                    continue;
                }

                if (blocked)
                {
                    skippedByCalendar++;
                    continue;
                }

                var exists = sessionsByDate[date].Any(x =>
                    (x.TeachingAssignmentId == slot.TeachingAssignmentId && x.SessionNumber == slot.SessionNumber) ||
                    (x.ClassGroupId == slot.ClassGroupId && x.Status != TeachingSessionStatus.Cancelled &&
                     (x.SessionNumber == slot.SessionNumber || (x.StartsAt < slot.EndsAt && x.EndsAt > slot.StartsAt))));
                if (exists)
                {
                    skippedExisting++;
                    continue;
                }

                dbContext.TeachingSessions.Add(new TeachingSession
                {
                    SchoolId = schoolId,
                    AcademicYearId = year.Id,
                    ClassGroupId = slot.ClassGroupId,
                    TeachingAssignmentId = slot.TeachingAssignmentId,
                    SessionDate = date,
                    SessionNumber = slot.SessionNumber,
                    StartsAt = slot.StartsAt,
                    EndsAt = slot.EndsAt
                });
                created++;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return new GenerateResult(created, skippedByCalendar, skippedExisting);
    }

    private async Task<int> RemoveEmptySessionsAsync(List<TeachingSession> sessions, CancellationToken cancellationToken)
    {
        var ids = sessions.Select(x => x.Id).ToList();
        var filled = await dbContext.AttendanceRecords.AsNoTracking()
            .Where(x => ids.Contains(x.TeachingSessionId))
            .Select(x => x.TeachingSessionId)
            .ToListAsync(cancellationToken);
        var empty = sessions.Where(x => !filled.Contains(x.Id)).ToList();
        dbContext.TeachingSessions.RemoveRange(empty);
        return empty.Count;
    }

    private async Task<Guid> RequireManagerAsync(CancellationToken cancellationToken)
    {
        if (requestContext.SchoolId is not Guid schoolId ||
            !await accessControl.IsAllowedAsync("academic.assignment.manage", new AccessTarget(), cancellationToken))
        {
            throw new UnauthorizedAccessException("The active role cannot manage schedules.");
        }

        return schoolId;
    }

    private async Task<AcademicYear> RequireActiveYearAsync(Guid schoolId, CancellationToken cancellationToken) =>
        await dbContext.AcademicYears.AsNoTracking().SingleOrDefaultAsync(
            x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active, cancellationToken)
        ?? throw new InvalidOperationException("Aktifkan tahun ajaran terlebih dahulu.");

    private async Task<DateOnly> GetSchoolDateAsync(Guid schoolId, CancellationToken cancellationToken)
    {
        var timeZoneId = await dbContext.Schools.AsNoTracking()
            .Where(x => x.Id == schoolId).Select(x => x.TimeZoneId).SingleOrDefaultAsync(cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId ?? "Asia/Jakarta");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);
    }
}
