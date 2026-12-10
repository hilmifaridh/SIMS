using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Modules.Academics;

public interface IAcademicMasterService
{
    Task<IReadOnlyList<ClassGroupViewModel>> GetClassGroupsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubjectViewModel>> GetSubjectsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AcademicYearOptionViewModel>> GetPreviousAcademicYearsAsync(CancellationToken cancellationToken = default);
    Task<bool> CanEditBeforeYearStartsAsync(CancellationToken cancellationToken = default);
    Task<Guid> CreateClassGroupAsync(ClassGroupRequest request, CancellationToken cancellationToken = default);
    Task<Guid> CreateSubjectAsync(SubjectRequest request, CancellationToken cancellationToken = default);
    Task UpdateClassGroupAsync(Guid id, ClassGroupRequest request, CancellationToken cancellationToken = default);
    Task UpdateSubjectAsync(Guid id, SubjectRequest request, CancellationToken cancellationToken = default);
    Task DeleteClassGroupAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteSubjectAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AcademicMasterCopySourceViewModel>> GetCopySourcesAsync(CancellationToken cancellationToken = default);
    Task CopyFromAcademicYearAsync(AcademicMasterCopySelection selection, CancellationToken cancellationToken = default);
}

public sealed class AcademicMasterService(
    SimsDbContext dbContext,
    ICurrentRequestContext requestContext,
    IAccessControlService accessControl,
    TimeProvider timeProvider) : IAcademicMasterService
{
    public async Task<IReadOnlyList<ClassGroupViewModel>> GetClassGroupsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var academicYearId = await GetActiveAcademicYearIdAsync(schoolId, cancellationToken);
        return await dbContext.ClassGroups
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == academicYearId)
            .OrderBy(x => x.GradeLevel)
            .ThenBy(x => x.Code)
            .Select(x => new ClassGroupViewModel(x.Id, x.Code, x.Name, x.GradeLevel))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SubjectViewModel>> GetSubjectsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var academicYearId = await GetActiveAcademicYearIdAsync(schoolId, cancellationToken);
        return await dbContext.Subjects
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId && x.AcademicYearId == academicYearId)
            .OrderBy(x => x.Code)
            .Select(x => new SubjectViewModel(x.Id, x.Code, x.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AcademicYearOptionViewModel>> GetPreviousAcademicYearsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var targetYear = await GetActiveAcademicYearAsync(schoolId, cancellationToken);
        return await dbContext.AcademicYears
            .AsNoTracking()
            .Where(x => x.SchoolId == schoolId &&
                        x.Id != targetYear.Id &&
                        x.EndsOn < targetYear.StartsOn)
            .OrderByDescending(x => x.EndsOn)
            .Select(x => new AcademicYearOptionViewModel(x.Id, x.Name, x.StartsOn, x.EndsOn))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> CanEditBeforeYearStartsAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var targetYear = await GetActiveAcademicYearAsync(schoolId, cancellationToken);
        var currentDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        return currentDate < targetYear.StartsOn;
    }

    public async Task<Guid> CreateClassGroupAsync(ClassGroupRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.class.manage", cancellationToken);
        var academicYearId = await GetActiveAcademicYearIdAsync(schoolId, cancellationToken);

        var code = NormalizeCode(request.Code);
        var name = request.Name.Trim();
        if (code.Length is 0 or > 40)
        {
            throw new ArgumentException("Class code is required and must be at most 40 characters.", nameof(request));
        }
        if (name.Length is 0 or > 100)
        {
            throw new ArgumentException("Class name is required and must be at most 100 characters.", nameof(request));
        }
        if (request.GradeLevel is < 1 or > 99)
        {
            throw new ArgumentException("Grade level must be between 1 and 99.", nameof(request));
        }
        if (await dbContext.ClassGroups.AnyAsync(x =>
                x.SchoolId == schoolId &&
                x.AcademicYearId == academicYearId &&
                x.Code == code,
            cancellationToken))
        {
            throw new InvalidOperationException("A class group with this code already exists for the active academic year.");
        }

        var classGroup = new ClassGroup
        {
            SchoolId = schoolId,
            AcademicYearId = academicYearId,
            Code = code,
            Name = name,
            GradeLevel = request.GradeLevel
        };
        dbContext.ClassGroups.Add(classGroup);
        await dbContext.SaveChangesAsync(cancellationToken);
        return classGroup.Id;
    }

    public async Task<Guid> CreateSubjectAsync(SubjectRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.subject.manage", cancellationToken);
        var academicYearId = await GetActiveAcademicYearIdAsync(schoolId, cancellationToken);

        var code = NormalizeCode(request.Code);
        var name = request.Name.Trim();
        if (code.Length is 0 or > 40)
        {
            throw new ArgumentException("Subject code is required and must be at most 40 characters.", nameof(request));
        }
        if (name.Length is 0 or > 160)
        {
            throw new ArgumentException("Subject name is required and must be at most 160 characters.", nameof(request));
        }
        if (await dbContext.Subjects.AnyAsync(x =>
                x.SchoolId == schoolId &&
                x.AcademicYearId == academicYearId &&
                x.Code == code,
            cancellationToken))
        {
            throw new InvalidOperationException("A subject with this code already exists for the active academic year.");
        }

        var subject = new Subject
        {
            SchoolId = schoolId,
            AcademicYearId = academicYearId,
            Code = code,
            Name = name
        };
        dbContext.Subjects.Add(subject);
        await dbContext.SaveChangesAsync(cancellationToken);
        return subject.Id;
    }

    public async Task UpdateClassGroupAsync(Guid id, ClassGroupRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.class.manage", cancellationToken);
        var targetYear = await RequireEditableAcademicYearAsync(schoolId, cancellationToken);
        var classGroup = await dbContext.ClassGroups
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Class group was not found in the active academic year.");

        var code = NormalizeCode(request.Code);
        var name = request.Name.Trim();
        ValidateClassGroupRequest(code, name, request.GradeLevel);
        if (await dbContext.ClassGroups.AnyAsync(x =>
                x.Id != id &&
                x.SchoolId == schoolId &&
                x.AcademicYearId == targetYear.Id &&
                x.Code == code,
            cancellationToken))
        {
            throw new InvalidOperationException("A class group with this code already exists for the active academic year.");
        }

        classGroup.Code = code;
        classGroup.Name = name;
        classGroup.GradeLevel = request.GradeLevel;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateSubjectAsync(Guid id, SubjectRequest request, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.subject.manage", cancellationToken);
        var targetYear = await RequireEditableAcademicYearAsync(schoolId, cancellationToken);
        var subject = await dbContext.Subjects
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Subject was not found in the active academic year.");

        var code = NormalizeCode(request.Code);
        var name = request.Name.Trim();
        ValidateSubjectRequest(code, name);
        if (await dbContext.Subjects.AnyAsync(x =>
                x.Id != id &&
                x.SchoolId == schoolId &&
                x.AcademicYearId == targetYear.Id &&
                x.Code == code,
            cancellationToken))
        {
            throw new InvalidOperationException("A subject with this code already exists for the active academic year.");
        }

        subject.Code = code;
        subject.Name = name;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteClassGroupAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.class.manage", cancellationToken);
        var targetYear = await RequireEditableAcademicYearAsync(schoolId, cancellationToken);
        var classGroup = await dbContext.ClassGroups
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Class group was not found in the active academic year.");

        var inUse = await dbContext.StudentEnrollments.AnyAsync(x =>
                x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id && x.ClassGroupId == id,
            cancellationToken) ||
            await dbContext.TeachingAssignments.AnyAsync(x =>
                x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id && x.ClassGroupId == id,
                cancellationToken) ||
            await dbContext.TeachingSessions.AnyAsync(x =>
                x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id && x.ClassGroupId == id,
                cancellationToken);
        if (inUse)
        {
            throw new InvalidOperationException("Class group cannot be deleted because it is already in use.");
        }

        dbContext.ClassGroups.Remove(classGroup);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteSubjectAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.subject.manage", cancellationToken);
        var targetYear = await RequireEditableAcademicYearAsync(schoolId, cancellationToken);
        var subject = await dbContext.Subjects
            .SingleOrDefaultAsync(x => x.Id == id && x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id,
                cancellationToken)
            ?? throw new KeyNotFoundException("Subject was not found in the active academic year.");

        if (await dbContext.TeachingAssignments.AnyAsync(x =>
                x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id && x.SubjectId == id,
            cancellationToken))
        {
            throw new InvalidOperationException("Subject cannot be deleted because it is already assigned to a teacher.");
        }

        dbContext.Subjects.Remove(subject);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AcademicMasterCopySourceViewModel>> GetCopySourcesAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        var previousYears = await GetPreviousAcademicYearsAsync(cancellationToken);
        var result = new List<AcademicMasterCopySourceViewModel>();

        foreach (var year in previousYears)
        {
            var classGroups = await dbContext.ClassGroups
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId && x.AcademicYearId == year.Id)
                .OrderBy(x => x.GradeLevel)
                .ThenBy(x => x.Code)
                .Select(x => new ClassGroupViewModel(x.Id, x.Code, x.Name, x.GradeLevel))
                .ToListAsync(cancellationToken);
            var subjects = await dbContext.Subjects
                .AsNoTracking()
                .Where(x => x.SchoolId == schoolId && x.AcademicYearId == year.Id)
                .OrderBy(x => x.Code)
                .Select(x => new SubjectViewModel(x.Id, x.Code, x.Name))
                .ToListAsync(cancellationToken);
            result.Add(new AcademicMasterCopySourceViewModel(year.Id, classGroups, subjects));
        }

        return result;
    }

    public async Task CopyFromAcademicYearAsync(AcademicMasterCopySelection selection, CancellationToken cancellationToken = default)
    {
        var schoolId = RequireSchoolId();
        await RequirePermissionAsync("academic.class.manage", cancellationToken);
        await RequirePermissionAsync("academic.subject.manage", cancellationToken);
        var targetYear = await RequireEditableAcademicYearAsync(schoolId, cancellationToken);
        var sourceYear = await dbContext.AcademicYears
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == selection.SourceAcademicYearId && x.SchoolId == schoolId,
                cancellationToken)
            ?? throw new KeyNotFoundException("Source academic year was not found in the active school.");
        if (sourceYear.EndsOn >= targetYear.StartsOn)
        {
            throw new InvalidOperationException("Source academic year must end before the target academic year starts.");
        }
        var classGroupIds = selection.ClassGroupIds.Distinct().ToHashSet();
        var subjectIds = selection.SubjectIds.Distinct().ToHashSet();
        if (classGroupIds.Count == 0 && subjectIds.Count == 0)
        {
            throw new ArgumentException("Select at least one rombel or mata pelajaran to copy.", nameof(selection));
        }

        IDbContextTransaction? transaction = null;
        if (dbContext.Database.IsRelational())
        {
            transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var sourceClassGroups = classGroupIds.Count == 0
                ? []
                : await dbContext.ClassGroups
                    .AsNoTracking()
                    .Where(x => x.SchoolId == schoolId &&
                                x.AcademicYearId == sourceYear.Id &&
                                classGroupIds.Contains(x.Id))
                    .ToListAsync(cancellationToken);
            if (sourceClassGroups.Count != classGroupIds.Count)
            {
                throw new ArgumentException("One or more selected rombel do not belong to the source academic year.", nameof(selection));
            }

            var sourceSubjects = subjectIds.Count == 0
                ? []
                : await dbContext.Subjects
                    .AsNoTracking()
                    .Where(x => x.SchoolId == schoolId &&
                                x.AcademicYearId == sourceYear.Id &&
                                subjectIds.Contains(x.Id))
                    .ToListAsync(cancellationToken);
            if (sourceSubjects.Count != subjectIds.Count)
            {
                throw new ArgumentException("One or more selected mata pelajaran do not belong to the source academic year.", nameof(selection));
            }
            var targetClassCodes = await dbContext.ClassGroups
                .Where(x => x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id)
                .Select(x => x.Code)
                .ToHashSetAsync(cancellationToken);
            var targetSubjectCodes = await dbContext.Subjects
                .Where(x => x.SchoolId == schoolId && x.AcademicYearId == targetYear.Id)
                .Select(x => x.Code)
                .ToHashSetAsync(cancellationToken);

            foreach (var source in sourceClassGroups.Where(x => targetClassCodes.Add(x.Code)))
            {
                dbContext.ClassGroups.Add(new ClassGroup
                {
                    SchoolId = schoolId,
                    AcademicYearId = targetYear.Id,
                    Code = source.Code,
                    Name = source.Name,
                    GradeLevel = source.GradeLevel
                });
            }
            foreach (var source in sourceSubjects.Where(x => targetSubjectCodes.Add(x.Code)))
            {
                dbContext.Subjects.Add(new Subject
                {
                    SchoolId = schoolId,
                    AcademicYearId = targetYear.Id,
                    Code = source.Code,
                    Name = source.Name
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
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

    private async Task<AcademicYear> GetActiveAcademicYearAsync(Guid schoolId, CancellationToken cancellationToken)
    {
        var academicYear = await dbContext.AcademicYears
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.SchoolId == schoolId && x.Status == AcademicYearStatus.Active,
                cancellationToken);
        if (academicYear is null)
        {
            throw new InvalidOperationException("Activate an academic year before managing class groups or subjects.");
        }

        return academicYear;
    }

    private async Task<Guid> GetActiveAcademicYearIdAsync(Guid schoolId, CancellationToken cancellationToken) =>
        (await GetActiveAcademicYearAsync(schoolId, cancellationToken)).Id;

    private async Task<AcademicYear> RequireEditableAcademicYearAsync(Guid schoolId, CancellationToken cancellationToken)
    {
        var academicYear = await GetActiveAcademicYearAsync(schoolId, cancellationToken);
        var currentDate = await GetCurrentSchoolDateAsync(schoolId, cancellationToken);
        if (currentDate >= academicYear.StartsOn)
        {
            throw new InvalidOperationException("Class groups and subjects can only be edited or deleted before the academic year starts.");
        }

        return academicYear;
    }

    private async Task<DateOnly> GetCurrentSchoolDateAsync(Guid schoolId, CancellationToken cancellationToken)
    {
        var timeZoneId = await dbContext.Schools
            .AsNoTracking()
            .Where(x => x.Id == schoolId)
            .Select(x => x.TimeZoneId)
            .SingleAsync(cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);
    }

    private async Task RequirePermissionAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var allowed = await accessControl.IsAllowedAsync(permissionCode, new AccessTarget(), cancellationToken);
        if (!allowed)
        {
            throw new UnauthorizedAccessException($"The active role cannot use permission '{permissionCode}'.");
        }
    }

    private Guid RequireSchoolId() =>
        requestContext.SchoolId ?? throw new UnauthorizedAccessException("An active school context is required.");

    private static void ValidateClassGroupRequest(string code, string name, int gradeLevel)
    {
        if (code.Length is 0 or > 40)
        {
            throw new ArgumentException("Class code is required and must be at most 40 characters.");
        }
        if (name.Length is 0 or > 100)
        {
            throw new ArgumentException("Class name is required and must be at most 100 characters.");
        }
        if (gradeLevel is < 1 or > 99)
        {
            throw new ArgumentException("Grade level must be between 1 and 99.");
        }
    }

    private static void ValidateSubjectRequest(string code, string name)
    {
        if (code.Length is 0 or > 40)
        {
            throw new ArgumentException("Subject code is required and must be at most 40 characters.");
        }
        if (name.Length is 0 or > 160)
        {
            throw new ArgumentException("Subject name is required and must be at most 160 characters.");
        }
    }

    private static string NormalizeCode(string code) =>
        code.Trim().ToUpperInvariant();
}
