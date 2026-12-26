using System.Security;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Core.Identity;
using SIMS.Web.Infrastructure.Persistence;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Attendance;
using SIMS.Web.Modules.Onboarding;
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

                // Tanpa izin update, koreksi ditolak.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(
            sessionId,
            [new AttendanceInput(enrollmentId, AttendanceStatus.Sick)]));

        var updatePermissionId = Guid.NewGuid();
        db.AddRange(
            new PermissionDefinition { Id = updatePermissionId, Code = "jurnal.presensi.update", Description = "Correct attendance" },
            new RolePermission { RoleDefinitionId = roleId, PermissionDefinitionId = updatePermissionId });
        await db.SaveChangesAsync();

        await service.RecordAsync(sessionId, [new AttendanceInput(enrollmentId, AttendanceStatus.Sick, "Surat dokter")]);

        Assert.Equal(AttendanceStatus.Sick, record.Status);
        Assert.Equal(1, record.Version);
        Assert.Equal(2, await db.AttendanceAuditEntries.CountAsync());
        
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
    public async Task RoleCatalogSeederIsIdempotentAndDoesNotSeedPendingHumasRole()
    {
        await using var db = CreateContext(Guid.NewGuid().ToString(), new RequestContext(Guid.NewGuid()));

        await RoleCatalogSeeder.SeedAsync(db);
        var initialRoleCount = await db.RoleDefinitions.CountAsync();
        var initialPermissionCount = await db.PermissionDefinitions.CountAsync();
        var initialAssignmentCount = await db.RolePermissions.CountAsync();

        await RoleCatalogSeeder.SeedAsync(db);

        Assert.Equal(20, initialRoleCount);
        Assert.True(initialPermissionCount > 0);
        Assert.True(initialAssignmentCount > 0);
        Assert.Equal(initialRoleCount, await db.RoleDefinitions.CountAsync());
        Assert.Equal(initialPermissionCount, await db.PermissionDefinitions.CountAsync());
        Assert.Equal(initialAssignmentCount, await db.RolePermissions.CountAsync());
        Assert.False(await db.RoleDefinitions.AnyAsync(x => x.Code == "waka-humas"));
    }

    [Fact]
    public async Task FirstSchoolProvisioningCreatesMembershipAndScopedInitialRolesOnlyOnce()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentRequestContext, BootstrapOperationContext>();
        services.AddDbContext<SimsDbContext>(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = true;
        }).AddEntityFrameworkStores<SimsDbContext>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SimsDbContext>();
        await RoleCatalogSeeder.SeedAsync(db);

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var context = scope.ServiceProvider.GetRequiredService<ICurrentRequestContext>();
        var provisioning = new SchoolProvisioningService(db, userManager, context, TimeProvider.System);
        var request = new FirstSchoolProvisioningRequest(
            "SMA Contoh",
            "12345678",
            "WIB",
            "Admin SIMS",
            "admin@example.test",
            "SchoolAdmin123!");

        var result = await provisioning.ProvisionFirstSchoolAsync(request);
        var createdUser = await userManager.FindByEmailAsync(request.AdminEmail);

        Assert.Equal("admin@example.test", result.AdminEmail);
        Assert.NotNull(createdUser);
        Assert.True(await userManager.CheckPasswordAsync(createdUser!, request.AdminPassword));
        Assert.True(await db.Schools.IgnoreQueryFilters().AnyAsync(x => x.Id == result.SchoolId));
        Assert.Equal("Asia/Jakarta", await db.Schools.IgnoreQueryFilters()
            .Where(x => x.Id == result.SchoolId)
            .Select(x => x.TimeZoneId)
            .SingleAsync());
        Assert.True(await db.SchoolMemberships.IgnoreQueryFilters().AnyAsync(x =>
            x.SchoolId == result.SchoolId && x.UserId == result.AdminUserId));
        Assert.Equal(
            new[] { "kepala-sekolah", "operator-sekolah" },
            await db.UserRoleAssignments.IgnoreQueryFilters()
                .Where(x => x.SchoolId == result.SchoolId)
                .Join(db.RoleDefinitions, assignment => assignment.RoleDefinitionId, role => role.Id, (_, role) => role.Code)
                .OrderBy(x => x)
                .ToArrayAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioning.ProvisionFirstSchoolAsync(request));
    }

    [Fact]
    public async Task ActiveMembershipValidatorRejectsWrongSchoolAndInactiveMembership()
    {
        var schoolAId = Guid.NewGuid();
        var schoolBId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var membershipAId = Guid.NewGuid();
        var membershipBId = Guid.NewGuid();
        await using var db = CreateContext(Guid.NewGuid().ToString(), new BootstrapOperationContext());
        db.AddRange(
            new School { Id = schoolAId, Name = "School A" },
            new School { Id = schoolBId, Name = "School B" },
            new ApplicationUser { Id = userId, UserName = "user@example.test", DisplayName = "User" },
            new SchoolMembership
            {
                Id = membershipAId,
                SchoolId = schoolAId,
                UserId = userId,
                JoinedOn = DateOnly.FromDateTime(DateTime.UtcNow)
            },
            new SchoolMembership
            {
                Id = membershipBId,
                SchoolId = schoolBId,
                UserId = userId,
                JoinedOn = DateOnly.FromDateTime(DateTime.UtcNow)
            });
        await db.SaveChangesAsync();

        var validator = new ActiveSchoolMembershipValidator(db);
        Assert.True(await validator.IsValidAsync(userId, schoolAId, membershipAId));
        Assert.False(await validator.IsValidAsync(userId, schoolBId, membershipAId));
        Assert.False(await validator.IsValidAsync(Guid.NewGuid(), schoolAId, membershipAId));

        var membership = await db.SchoolMemberships.IgnoreQueryFilters().SingleAsync(x => x.Id == membershipAId);
        membership.IsActive = false;
        await db.SaveChangesAsync();

        Assert.False(await validator.IsValidAsync(userId, schoolAId, membershipAId));
    }

    [Fact]
    public async Task OnboardingServicesUpdateProfileAndKeepOnlyOneAcademicYearActive()
    {
        var schoolId = Guid.NewGuid();
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), Guid.NewGuid());
        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);
        db.Schools.Add(new School
        {
            Id = schoolId,
            Name = "Old School",
            TimeZoneId = "Asia/Jakarta"
        });
        await db.SaveChangesAsync();

        var accessControl = new AllowingAccessControl();
        var profileService = new SchoolProfileService(db, requestContext, accessControl);
        await profileService.UpdateAsync(new SchoolProfileRequest(
            "SMK Generasi Baru",
            "12345678",
            "WIB"));

        var profile = await profileService.GetAsync();
        Assert.Equal("SMK Generasi Baru", profile.Name);
        Assert.Equal("12345678", profile.Npsn);
        Assert.Equal("Asia/Jakarta", profile.TimeZoneId);

        var academicYearService = new AcademicYearService(db, requestContext, accessControl);
        var firstYearId = await academicYearService.CreateAsync(new AcademicYearRequest(
            "2026/2027",
            new DateOnly(2026, 7, 1),
            new DateOnly(2027, 6, 30)));
        var secondYearId = await academicYearService.CreateAsync(new AcademicYearRequest(
            "2027/2028",
            new DateOnly(2027, 7, 1),
            new DateOnly(2028, 6, 30)));

        await academicYearService.ActivateAsync(firstYearId);
        await academicYearService.ActivateAsync(secondYearId);

        var academicYears = await academicYearService.GetAllAsync();
        Assert.Equal(1, academicYears.Count(x => x.Status == AcademicYearStatus.Active));
        Assert.Equal(AcademicYearStatus.Closed, academicYears.Single(x => x.Id == firstYearId).Status);
        Assert.Equal(AcademicYearStatus.Active, academicYears.Single(x => x.Id == secondYearId).Status);
    }

    [Fact]
    public async Task AcademicYearEnforcesIndonesianRulesAndRejectsOverlappingPeriods()
    {
        var schoolAId = Guid.NewGuid();
        var schoolBId = Guid.NewGuid();
        var dbName = Guid.NewGuid().ToString();
        var accessControl = new AllowingAccessControl();
        var contextA = new RequestContext(schoolAId, Guid.NewGuid(), Guid.NewGuid());
        var contextB = new RequestContext(schoolBId, Guid.NewGuid(), Guid.NewGuid());

        await using (var setupDb = CreateContext(dbName, new BootstrapOperationContext()))
        {
            setupDb.AddRange(
                new School { Id = schoolAId, Name = "School A", TimeZoneId = "Asia/Jakarta" },
                new School { Id = schoolBId, Name = "School B", TimeZoneId = "Asia/Jakarta" });
            await setupDb.SaveChangesAsync();
        }

        await using var dbA = CreateContext(dbName, contextA);
        var serviceA = new AcademicYearService(dbA, contextA, accessControl);

        // Format nama harus YYYY/YYYY berurutan
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026-2027", new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30))));
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2028", new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30))));

        // Tahun tanggal harus sesuai nama periode
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2025, 7, 1), new DateOnly(2026, 6, 30))));

        // Bulan harus mengikuti kalender Indonesia (mulai Jun-Agu, selesai Mei-Jul)
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2026, 2, 1), new DateOnly(2027, 1, 31))));
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2026, 7, 1), new DateOnly(2027, 12, 10))));

        // Durasi harus realistis 300-380 hari
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2026, 8, 31), new DateOnly(2027, 5, 1))));
        await Assert.ThrowsAsync<ArgumentException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2026, 6, 1), new DateOnly(2027, 7, 31))));

        // Periode valid diterima
        await serviceA.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30)));

        // Tanggal tumpang tindih (termasuk menyinggung tanggal akhir) di sekolah yang sama ditolak
        await Assert.ThrowsAsync<InvalidOperationException>(() => serviceA.CreateAsync(new AcademicYearRequest(
            "2027/2028", new DateOnly(2027, 6, 30), new DateOnly(2028, 6, 30))));

        // Periode identik di sekolah berbeda tetap diizinkan
        await using var dbB = CreateContext(dbName, contextB);
        var serviceB = new AcademicYearService(dbB, contextB, accessControl);
        var schoolBYearId = await serviceB.CreateAsync(new AcademicYearRequest(
            "2026/2027", new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30)));
        Assert.NotEqual(Guid.Empty, schoolBYearId);
    }

    [Fact]
    public async Task AcademicMasterCreatesUniqueClassGroupsAndSubjectsForActiveYear()
    {
        var schoolId = Guid.NewGuid();
        var academicYearId = Guid.NewGuid();
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), Guid.NewGuid());
        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);
        db.AddRange(
            new School { Id = schoolId, Name = "School", TimeZoneId = "Asia/Jakarta" },
            new AcademicYear
            {
                Id = academicYearId,
                SchoolId = schoolId,
                Name = "2026/2027",
                StartsOn = new DateOnly(2026, 7, 1),
                EndsOn = new DateOnly(2027, 6, 30),
                Status = AcademicYearStatus.Active
            });
        await db.SaveChangesAsync();

        var service = new AcademicMasterService(db, requestContext, new AllowingAccessControl(), TimeProvider.System);
        var classGroupId = await service.CreateClassGroupAsync(new ClassGroupRequest("x-a", "X-A", 10));
        var subjectId = await service.CreateSubjectAsync(new SubjectRequest("mat", "Matematika"));

        Assert.True(await db.ClassGroups.AnyAsync(x => x.Id == classGroupId && x.Code == "X-A"));
        Assert.True(await db.Subjects.AnyAsync(x => x.Id == subjectId && x.Code == "MAT"));
        Assert.Single(await service.GetClassGroupsAsync());
        Assert.Single(await service.GetSubjectsAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateClassGroupAsync(new ClassGroupRequest("X-A", "Duplicate", 10)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateSubjectAsync(new SubjectRequest("MAT", "Duplicate")));
    }

    [Fact]
    public async Task AcademicMasterCanEditCopyAndDeleteBeforeYearStarts()
    {
        var schoolId = Guid.NewGuid();
        var sourceYearId = Guid.NewGuid();
        var targetYearId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var sourceClassIdUnselected = Guid.NewGuid();
        var sourceSubjectId = Guid.NewGuid();
        var sourceSubjectIdUnselected = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var targetStart = today.AddDays(30);
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), Guid.NewGuid());
        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);
        db.AddRange(
            new School { Id = schoolId, Name = "School", TimeZoneId = "UTC" },
            new AcademicYear
            {
                Id = sourceYearId,
                SchoolId = schoolId,
                Name = "2025/2026",
                StartsOn = targetStart.AddYears(-1),
                EndsOn = targetStart.AddDays(-1),
                Status = AcademicYearStatus.Closed
            },
            new AcademicYear
            {
                Id = targetYearId,
                SchoolId = schoolId,
                Name = "2026/2027",
                StartsOn = targetStart,
                EndsOn = targetStart.AddYears(1),
                Status = AcademicYearStatus.Active
            },
            new ClassGroup
            {
                Id = sourceClassId,
                SchoolId = schoolId,
                AcademicYearId = sourceYearId,
                Code = "X-B",
                Name = "X-B",
                GradeLevel = 10
            },
            new ClassGroup
            {
                Id = sourceClassIdUnselected,
                SchoolId = schoolId,
                AcademicYearId = sourceYearId,
                Code = "X-C",
                Name = "X-C",
                GradeLevel = 10
            },
            new Subject
            {
                Id = sourceSubjectId,
                SchoolId = schoolId,
                AcademicYearId = sourceYearId,
                Code = "BIO",
                Name = "Biologi"
            },
            new Subject
            {
                Id = sourceSubjectIdUnselected,
                SchoolId = schoolId,
                AcademicYearId = sourceYearId,
                Code = "FIS",
                Name = "Fisika"
            });
        await db.SaveChangesAsync();

        var service = new AcademicMasterService(db, requestContext, new AllowingAccessControl(), TimeProvider.System);
        Assert.True(await service.CanEditBeforeYearStartsAsync());
        var targetClassId = await service.CreateClassGroupAsync(new ClassGroupRequest("x-a", "X-A", 10));
        var targetSubjectId = await service.CreateSubjectAsync(new SubjectRequest("mat", "Matematika"));

        await service.UpdateClassGroupAsync(targetClassId, new ClassGroupRequest("x-a", "X-A Updated", 11));
        await service.UpdateSubjectAsync(targetSubjectId, new SubjectRequest("mat", "Matematika Updated"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CopyFromAcademicYearAsync(
            new AcademicMasterCopySelection(sourceYearId, [], [])));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CopyFromAcademicYearAsync(
            new AcademicMasterCopySelection(sourceYearId, [targetClassId], [sourceSubjectId])));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CopyFromAcademicYearAsync(
            new AcademicMasterCopySelection(sourceYearId, [sourceClassId], [targetSubjectId])));
        Assert.DoesNotContain(await service.GetClassGroupsAsync(), x => x.Code == "X-B");
        Assert.DoesNotContain(await service.GetSubjectsAsync(), x => x.Code == "BIO");

        await service.CopyFromAcademicYearAsync(new AcademicMasterCopySelection(
            sourceYearId,
            [sourceClassId, sourceClassId],
            [sourceSubjectId]));

        Assert.Contains(await service.GetClassGroupsAsync(), x => x.Code == "X-B" && x.Name == "X-B");
        Assert.Contains(await service.GetSubjectsAsync(), x => x.Code == "BIO" && x.Name == "Biologi");
        Assert.DoesNotContain(await service.GetClassGroupsAsync(), x => x.Code == "X-C");
        Assert.DoesNotContain(await service.GetSubjectsAsync(), x => x.Code == "FIS");
        await service.DeleteClassGroupAsync(targetClassId);
        await service.DeleteSubjectAsync(targetSubjectId);
        Assert.DoesNotContain(await service.GetClassGroupsAsync(), x => x.Id == targetClassId);
        Assert.DoesNotContain(await service.GetSubjectsAsync(), x => x.Id == targetSubjectId);
    }

    [Fact]
    public async Task AcademicMasterRejectsEditAndDeleteAfterYearStarts()
    {
        var schoolId = Guid.NewGuid();
        var academicYearId = Guid.NewGuid();
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), Guid.NewGuid());
        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);
        db.AddRange(
            new School { Id = schoolId, Name = "School", TimeZoneId = "UTC" },
            new AcademicYear
            {
                Id = academicYearId,
                SchoolId = schoolId,
                Name = "2026/2027",
                StartsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1),
                EndsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1),
                Status = AcademicYearStatus.Active
            });
        await db.SaveChangesAsync();

        var service = new AcademicMasterService(db, requestContext, new AllowingAccessControl(), TimeProvider.System);
        var classGroupId = await service.CreateClassGroupAsync(new ClassGroupRequest("x-a", "X-A", 10));
        var subjectId = await service.CreateSubjectAsync(new SubjectRequest("mat", "Matematika"));

        Assert.False(await service.CanEditBeforeYearStartsAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateClassGroupAsync(classGroupId, new ClassGroupRequest("x-a", "Changed", 10)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.DeleteSubjectAsync(subjectId));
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

    [Fact]
    public async Task StudentEnrollmentTracksClassTransfersAndRejectsConflicts()
    {
        var schoolId = Guid.NewGuid();
        var academicYearId = Guid.NewGuid();
        var classAId = Guid.NewGuid();
        var classBId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var teacherMembershipId = Guid.NewGuid();
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), teacherMembershipId);

        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);
        db.AddRange(
            new School { Id = schoolId, Name = "SMAN Contoh", TimeZoneId = "Asia/Jakarta" },
            new AcademicYear
            {
                Id = academicYearId,
                SchoolId = schoolId,
                Name = "2026/2027",
                StartsOn = new DateOnly(2026, 7, 1),
                EndsOn = new DateOnly(2027, 6, 30),
                Status = AcademicYearStatus.Active
            },
            new ClassGroup { Id = classAId, SchoolId = schoolId, AcademicYearId = academicYearId, Code = "X-A", Name = "X-A", GradeLevel = 10 },
            new ClassGroup { Id = classBId, SchoolId = schoolId, AcademicYearId = academicYearId, Code = "X-B", Name = "X-B", GradeLevel = 10 },
            new Subject { Id = subjectId, SchoolId = schoolId, AcademicYearId = academicYearId, Code = "MAT", Name = "Matematika" },
            new TeachingAssignment
            {
                Id = assignmentId,
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                ClassGroupId = classAId,
                SubjectId = subjectId,
                TeacherMembershipId = teacherMembershipId,
                StartsOn = new DateOnly(2026, 7, 1)
            },
            new TeachingSession
            {
                Id = sessionId,
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                ClassGroupId = classAId,
                TeachingAssignmentId = assignmentId,
                SessionDate = new DateOnly(2026, 8, 10),
                SessionNumber = 1,
                StartsAt = new TimeOnly(7, 30),
                EndsAt = new TimeOnly(9, 0)
            });
        await db.SaveChangesAsync();

        var service = new StudentEnrollmentService(db, requestContext, new AllowingAccessControl(), TimeProvider.System);

        // Validasi format NISN (harus 10 digit jika diisi)
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateStudentAsync(
            new StudentRequest("2026001", "12345", "Ahmad", null)));

        // Tambah siswa sekaligus ditempatkan ke X-A
        var studentId = await service.CreateStudentAsync(
            new StudentRequest("nis-001", "0123456789", "Ahmad Fauzan", new DateOnly(2010, 5, 14)),
            classAId,
            new DateOnly(2026, 7, 15));

        // NIS dan NISN unik per sekolah
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateStudentAsync(
            new StudentRequest("NIS-001", null, "Duplikat NIS", null)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateStudentAsync(
            new StudentRequest("NIS-002", "0123456789", "Duplikat NISN", null)));

        // Tidak boleh punya dua enrollment aktif sekaligus
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EnrollAsync(
            new EnrollStudentRequest(studentId, classBId, new DateOnly(2026, 8, 1))));

        // Catat presensi di X-A pada 10 Ags 2026
        var firstEnrollment = await db.StudentEnrollments.SingleAsync(x => x.StudentId == studentId && x.Status == EnrollmentStatus.Active);
        db.AttendanceRecords.Add(new AttendanceRecord
        {
            SchoolId = schoolId,
            AcademicYearId = academicYearId,
            ClassGroupId = classAId,
            TeachingSessionId = sessionId,
            EnrollmentId = firstEnrollment.Id,
            StudentId = studentId,
            Status = AttendanceStatus.Present,
            RecordedByMembershipId = teacherMembershipId,
            RecordedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        // Pindah rombel pada tanggal yang sudah memiliki presensi (10 Ags) ditolak
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.TransferAsync(
            firstEnrollment.Id,
            new TransferEnrollmentRequest(classBId, new DateOnly(2026, 8, 10))));

        // Pindah rombel pada 11 Ags berhasil dan menjaga riwayat X-A berakhir 10 Ags
        var secondEnrollmentId = await service.TransferAsync(
            firstEnrollment.Id,
            new TransferEnrollmentRequest(classBId, new DateOnly(2026, 8, 11)));

        var students = await service.GetStudentsAsync();
        var studentVm = Assert.Single(students);
        Assert.Equal("NIS-001", studentVm.LocalStudentNumber);
        Assert.NotNull(studentVm.ActiveEnrollment);
        Assert.Equal(secondEnrollmentId, studentVm.ActiveEnrollment!.Id);
        Assert.Equal("X-B", studentVm.ActiveEnrollment.ClassGroupCode);
        Assert.Equal(2, studentVm.EnrollmentHistory.Count);

        var oldHistory = studentVm.EnrollmentHistory.Single(x => x.Id == firstEnrollment.Id);
        Assert.Equal(EnrollmentStatus.Transferred, oldHistory.Status);
        Assert.Equal(new DateOnly(2026, 8, 10), oldHistory.EndsOn);

        // Akhiri enrollment aktif sebagai Withdrawn, lalu cek tidak boleh enroll ulang pada tanggal yang bentrok
        await service.CloseEnrollmentAsync(
            secondEnrollmentId,
            new CloseEnrollmentRequest(EnrollmentStatus.Withdrawn, new DateOnly(2026, 9, 1)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EnrollAsync(
            new EnrollStudentRequest(studentId, classAId, new DateOnly(2026, 9, 1))));

        // Role baca-saja boleh GetStudentsAsync tetapi ditolak saat CreateStudentAsync
        var readOnlyService = new StudentEnrollmentService(db, requestContext, new ReadOnlyStudentAccessControl(), TimeProvider.System);
        Assert.Single(await readOnlyService.GetStudentsAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => readOnlyService.CreateStudentAsync(
            new StudentRequest("NIS-003", null, "Unauthorized", null)));
    }

    [Fact]
    public async Task StudentExcelTemplateAndImportValidateBeforeCommit()
    {
        var schoolId = Guid.NewGuid();
        var academicYearId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var requestContext = new RequestContext(schoolId, Guid.NewGuid(), Guid.NewGuid());

        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);
        db.AddRange(
            new School { Id = schoolId, Name = "SMAN Excel", TimeZoneId = "Asia/Jakarta" },
            new AcademicYear
            {
                Id = academicYearId,
                SchoolId = schoolId,
                Name = "2026/2027",
                StartsOn = new DateOnly(2026, 7, 1),
                EndsOn = new DateOnly(2027, 6, 30),
                Status = AcademicYearStatus.Active
            },
            new ClassGroup
            {
                Id = classId,
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                Code = "X-A",
                Name = "X-A",
                GradeLevel = 10
            });
        await db.SaveChangesAsync();

        var service = new StudentEnrollmentService(db, requestContext, new AllowingAccessControl(), TimeProvider.System);

        // 1. Download template dan verifikasi isi sheet serta daftar kode rombel aktif
        var templateBytes = await service.BuildImportTemplateAsync();
        Assert.NotEmpty(templateBytes);
        using (var checkStream = new MemoryStream(templateBytes))
        using (var wb = new XLWorkbook(checkStream))
        {
            Assert.True(wb.Worksheets.TryGetWorksheet("Data Siswa", out var dataSheet));
            Assert.True(wb.Worksheets.TryGetWorksheet("Panduan & Rombel", out var guideSheet));
            Assert.Equal("NIS*", dataSheet.Cell(1, 1).GetString());
            Assert.Equal("X-A", guideSheet.Cell(16, 1).GetString());
        }

        // 2. Uji workbook dengan error baris -> semua commit dibatalkan (0 tersimpan)
        using (var invalidStream = new MemoryStream())
        {
            using (var wb = new XLWorkbook(new MemoryStream(templateBytes)))
            {
                var sheet = wb.Worksheet("Data Siswa");
                // Baris 2 valid
                sheet.Cell(2, 1).Value = "2026001";
                sheet.Cell(2, 2).Value = "'0123456789";
                sheet.Cell(2, 3).Value = "Budi Santoso";
                // Baris 3 NIS duplikat + NISN invalid + rombel tidak ditemukan
                sheet.Cell(3, 1).Value = "2026001";
                sheet.Cell(3, 2).Value = "123";
                sheet.Cell(3, 3).Value = "Siti Aminah";
                sheet.Cell(3, 5).Value = "XI-Z";
                wb.SaveAs(invalidStream);
            }

            invalidStream.Position = 0;
            var invalidResult = await service.ImportFromExcelAsync(invalidStream);
            Assert.False(invalidResult.Succeeded);
            Assert.Equal(2, invalidResult.TotalRows);
            Assert.Equal(0, invalidResult.ImportedCount);
            Assert.Single(invalidResult.Errors);
            Assert.Equal(3, invalidResult.Errors[0].RowNumber);
            Assert.Empty(await service.GetStudentsAsync());
        }

        // 3. Uji workbook valid dari template -> semua siswa + enrollment tersimpan atomik
        using (var validStream = new MemoryStream())
        {
            using (var wb = new XLWorkbook(new MemoryStream(templateBytes)))
            {
                var sheet = wb.Worksheet("Data Siswa");
                sheet.Cell(2, 1).Value = "2026001";
                sheet.Cell(2, 2).Value = "'0123456789";
                sheet.Cell(2, 3).Value = "Budi Santoso";
                sheet.Cell(2, 4).Value = "14/05/2010";
                sheet.Cell(2, 5).Value = "x-a";
                sheet.Cell(2, 6).Value = new DateTime(2026, 7, 15);

                sheet.Cell(3, 1).Value = "2026002";
                sheet.Cell(3, 3).Value = "Siti Aminah";
                wb.SaveAs(validStream);
            }

            validStream.Position = 0;
            var validResult = await service.ImportFromExcelAsync(validStream);
            Assert.True(validResult.Succeeded);
            Assert.Equal(2, validResult.TotalRows);
            Assert.Equal(2, validResult.ImportedCount);
            Assert.Equal(1, validResult.EnrolledCount);
            Assert.Empty(validResult.Errors);
        }

        var students = await service.GetStudentsAsync();
        Assert.Equal(2, students.Count);
        var budi = students.Single(x => x.LocalStudentNumber == "2026001");
        Assert.Equal("0123456789", budi.Nisn);
        Assert.Equal(new DateOnly(2010, 5, 14), budi.BirthDate);
        Assert.NotNull(budi.ActiveEnrollment);
        Assert.Equal("X-A", budi.ActiveEnrollment!.ClassGroupCode);
        Assert.Equal(new DateOnly(2026, 7, 15), budi.ActiveEnrollment.StartsOn);

        var siti = students.Single(x => x.LocalStudentNumber == "2026002");
        Assert.Null(siti.ActiveEnrollment);
    }

    private static SimsDbContext CreateContext(string databaseName, ICurrentRequestContext requestContext)
    {
        var options = new DbContextOptionsBuilder<SimsDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        return new SimsDbContext(options, requestContext);
    }

    private sealed class AllowingAccessControl : IAccessControlService
    {
        public Task<bool> IsAllowedAsync(
            string permissionCode,
            AccessTarget target,
            CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class ReadOnlyStudentAccessControl : IAccessControlService
    {
        public Task<bool> IsAllowedAsync(
            string permissionCode,
            AccessTarget target,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(permissionCode == "academic.student.read");
    }
    [Fact]

    public async Task GuruMapelWithSchoolScopeCanOnlyAccessOwnTeachingAssignment()
    {
        var schoolId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var ownAssignmentId = Guid.NewGuid();
        var otherAssignmentId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var requestContext = new RequestContext(schoolId, userId, membershipId);
        await using var db = CreateContext(Guid.NewGuid().ToString(), requestContext);

        TeachingAssignment Assignment(Guid id, Guid teacherId) => new()
        {
            Id = id,
            SchoolId = schoolId,
            AcademicYearId = Guid.NewGuid(),
            ClassGroupId = Guid.NewGuid(),
            SubjectId = Guid.NewGuid(),
            TeacherMembershipId = teacherId,
            StartsOn = today.AddDays(-10)
        };

        db.AddRange(
            new School { Id = schoolId, Name = "School", TimeZoneId = "UTC" },
            new ApplicationUser { Id = userId, UserName = "guru.a@example.test", DisplayName = "Guru A" },
            new SchoolMembership { Id = membershipId, SchoolId = schoolId, UserId = userId, JoinedOn = today, IsActive = true },
            new RoleDefinition { Id = roleId, Code = "guru-mapel", Name = "Guru Mapel" },
            new PermissionDefinition { Id = permissionId, Code = "jurnal.presensi.create", Description = "Record attendance" },
            new RolePermission { RoleDefinitionId = roleId, PermissionDefinitionId = permissionId },
            Assignment(ownAssignmentId, membershipId),
            Assignment(otherAssignmentId, Guid.NewGuid()),
            new UserRoleAssignment
            {
                SchoolId = schoolId,
                MembershipId = membershipId,
                RoleDefinitionId = roleId,
                ScopeKind = DataScopeKind.School,
                ValidFrom = today.AddDays(-1),
                AssignedByUserId = userId,
                AssignedAtUtc = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        var access = new AccessControlService(db, requestContext, TimeProvider.System);

        Assert.True(await access.IsAllowedAsync(
            "jurnal.presensi.create", new AccessTarget(TeachingAssignmentId: ownAssignmentId)));
        Assert.False(await access.IsAllowedAsync(
            "jurnal.presensi.create", new AccessTarget(TeachingAssignmentId: otherAssignmentId)));
        Assert.False(await access.IsAllowedAsync("jurnal.presensi.create", new AccessTarget()));
    }
    
    private sealed class RequestContext(Guid schoolId, Guid? userId = null, Guid? membershipId = null) : ICurrentRequestContext
    {
        public Guid? SchoolId { get; } = schoolId;
        public Guid? UserId { get; } = userId;
        public Guid? MembershipId { get; } = membershipId;
        public bool IsTrustedSystemOperation => false;
    }
}
