using SIMS.Web.Core.Identity;
using SIMS.Web.Core;

namespace SIMS.Web.Core.Authorization;

public enum DataScopeKind
{
    School,
    AcademicYear,
    ClassGroup,
    TeachingAssignment,
    StudentSet,
    Unit,
    DutyShift,
    Self
}

public sealed class RoleDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public ICollection<RolePermission> RolePermissions { get; set; } = [];
}

public sealed class PermissionDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class RolePermission
{
    public Guid RoleDefinitionId { get; set; }
    public Guid PermissionDefinitionId { get; set; }
    public RoleDefinition RoleDefinition { get; set; } = null!;
    public PermissionDefinition PermissionDefinition { get; set; } = null!;
}

public sealed class UserRoleAssignment : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid MembershipId { get; set; }
    public Guid RoleDefinitionId { get; set; }
    public DataScopeKind ScopeKind { get; set; }
    public Guid? ScopeId { get; set; }
    public Guid? AcademicYearId { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public Guid AssignedByUserId { get; set; }
    public DateTimeOffset AssignedAtUtc { get; set; }
    public bool IsRevoked { get; set; }
    public SchoolMembership Membership { get; set; } = null!;
    public RoleDefinition RoleDefinition { get; set; } = null!;
    public ICollection<UserRoleStudentScope> StudentScopes { get; set; } = [];
}

public sealed class UserRoleStudentScope : ISchoolOwned
{
    public Guid SchoolId { get; set; }
    public Guid RoleAssignmentId { get; set; }
    public Guid StudentId { get; set; }
    public Guid AcademicYearId { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public UserRoleAssignment RoleAssignment { get; set; } = null!;
}