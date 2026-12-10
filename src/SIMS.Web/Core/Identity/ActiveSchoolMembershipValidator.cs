using Microsoft.EntityFrameworkCore;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Core.Identity;

public interface IActiveSchoolMembershipValidator
{
    Task<bool> IsValidAsync(Guid userId, Guid schoolId, Guid membershipId, CancellationToken cancellationToken = default);
}

public sealed class ActiveSchoolMembershipValidator(SimsDbContext dbContext) : IActiveSchoolMembershipValidator
{
    public Task<bool> IsValidAsync(
        Guid userId,
        Guid schoolId,
        Guid membershipId,
        CancellationToken cancellationToken = default) =>
        dbContext.SchoolMemberships
            .IgnoreQueryFilters()
            .AnyAsync(x => x.Id == membershipId &&
                           x.UserId == userId &&
                           x.SchoolId == schoolId &&
                           x.IsActive &&
                           x.School.IsActive,
                cancellationToken);
}