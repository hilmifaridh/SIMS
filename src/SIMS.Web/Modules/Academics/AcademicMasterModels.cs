namespace SIMS.Web.Modules.Academics;

public sealed record ClassGroupRequest(
    string Code,
    string Name,
    int GradeLevel);

public sealed record SubjectRequest(
    string Code,
    string Name);

public sealed record ClassGroupViewModel(
    Guid Id,
    string Code,
    string Name,
    int GradeLevel);

public sealed record SubjectViewModel(
    Guid Id,
    string Code,
    string Name);

public sealed record AcademicYearOptionViewModel(
    Guid Id,
    string Name,
    DateOnly StartsOn,
    DateOnly EndsOn);

public sealed record AcademicMasterCopySelection(
    Guid SourceAcademicYearId,
    IReadOnlyCollection<Guid> ClassGroupIds,
    IReadOnlyCollection<Guid> SubjectIds);

public sealed record AcademicMasterCopySourceViewModel(
    Guid AcademicYearId,
    IReadOnlyList<ClassGroupViewModel> ClassGroups,
    IReadOnlyList<SubjectViewModel> Subjects);
