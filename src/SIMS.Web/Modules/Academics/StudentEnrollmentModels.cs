using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Modules.Academics;

public sealed record StudentRequest(
    string LocalStudentNumber,
    string? Nisn,
    string FullName,
    DateOnly? BirthDate,
    bool IsActive = true);

public sealed record EnrollStudentRequest(
    Guid StudentId,
    Guid ClassGroupId,
    DateOnly StartsOn);

public sealed record TransferEnrollmentRequest(
    Guid TargetClassGroupId,
    DateOnly EffectiveDate);

public sealed record CloseEnrollmentRequest(
    EnrollmentStatus Status,
    DateOnly EndsOn);

public sealed record StudentEnrollmentViewModel(
    Guid Id,
    Guid ClassGroupId,
    string ClassGroupCode,
    string ClassGroupName,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    EnrollmentStatus Status);

public sealed record StudentViewModel(
    Guid Id,
    string LocalStudentNumber,
    string? Nisn,
    string FullName,
    DateOnly? BirthDate,
    bool IsActive,
    StudentEnrollmentViewModel? ActiveEnrollment,
    IReadOnlyList<StudentEnrollmentViewModel> EnrollmentHistory);

public sealed record StudentEnrollmentPageOptions(
    Guid? ActiveAcademicYearId,
    string? ActiveAcademicYearName,
    DateOnly? AcademicYearStartsOn,
    DateOnly? AcademicYearEndsOn,
    DateOnly? DefaultEffectiveDate,
    IReadOnlyList<ClassGroupViewModel> ClassGroups);

public sealed record StudentImportRowError(
    int RowNumber,
    string Message);

public sealed record StudentImportResult(
    bool Succeeded,
    int TotalRows,
    int ImportedCount,
    int EnrolledCount,
    string? AcademicYearName,
    IReadOnlyList<StudentImportRowError> Errors);
