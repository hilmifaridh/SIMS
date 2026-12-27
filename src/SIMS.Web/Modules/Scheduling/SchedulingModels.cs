using SIMS.Web.Core;

namespace SIMS.Web.Modules.Scheduling;

public enum CalendarEventKind { Holiday, Exam }

public sealed class CalendarEvent : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public string Name { get; set; } = string.Empty;
    public CalendarEventKind Kind { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
}

public sealed class WeeklySchedule : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassGroupId { get; set; }
    public Guid TeachingAssignmentId { get; set; }
    public DayOfWeek Day { get; set; }
    public int SessionNumber { get; set; }
    public TimeOnly StartsAt { get; set; }
    public TimeOnly EndsAt { get; set; }
}

public sealed record CreateCalendarEventRequest(string? Name, CalendarEventKind Kind, DateOnly StartsOn, DateOnly EndsOn);

public sealed record CreateWeeklyScheduleRequest(
    Guid TeachingAssignmentId, DayOfWeek Day, int SessionNumber, TimeOnly StartsAt, TimeOnly EndsAt);

public sealed record AssignmentOption(Guid Id, string Label);

public sealed record WeeklyScheduleRow(
    Guid Id, DayOfWeek Day, int SessionNumber, TimeOnly StartsAt, TimeOnly EndsAt, string Label);

public sealed record SchedulePage(
    string? AcademicYearName,
    DateOnly? YearStartsOn,
    DateOnly? YearEndsOn,
    IReadOnlyList<AssignmentOption> Assignments,
    IReadOnlyList<WeeklyScheduleRow> Schedules,
    IReadOnlyList<CalendarEvent> Events);

public sealed record GenerateResult(int Created, int SkippedByCalendar, int SkippedExisting);
