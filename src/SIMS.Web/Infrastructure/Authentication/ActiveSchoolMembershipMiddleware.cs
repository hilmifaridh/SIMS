using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using SIMS.Web.Core.Identity;

namespace SIMS.Web.Infrastructure.Authentication;

public sealed class ActiveSchoolMembershipMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IActiveSchoolMembershipValidator validator)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var userId = ParseClaim(context.User, ClaimTypes.NameIdentifier);
            var schoolId = ParseClaim(context.User, "school_id");
            var membershipId = ParseClaim(context.User, "membership_id");
            var isValid = userId is Guid validUserId &&
                          schoolId is Guid validSchoolId &&
                          membershipId is Guid validMembershipId &&
                          await validator.IsValidAsync(validUserId, validSchoolId, validMembershipId, context.RequestAborted);

            if (!isValid)
            {
                await context.SignOutAsync(IdentityConstants.ApplicationScheme);
                context.Response.Redirect("/Auth/Login?membership=inactive");
                return;
            }
        }

        await next(context);
    }

    private static Guid? ParseClaim(ClaimsPrincipal principal, string claimType) =>
        Guid.TryParse(principal.FindFirstValue(claimType), out var value) ? value : null;
}