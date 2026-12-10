using Microsoft.AspNetCore.Identity;
using SIMS.Web.Modules.Schools;

namespace SIMS.Web.Core.Identity;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
}

public sealed class SchoolMembership : ISchoolOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid UserId { get; set; }
    public string? EmployeeNumber { get; set; }
    public bool IsActive { get; set; } = true;
    public DateOnly JoinedOn { get; set; }
    public School School { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}

public sealed class LoginChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public ApplicationUser User { get; set; } = null!;
}