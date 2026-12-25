using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Attendance;

public sealed record CreateTeachingSessionRequest(
    Guid TeachingAssignmentId,
    DateOnly SessionDate,
    int SessionNumber,
    TimeOnly StartsAt,
    TimeOnly EndsAt);

public sealed record TeachingSessionViewModel(
    Guid Id,
    Guid TeachingAssignmentId,
    Guid ClassGroupId,
    string ClassGroupCode,
    string ClassGroupName,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    Guid TeacherMembershipId,
    string TeacherName,
    DateOnly SessionDate,
    int SessionNumber,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    TeachingSessionStatus Status,
    int AttendanceCount);

public sealed record TeachingSessionPageOptions(
    Guid? ActiveAcademicYearId,
    string? ActiveAcademicYearName,
    DateOnly? AcademicYearStartsOn,
    DateOnly? AcademicYearEndsOn,
    DateOnly? DefaultDate,
    IReadOnlyList<ClassGroupViewModel> ClassGroups,
    IReadOnlyList<TeachingAssignmentViewModel> Assignments);

public sealed record SessionStudentAttendanceRow(
    Guid EnrollmentId,
    Guid StudentId,
    string LocalStudentNumber,
    string FullName,
    AttendanceStatus? Status,
    string? Note);

public sealed record AttendanceSheetViewModel(
    TeachingSessionViewModel Session,
    IReadOnlyList<SessionStudentAttendanceRow> Students,
    bool CanRecord);
