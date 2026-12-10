using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Schools;

namespace SIMS.Web.Core.Identity;

public sealed record FirstSchoolProvisioningRequest(
    string SchoolName,
    string? Npsn,
    string TimeZoneId,
    string AdminDisplayName,
    string AdminEmail,
    string AdminPassword);

public sealed record FirstSchoolProvisioningResult(
    Guid SchoolId,
    Guid AdminUserId,
    string AdminEmail);

public sealed class SchoolProvisioningService(
    SimsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    ICurrentRequestContext requestContext,
    TimeProvider timeProvider)
{
    public async Task<FirstSchoolProvisioningResult> ProvisionFirstSchoolAsync(
        FirstSchoolProvisioningRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!requestContext.IsTrustedSystemOperation)
        {
            throw new UnauthorizedAccessException("First-school provisioning is only available to the local bootstrap command.");
        }

        var schoolName = request.SchoolName.Trim();
        var npsn = string.IsNullOrWhiteSpace(request.Npsn) ? null : request.Npsn.Trim();
        var adminName = request.AdminDisplayName.Trim();
        var adminEmail = request.AdminEmail.Trim();
        var (timeZoneId, timeZone) = ResolveTimeZone(request.TimeZoneId);

        if (schoolName.Length is 0 or > 200)
        {
            throw new ArgumentException("School name is required and must be at most 200 characters.", nameof(request));
        }
        if (npsn is not null && !Regex.IsMatch(npsn, "^[0-9]{8}$", RegexOptions.CultureInvariant))
        {
            throw new ArgumentException("NPSN must contain exactly 8 digits when provided.", nameof(request));
        }
        if (adminName.Length is 0 or > 200)
        {
            throw new ArgumentException("Administrator name is required and must be at most 200 characters.", nameof(request));
        }
        if (!new EmailAddressAttribute().IsValid(adminEmail))
        {
            throw new ArgumentException("A valid administrator email address is required.", nameof(request));
        }
        if (string.IsNullOrWhiteSpace(request.AdminPassword))
        {
            throw new ArgumentException("An administrator password is required.", nameof(request));
        }

        IDbContextTransaction? transaction = null;
        if (dbContext.Database.IsRelational())
        {
            transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            if (await dbContext.Schools.IgnoreQueryFilters().AnyAsync(cancellationToken))
            {
                throw new InvalidOperationException("A school already exists. First-school bootstrap can only run on an empty database.");
            }
            if (npsn is not null && await dbContext.Schools.IgnoreQueryFilters().AnyAsync(x => x.Npsn == npsn, cancellationToken))
            {
                throw new InvalidOperationException("A school with this NPSN already exists.");
            }

            var roles = await dbContext.RoleDefinitions
                .Where(x => x.Code == "operator-sekolah" || x.Code == "kepala-sekolah")
                .ToDictionaryAsync(x => x.Code, cancellationToken);
            if (!roles.ContainsKey("operator-sekolah") || !roles.ContainsKey("kepala-sekolah"))
            {
                throw new InvalidOperationException("The default school roles are missing. Run the role catalog seeder first.");
            }

            var now = timeProvider.GetUtcNow();
            var school = new School
            {
                Name = schoolName,
                Npsn = npsn,
                TimeZoneId = timeZoneId,
                CreatedAtUtc = now,
                IsActive = true
            };
            dbContext.Schools.Add(school);

            var admin = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                DisplayName = adminName,
                EmailConfirmed = false
            };
            var createUserResult = await userManager.CreateAsync(admin, request.AdminPassword);
            if (!createUserResult.Succeeded)
            {
                var errors = string.Join("; ", createUserResult.Errors.Select(x => x.Description));
                throw new InvalidOperationException($"Could not create the administrator account: {errors}");
            }

            var membership = new SchoolMembership
            {
                SchoolId = school.Id,
                UserId = admin.Id,
                IsActive = true,
                JoinedOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime)
            };
            dbContext.SchoolMemberships.Add(membership);

            foreach (var roleCode in new[] { "kepala-sekolah", "operator-sekolah" })
            {
                dbContext.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    SchoolId = school.Id,
                    MembershipId = membership.Id,
                    RoleDefinitionId = roles[roleCode].Id,
                    ScopeKind = DataScopeKind.School,
                    ValidFrom = membership.JoinedOn,
                    AssignedByUserId = admin.Id,
                    AssignedAtUtc = now
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new FirstSchoolProvisioningResult(school.Id, admin.Id, adminEmail);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private static (string Id, TimeZoneInfo TimeZone) ResolveTimeZone(string value)
    {
        var candidate = value.Trim().ToUpperInvariant() switch
        {
            "WIB" => "Asia/Jakarta",
            "WITA" => "Asia/Makassar",
            "WIT" => "Asia/Jayapura",
            _ => value.Trim()
        };

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(candidate, out var ianaId))
        {
            candidate = ianaId;
        }

        try
        {
            return (candidate, TimeZoneInfo.FindSystemTimeZoneById(candidate));
        }
        catch (TimeZoneNotFoundException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(candidate, out var windowsId))
            {
                try
                {
                    return (candidate, TimeZoneInfo.FindSystemTimeZoneById(windowsId));
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }

            throw new ArgumentException("The configured school time zone is invalid. Use an IANA/Windows ID or WIB, WITA, WIT.", nameof(value));
        }
        catch (InvalidTimeZoneException)
        {
            throw new ArgumentException("The configured school time zone is invalid. Use an IANA/Windows ID or WIB, WITA, WIT.", nameof(value));
        }
    }
}