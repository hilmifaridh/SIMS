using SIMS.Web.Core.Authorization;

namespace SIMS.Web.Modules.Staff;

public sealed record CreateStaffAccountRequest(
    string DisplayName,
    string Email,
    string Password,
    string? EmployeeNumber,
    IReadOnlyCollection<string>? RoleCodes);

public sealed record UpdateStaffAccountRequest(
    string DisplayName,
    string? EmployeeNumber,
    bool IsActive);

public sealed record AssignStaffRoleRequest(
    Guid MembershipId,
    string RoleCode,
    DataScopeKind ScopeKind = DataScopeKind.School,
    Guid? AcademicYearId = null,
    Guid? ScopeId = null);

public sealed record RoleOptionViewModel(
    string Code,
    string Name);

public sealed record StaffRoleAssignmentViewModel(
    Guid Id,
    string RoleCode,
    string RoleName,
    DataScopeKind ScopeKind,
    Guid? AcademicYearId,
    Guid? ScopeId,
    bool IsRevoked);

public sealed record StaffMemberViewModel(
    Guid MembershipId,
    Guid UserId,
    string DisplayName,
    string Email,
    string? EmployeeNumber,
    bool IsActive,
    DateOnly JoinedOn,
    IReadOnlyList<StaffRoleAssignmentViewModel> Roles);

public sealed record StaffPageOptions(
    Guid? ActiveAcademicYearId,
    string? ActiveAcademicYearName,
    IReadOnlyList<RoleOptionViewModel> Roles);

public sealed record StaffImportRowError(
    int RowNumber,
    string Message);

public sealed record StaffImportResult(
    bool Succeeded,
    int TotalRows,
    int ImportedCount,
    IReadOnlyList<StaffImportRowError> Errors);
