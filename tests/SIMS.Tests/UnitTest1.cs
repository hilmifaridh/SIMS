using System.Security;
using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Core.Identity;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Attendance;
using SIMS.Web.Modules.Schools;

namespace SIMS.Tests;

public sealed class FoundationTests
{
    [Fact]
    public async Task SchoolQueryFiltersOnlyReturnCurrentSchool()
    {
        var databaseName = Guid.NewGuid().ToString();
        var schoolA = Guid.NewGuid();
        var schoolB = Guid.NewGuid();

        await using (var db = CreateContext(databaseName, new RequestContext(schoolA)))
        {
            db.Schools.Add(new School { Id = schoolA, Name = "School A" });
            db.Students.Add(new Student
            {
                SchoolId = schoolA,
                LocalStudentNumber = "A-001",
                FullName = "Student A"
            });
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(databaseName, new RequestContext(schoolB)))
        {
            db.Schools.Add(new School { Id = schoolB, Name = "School B" });
            db.Students.Add(new Student
            {
                SchoolId = schoolB,
                LocalStudentNumber = "B-001",
                FullName = "Student B"
            });
            await db.SaveChangesAsync();
        }

        await using var schoolAContext = CreateContext(databaseName, new RequestContext(schoolA));
        Assert.Equal("Student A", await schoolAContext.Students.Select(x => x.FullName).SingleAsync());
        Assert.Equal("School A", await schoolAContext.Schools.Select(x => x.Name).SingleAsync());
    }

    [Fact]
    public async Task RoleAssignmentMustMatchPermissionAndTargetScope()
    {
        var schoolId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var academicYearId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var requestContext = new RequestContext(schoolId, userId, membershipId);
        var databaseName = Guid.NewGuid().ToString();

        await using (var db = CreateContext(databaseName, requestContext))
        {
            var user = new ApplicationUser { Id = userId, UserName = "teacher@example.test", DisplayName = "Teacher" };
            var membership = new SchoolMembership
            {
                Id = membershipId,
                SchoolId = schoolId,
                UserId = userId,
                JoinedOn = today,
                IsActive = true
            };
            var role = new RoleDefinition { Id = roleId, Code = "teacher", Name = "Teacher" };
            var permission = new PermissionDefinition { Id = permissionId, Code = "jurnal.presensi.create", Description = "Record attendance" };
            db.AddRange(
                new School { Id = schoolId, Name = "School", TimeZoneId = "UTC" },
                user,
                membership,
                role,
                permission,
                new RolePermission { RoleDefinitionId = roleId, PermissionDefinitionId = permissionId },
                new UserRoleAssignment
                {
                    SchoolId = schoolId,
                    MembershipId = membershipId,
                    RoleDefinitionId = roleId,
                    ScopeKind = DataScopeKind.ClassGroup,
                    ScopeId = classId,
                    AcademicYearId = academicYearId,
                    ValidFrom = today.AddDays(-1),
                    AssignedByUserId = userId,
                    AssignedAtUtc = DateTimeOffset.UtcNow
                });
            await db.SaveChangesAsync();
        }

        await using var accessDb = CreateContext(databaseName, requestContext);
        var access = new AccessControlService(accessDb, requestContext, TimeProvider.System);

        Assert.True(await access.IsAllowedAsync(
            "jurnal.presensi.create",
            new AccessTarget(AcademicYearId: academicYearId, ClassGroupId: classId)));
        Assert.False(await access.IsAllowedAsync(
            "jurnal.presensi.create",
            new AccessTarget(AcademicYearId: academicYearId, ClassGroupId: Guid.NewGuid())));
        Assert.False(await access.IsAllowedAsync(
            "jurnal.nilai.update",
            new AccessTarget(AcademicYearId: academicYearId, ClassGroupId: classId)));
    }

    [Fact]
    public async Task AttendanceServiceRecordsOnlyEnrolledStudentsForAssignedTeacher()
    {
        var schoolId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var academicYearId = Guid.NewGuid();
        var classGroupId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var requestContext = new RequestContext(schoolId, userId, membershipId);
        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);

