using System.Security.Claims;

namespace SIMS.Web.Core;

public interface ISchoolOwned
{
    Guid SchoolId { get; }
}

public interface ICurrentRequestContext
{
    Guid? SchoolId { get; }
    Guid? UserId { get; }
    Guid? MembershipId { get; }
    bool IsTrustedSystemOperation { get; }
}

public sealed class CurrentRequestContext(IHttpContextAccessor accessor) : ICurrentRequestContext
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;
    public Guid? SchoolId => GetGuidClaim("school_id");
    public Guid? UserId => GetGuidClaim(ClaimTypes.NameIdentifier);
    public Guid? MembershipId => GetGuidClaim("membership_id");
    public bool IsTrustedSystemOperation => false;

    private Guid? GetGuidClaim(string claimType)
    {
        var value = User?.FindFirstValue(claimType);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}

public sealed class BootstrapOperationContext : ICurrentRequestContext
{
    public Guid? SchoolId => null;
    public Guid? UserId => null;
    public Guid? MembershipId => null;
    public bool IsTrustedSystemOperation => true;
}