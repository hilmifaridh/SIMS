using SIMS.Web.Core;

namespace SIMS.Web.Modules.Attendance;

public enum AttendanceStatus { Present, Sick, Permission, Absent }
public enum TeachingSessionStatus { Scheduled, Completed, Cancelled }

public sealed class TeachingSession : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassGroupId { get; set; }
    public Guid TeachingAssignmentId { get; set; }
    public DateOnly SessionDate { get; set; }
    public int SessionNumber { get; set; }
    public TimeOnly StartsAt { get; set; }
    public TimeOnly EndsAt { get; set; }
    public TeachingSessionStatus Status { get; set; } = TeachingSessionStatus.Scheduled;
}

public sealed class AttendanceRecord : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassGroupId { get; set; }
    public Guid TeachingSessionId { get; set; }
    public Guid EnrollmentId { get; set; }
    public Guid StudentId { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Note { get; set; }
    public Guid RecordedByMembershipId { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public int Version { get; set; }
}

public sealed class AttendanceAuditEntry : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid AttendanceRecordId { get; set; }
    public Guid TeachingSessionId { get; set; }
    public Guid StudentId { get; set; }
    public AttendanceStatus? PreviousStatus { get; set; }
    public AttendanceStatus? NewStatus { get; set; }
    public string? PreviousNote { get; set; }
    public string? NewNote { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid ActorMembershipId { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}