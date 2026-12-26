using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core.Identity;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Core.Authorization;

public sealed record AccessTarget(
    Guid? AcademicYearId = null,
    Guid? ClassGroupId = null,
    Guid? TeachingAssignmentId = null,
    Guid? StudentId = null,
    Guid? UnitId = null,
    Guid? DutyShiftId = null,
    Guid? OwnerUserId = null);

public interface IAccessControlService
{
    Task<bool> IsAllowedAsync(
        string permissionCode,
        AccessTarget target,
        CancellationToken cancellationToken = default);
}

public sealed class AccessControlService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    TimeProvider timeProvider) : IAccessControlService
{
    public async Task<bool> IsAllowedAsync(
        string permissionCode,
        AccessTarget target,
        CancellationToken cancellationToken = default)
    {
        if (requestContext.SchoolId is not Guid schoolId ||
            requestContext.UserId is not Guid userId ||
            requestContext.MembershipId is not Guid membershipId ||
            string.IsNullOrWhiteSpace(permissionCode))
        {
            return false;
        }

        var timeZoneId = await dbContext.Schools
            .Where(x => x.Id == schoolId && x.IsActive)
            .Select(x => x.TimeZoneId)
            .SingleOrDefaultAsync(cancellationToken);
        if (timeZoneId is null)
        {
            return false;
        }

        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);
        var validAssignments = dbContext.UserRoleAssignments
            .AsNoTracking()
            .Where(x => x.MembershipId == membershipId &&
                        x.Membership.UserId == userId &&
                        x.Membership.IsActive &&
                        !x.IsRevoked &&
                        x.ValidFrom <= today &&
                        (x.ValidTo == null || x.ValidTo >= today) &&
                        x.RoleDefinition.IsEnabled &&
                        x.RoleDefinition.RolePermissions.Any(rp => rp.PermissionDefinition.Code == permissionCode));

        /*return await validAssignments.AnyAsync(x =>
            x.ScopeKind == DataScopeKind.School ||*/
                // Guru Mapel ber-scope School hanya berlaku untuk penugasan mengajarnya sendiri (izin jurnal.*).
        var teachesTarget = target.TeachingAssignmentId is Guid assignmentId &&
            await dbContext.TeachingAssignments.AnyAsync(t =>
                t.Id == assignmentId &&
                t.SchoolId == schoolId &&
                t.TeacherMembershipId == membershipId &&
                (t.EndsOn == null || t.EndsOn >= today),
                cancellationToken);
        var limitToOwnTeaching = permissionCode.StartsWith("jurnal.", StringComparison.Ordinal) && !teachesTarget;

        return await validAssignments.AnyAsync(x =>
            (x.ScopeKind == DataScopeKind.School &&
             (!limitToOwnTeaching || x.RoleDefinition.Code != "guru-mapel")) ||
            (x.ScopeKind == DataScopeKind.AcademicYear && target.AcademicYearId != null && x.ScopeId == target.AcademicYearId) ||
            (x.ScopeKind == DataScopeKind.ClassGroup && target.ClassGroupId != null &&
             x.ScopeId == target.ClassGroupId && (x.AcademicYearId == null || x.AcademicYearId == target.AcademicYearId)) ||
            (x.ScopeKind == DataScopeKind.TeachingAssignment && target.TeachingAssignmentId != null &&
             x.ScopeId == target.TeachingAssignmentId && (x.AcademicYearId == null || x.AcademicYearId == target.AcademicYearId)) ||
            (x.ScopeKind == DataScopeKind.StudentSet && target.StudentId != null && target.AcademicYearId != null &&
             x.StudentScopes.Any(s => s.StudentId == target.StudentId && s.AcademicYearId == target.AcademicYearId &&
                                      s.ValidFrom <= today && (s.ValidTo == null || s.ValidTo >= today))) ||
            (x.ScopeKind == DataScopeKind.Unit && target.UnitId != null && x.ScopeId == target.UnitId) ||
            (x.ScopeKind == DataScopeKind.DutyShift && target.DutyShiftId != null && x.ScopeId == target.DutyShiftId) ||
            (x.ScopeKind == DataScopeKind.Self && target.OwnerUserId == userId),
            cancellationToken);
    }
}