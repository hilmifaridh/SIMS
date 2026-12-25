using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;

namespace SIMS.Web.Infrastructure.Mvc;

public sealed class SchoolContextViewDataFilter(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.Controller is Controller controller &&
            requestContext.SchoolId is Guid schoolId &&
            requestContext.MembershipId is Guid membershipId)
        {
            var schoolName = await dbContext.Schools
                .AsNoTracking()
                .Where(x => x.Id == schoolId)
                .Select(x => x.Name)
                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

            var activeYearName = await dbContext.AcademicYears
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var roleQuery = dbContext.UserRoleAssignments
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId &&
                            x.MembershipId == membershipId &&
                            !x.IsRevoked &&
                            x.ValidFrom <= today &&
                            (x.ValidTo == null || x.ValidTo >= today));

            var roleNames = await roleQuery
                .Select(x => x.RoleDefinition.Name)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync(context.HttpContext.RequestAborted);

            var permissionCodes = await roleQuery
                .SelectMany(x => x.RoleDefinition.RolePermissions)
                .Select(rp => rp.PermissionDefinition.Code)
                .Distinct()
                .ToListAsync(context.HttpContext.RequestAborted);

            controller.ViewData["SchoolName"] = schoolName ?? "Sekolah";
            controller.ViewData["ActiveYearName"] = activeYearName ?? "Belum diaktifkan";
            controller.ViewData["RoleNames"] = roleNames.Count == 0
                ? "Administrator"
                : string.Join(", ", roleNames);
            controller.ViewData["Permissions"] = permissionCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        await next();
    }
}
