using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Scheduling;

namespace SIMS.Tests;

public sealed class ScheduleServiceTests
{
    [Fact]
    public async Task GenerateSkipsCalendarDatesAndDoesNotDuplicate()
    {
        var context = new Context(Guid.NewGuid());
        var options = new DbContextOptionsBuilder<SimsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new SimsDbContext(options, context);
        var schoolId = context.SchoolId!.Value;
        var monday = new DateOnly(2027, 1, 4);
        var year = new AcademicYear
        {
            SchoolId = schoolId,
            Name = "2026/2027",
            StartsOn = new DateOnly(2026, 7, 1),
            EndsOn = new DateOnly(2027, 6, 30),
            Status = AcademicYearStatus.Active
        };
        var assignment = new TeachingAssignment
        {
            SchoolId = schoolId,
            AcademicYearId = year.Id,
            ClassGroupId = Guid.NewGuid(),
            SubjectId = Guid.NewGuid(),
            TeacherMembershipId = Guid.NewGuid(),
            StartsOn = year.StartsOn
        };
        db.AddRange(year, assignment);
        await db.SaveChangesAsync();

        var service = new ScheduleService(db, context, new AllowAll(), TimeProvider.System);
        await service.AddScheduleAsync(new CreateWeeklyScheduleRequest(
            assignment.Id, DayOfWeek.Monday, 1, new TimeOnly(7, 0), new TimeOnly(8, 0)));
        await service.AddEventAsync(new CreateCalendarEventRequest(
            "Ujian", CalendarEventKind.Exam, monday.AddDays(7), monday.AddDays(7)));

        var first = await service.GenerateAsync(monday, monday.AddDays(20));
        var second = await service.GenerateAsync(monday, monday.AddDays(20));

        Assert.Equal(new GenerateResult(2, 1, 0), first);
        Assert.Equal(new GenerateResult(0, 1, 2), second);
        Assert.Equal(2, await db.TeachingSessions.CountAsync());
    }

    private sealed class Context(Guid schoolId) : ICurrentRequestContext
    {
        public Guid? SchoolId { get; } = schoolId;
        public Guid? UserId { get; } = Guid.NewGuid();
        public Guid? MembershipId { get; } = Guid.NewGuid();
        public bool IsTrustedSystemOperation => false;
    }

    private sealed class AllowAll : IAccessControlService
    {
        public Task<bool> IsAllowedAsync(string permissionCode, AccessTarget target, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
