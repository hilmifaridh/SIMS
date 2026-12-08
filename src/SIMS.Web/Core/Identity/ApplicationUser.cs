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