        db.AddRange(
            new School { Id = schoolId, Name = "School", TimeZoneId = "UTC" },
            new ApplicationUser { Id = userId, UserName = "teacher@example.test", DisplayName = "Teacher" },
            new SchoolMembership { Id = membershipId, SchoolId = schoolId, UserId = userId, JoinedOn = today },
            new AcademicYear
            {
                Id = academicYearId,
                SchoolId = schoolId,
                Name = "2026/2027",
                StartsOn = today.AddMonths(-1),
                EndsOn = today.AddMonths(1),
                Status = AcademicYearStatus.Active
            },
            new ClassGroup { Id = classGroupId, SchoolId = schoolId, AcademicYearId = academicYearId, Code = "X-A", Name = "X-A", GradeLevel = 10 },
            new Student { Id = studentId, SchoolId = schoolId, LocalStudentNumber = "A-001", FullName = "Student A" },
            new StudentEnrollment
            {
                Id = enrollmentId,
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                ClassGroupId = classGroupId,
                StudentId = studentId,
                StartsOn = today.AddDays(-10),
                Status = EnrollmentStatus.Active
            },
            new Subject { Id = subjectId, SchoolId = schoolId, AcademicYearId = academicYearId, Code = "MATH", Name = "Mathematics" },
            new TeachingAssignment
            {
                Id = assignmentId,
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                ClassGroupId = classGroupId,
                SubjectId = subjectId,
                TeacherMembershipId = membershipId,
                StartsOn = today.AddDays(-10)
            },
            new TeachingSession
            {
                Id = sessionId,
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                ClassGroupId = classGroupId,
                TeachingAssignmentId = assignmentId,
                SessionDate = today,
                SessionNumber = 1,
                StartsAt = new TimeOnly(7, 0),
                EndsAt = new TimeOnly(8, 0)
            },
            new RoleDefinition { Id = roleId, Code = "teacher", Name = "Teacher" },
            new PermissionDefinition { Id = permissionId, Code = "jurnal.presensi.create", Description = "Record attendance" },
            new RolePermission { RoleDefinitionId = roleId, PermissionDefinitionId = permissionId },
            new UserRoleAssignment
            {
                SchoolId = schoolId,
                MembershipId = membershipId,
                RoleDefinitionId = roleId,
                ScopeKind = DataScopeKind.TeachingAssignment,
                ScopeId = assignmentId,
                AcademicYearId = academicYearId,
                ValidFrom = today.AddDays(-1),
                AssignedByUserId = userId,
                AssignedAtUtc = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        var access = new AccessControlService(db, requestContext, TimeProvider.System);
        var service = new AttendanceService(db, requestContext, access);
        await service.RecordAsync(sessionId, [new AttendanceInput(enrollmentId, AttendanceStatus.Present)]);

        var record = await db.AttendanceRecords.SingleAsync();
        Assert.Equal(studentId, record.StudentId);
        Assert.Equal(sessionId, record.TeachingSessionId);
        Assert.Equal(membershipId, record.RecordedByMembershipId);
        Assert.Single(await db.AttendanceAuditEntries.ToListAsync());

        await Assert.ThrowsAsync<ArgumentException>(() => service.RecordAsync(sessionId,
        [
            new AttendanceInput(enrollmentId, AttendanceStatus.Present),
            new AttendanceInput(enrollmentId, AttendanceStatus.Absent)
        ]));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecordAsync(
            sessionId,
            [new AttendanceInput(Guid.NewGuid(), AttendanceStatus.Present)]));

        var assignment = await db.UserRoleAssignments.SingleAsync();
        assignment.IsRevoked = true;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(
            sessionId,
            [new AttendanceInput(enrollmentId, AttendanceStatus.Absent)]));
    }

    [Fact]
    public async Task AttendanceChangesAppendAuditAndAuditCannotBeDeleted()
    {
        var schoolId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), membershipId);
        var databaseName = Guid.NewGuid().ToString();
        var record = new AttendanceRecord
        {
            SchoolId = schoolId,
            AcademicYearId = Guid.NewGuid(),
            ClassGroupId = Guid.NewGuid(),
            TeachingSessionId = Guid.NewGuid(),
            EnrollmentId = Guid.NewGuid(),
            StudentId = Guid.NewGuid(),
            Status = AttendanceStatus.Present,
            RecordedByMembershipId = membershipId,
            RecordedAtUtc = DateTimeOffset.UtcNow
        };

        await using var db = CreateContext(databaseName, requestContext);
        db.AttendanceRecords.Add(record);
        await db.SaveChangesAsync();

        record.Status = AttendanceStatus.Sick;
        await db.SaveChangesAsync();

        var audit = await db.AttendanceAuditEntries.OrderBy(x => x.OccurredAtUtc).ToListAsync();
        Assert.Equal(2, audit.Count);
        Assert.Null(audit[0].PreviousStatus);
        Assert.Equal(AttendanceStatus.Present, audit[0].NewStatus);
        Assert.Equal(AttendanceStatus.Present, audit[1].PreviousStatus);
        Assert.Equal(AttendanceStatus.Sick, audit[1].NewStatus);
        Assert.Equal(1, record.Version);

        db.AttendanceAuditEntries.Remove(audit[0]);
        await Assert.ThrowsAsync<SecurityException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task TenantMismatchCannotBeWritten()
    {
        await using var db = CreateContext(Guid.NewGuid().ToString(), new RequestContext(Guid.NewGuid()));
        db.Students.Add(new Student
        {
            SchoolId = Guid.NewGuid(),
            LocalStudentNumber = "X-001",
            FullName = "Wrong Tenant"
        });

        await Assert.ThrowsAsync<SecurityException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public void AttendanceModelHasSessionAndStudentUniquenessAndCompositeForeignKeys()
    {
        using var db = CreateContext(Guid.NewGuid().ToString(), new RequestContext(Guid.NewGuid()));
        var attendance = db.Model.FindEntityType(typeof(AttendanceRecord))!;

        Assert.Contains(attendance.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name)
                .SequenceEqual(["SchoolId", "TeachingSessionId", "StudentId"]));
        Assert.Contains(attendance.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["SchoolId", "AcademicYearId", "ClassGroupId", "TeachingSessionId"]));
        Assert.Contains(attendance.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["SchoolId", "AcademicYearId", "ClassGroupId", "StudentId", "EnrollmentId"]));
    }

    private static SimsDbContext CreateContext(string databaseName, ICurrentRequestContext requestContext)
    {
        var options = new DbContextOptionsBuilder<SimsDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        return new SimsDbContext(options, requestContext);
    }

    private sealed class RequestContext(Guid schoolId, Guid? userId = null, Guid? membershipId = null) : ICurrentRequestContext
    {
        public Guid? SchoolId { get; } = schoolId;
        public Guid? UserId { get; } = userId;
        public Guid? MembershipId { get; } = membershipId;
    }
}
