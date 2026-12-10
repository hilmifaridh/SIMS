using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Modules.Onboarding;

public interface ISchoolProfileService
{
    Task<SchoolProfileRequest> GetAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(SchoolProfileRequest request, CancellationToken cancellationToken = default);
}

public sealed class SchoolProfileService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl) : ISchoolProfileService
{
    public async Task<SchoolProfileRequest> GetAsync(CancellationToken cancellationToken = default)
    {
        var school = await GetCurrentSchoolAsync(cancellationToken);
        return new SchoolProfileRequest(school.Name, school.Npsn, school.TimeZoneId);
    }

    public async Task UpdateAsync(SchoolProfileRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var allowed = await accessControl.IsAllowedAsync(
            "school.profile.manage",
            new AccessTarget(),
            cancellationToken);
        if (!allowed)
        {
            throw new UnauthorizedAccessException("The active role cannot manage the school profile.");
        }

        var name = request.Name.Trim();
        var npsn = string.IsNullOrWhiteSpace(request.Npsn) ? null : request.Npsn.Trim();
        var timeZoneId = request.TimeZoneId.Trim();
        if (name.Length is 0 or > 200)
        {
            throw new ArgumentException("School name is required and must be at most 200 characters.", nameof(request));
        }
        if (npsn is not null && (npsn.Length != 8 || !npsn.All(char.IsDigit)))
        {
            throw new ArgumentException("NPSN must contain exactly 8 digits.", nameof(request));
        }
        if (!TryResolveTimeZone(timeZoneId, out var canonicalTimeZoneId))
        {
            throw new ArgumentException("School time zone is invalid.", nameof(request));
        }

        var school = await GetCurrentSchoolAsync(cancellationToken);
        school.Name = name;
        school.Npsn = npsn;
        school.TimeZoneId = canonicalTimeZoneId;
        await dbContext.SaveChangesAsync(cancellationToken);

        _ = schoolId;
    }

    private async Task<Modules.Schools.School> GetCurrentSchoolAsync(CancellationToken cancellationToken)
    {
        var schoolId = RequireSchoolId();
        return await dbContext.Schools
            .SingleOrDefaultAsync(x => x.Id == schoolId, cancellationToken)
            ?? throw new InvalidOperationException("The active school was not found.");
    }

    private Guid RequireSchoolId() =>
        requestContext.SchoolId ?? throw new UnauthorizedAccessException("An active school context is required.");

    private static bool TryResolveTimeZone(string value, out string canonicalId)
    {
        canonicalId = value.ToUpperInvariant() switch
        {
            "WIB" => "Asia/Jakarta",
            "WITA" => "Asia/Makassar",
            "WIT" => "Asia/Jayapura",
            _ => value
        };

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(canonicalId);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(canonicalId, out var windowsId))
            {
                try
                {
                    _ = TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                    return true;
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }
        }
        catch (InvalidTimeZoneException)
        {
        }

        return false;
    }
}
