namespace SIMS.Web.Modules.Academics;

public sealed record CreateTeachingAssignmentRequest(
    Guid ClassGroupId,
    Guid SubjectId,
    Guid TeacherMembershipId,
    DateOnly StartsOn,
    DateOnly? EndsOn = null);

public sealed record TeachingAssignmentViewModel(
    Guid Id,
    Guid ClassGroupId,
    string ClassGroupCode,
    string ClassGroupName,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    Guid TeacherMembershipId,
    string TeacherName,
    string TeacherEmail,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    bool HasSessions);

public sealed record TeacherOptionViewModel(
    Guid MembershipId,
    string DisplayName,
    string Email,
    string? EmployeeNumber);

public sealed record TeachingAssignmentPageOptions(
    Guid? ActiveAcademicYearId,
    string? ActiveAcademicYearName,
    DateOnly? AcademicYearStartsOn,
    DateOnly? AcademicYearEndsOn,
    DateOnly? DefaultStartsOn,
    IReadOnlyList<ClassGroupViewModel> ClassGroups,
    IReadOnlyList<SubjectViewModel> Subjects,
    IReadOnlyList<TeacherOptionViewModel> Teachers);
