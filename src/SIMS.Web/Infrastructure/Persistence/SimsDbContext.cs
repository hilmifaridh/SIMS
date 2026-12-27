using System.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SIMS.Web.Core;
using SIMS.Web.Core.Authorization;
using SIMS.Web.Core.Identity;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Attendance;
using SIMS.Web.Modules.Schools;

namespace SIMS.Web.Infrastructure.Persistence;

public sealed partial class SimsDbContext(
    DbContextOptions<SimsDbContext> options,
    ICurrentRequestContext requestContext)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<School> Schools => Set<School>();
    public DbSet<SchoolMembership> SchoolMemberships => Set<SchoolMembership>();
    public DbSet<LoginChallenge> LoginChallenges => Set<LoginChallenge>();
    public DbSet<RoleDefinition> RoleDefinitions => Set<RoleDefinition>();
    public DbSet<PermissionDefinition> PermissionDefinitions => Set<PermissionDefinition>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRoleAssignment> UserRoleAssignments => Set<UserRoleAssignment>();
    public DbSet<UserRoleStudentScope> UserRoleStudentScopes => Set<UserRoleStudentScope>();
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<ClassGroup> ClassGroups => Set<ClassGroup>();
    public DbSet<StudentEnrollment> StudentEnrollments => Set<StudentEnrollment>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<TeachingAssignment> TeachingAssignments => Set<TeachingAssignment>();
    public DbSet<TeachingSession> TeachingSessions => Set<TeachingSession>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<AttendanceAuditEntry> AttendanceAuditEntries => Set<AttendanceAuditEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        ConfigureSchools(builder);
        ConfigureAccess(builder);
        ConfigureAcademics(builder);
        ConfigureAttendance(builder);
        ConfigureScheduling(builder);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareAttendanceAudit();
        ValidateSchoolBoundary();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        PrepareAttendanceAudit();
        ValidateSchoolBoundary();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ConfigureSchools(ModelBuilder builder)
    {
        builder.Entity<School>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Npsn).HasMaxLength(20);
            entity.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            entity.HasIndex(x => x.Npsn).IsUnique().HasFilter("\"Npsn\" IS NOT NULL");
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.Id == requestContext.SchoolId);
        });

        builder.Entity<ApplicationUser>()
            .Property(x => x.DisplayName).HasMaxLength(200).IsRequired();

        builder.Entity<SchoolMembership>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasIndex(x => new { x.SchoolId, x.UserId }).IsUnique();
            entity.Property(x => x.EmployeeNumber).HasMaxLength(40);
            entity.HasOne(x => x.School).WithMany().HasForeignKey(x => x.SchoolId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<LoginChallenge>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
            entity.HasOne(x => x.User).WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private void ConfigureAccess(ModelBuilder builder)
    {
        builder.Entity<RoleDefinition>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<PermissionDefinition>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(300).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(x => new { x.RoleDefinitionId, x.PermissionDefinitionId });
            entity.HasOne(x => x.RoleDefinition).WithMany(x => x.RolePermissions)
                .HasForeignKey(x => x.RoleDefinitionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.PermissionDefinition).WithMany()
                .HasForeignKey(x => x.PermissionDefinitionId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<UserRoleAssignment>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.Property(x => x.ScopeKind).HasConversion<string>().HasMaxLength(40);
            entity.HasOne(x => x.Membership).WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.MembershipId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.RoleDefinition).WithMany()
                .HasForeignKey(x => x.RoleDefinitionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<UserRoleStudentScope>(entity =>
        {
            entity.HasKey(x => new { x.RoleAssignmentId, x.StudentId, x.AcademicYearId });
            entity.HasOne(x => x.RoleAssignment).WithMany(x => x.StudentScopes)
                .HasForeignKey(x => new { x.SchoolId, x.RoleAssignmentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Student>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.StudentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AcademicYear>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });
    }

    private void ConfigureAcademics(ModelBuilder builder)
    {
        builder.Entity<AcademicYear>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.Property(x => x.Name).HasMaxLength(30).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.ToTable(t => t.HasCheckConstraint("CK_AcademicYear_DateRange", "\"StartsOn\" <= \"EndsOn\""));
            entity.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique();
            entity.HasIndex(x => x.SchoolId).IsUnique().HasFilter("\"Status\" = 'Active'");
            entity.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<Student>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.Property(x => x.LocalStudentNumber).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Nisn).HasMaxLength(20);
            entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => new { x.SchoolId, x.LocalStudentNumber }).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.Nisn }).IsUnique().HasFilter("\"Nisn\" IS NOT NULL");
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<ClassGroup>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.AcademicYearId, x.Id });
            entity.Property(x => x.Code).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.Code }).IsUnique();
            entity.HasOne<AcademicYear>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<StudentEnrollment>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.StudentId, x.Id });
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.ToTable(t => t.HasCheckConstraint("CK_Enrollment_DateRange", "\"EndsOn\" IS NULL OR \"StartsOn\" <= \"EndsOn\""));
            entity.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.StudentId })
                .IsUnique().HasFilter("\"Status\" = 'Active'");
            entity.HasOne<Student>().WithMany().HasForeignKey(x => new { x.SchoolId, x.StudentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ClassGroup>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<Subject>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.AcademicYearId, x.Id });
            entity.Property(x => x.Code).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.Code }).IsUnique();
            entity.HasOne<AcademicYear>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<TeachingAssignment>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.Id });
            entity.ToTable(t => t.HasCheckConstraint("CK_TeachingAssignment_DateRange", "\"EndsOn\" IS NULL OR \"StartsOn\" <= \"EndsOn\""));
            entity.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.SubjectId, x.TeacherMembershipId }).IsUnique();
            entity.HasOne<AcademicYear>().WithMany().HasForeignKey(x => new { x.SchoolId, x.AcademicYearId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ClassGroup>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Subject>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.SubjectId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMembership>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.TeacherMembershipId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });
    }

    private void ConfigureAttendance(ModelBuilder builder)
    {
        builder.Entity<TeachingSession>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.Id });
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.ToTable(t => t.HasCheckConstraint("CK_TeachingSession_TimeRange", "\"StartsAt\" < \"EndsAt\""));
            entity.HasIndex(x => new { x.SchoolId, x.TeachingAssignmentId, x.SessionDate, x.SessionNumber }).IsUnique();
            entity.HasOne<TeachingAssignment>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.TeachingAssignmentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<AttendanceRecord>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.SchoolId, x.TeachingSessionId, x.StudentId }).IsUnique();
            entity.HasOne<TeachingSession>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.TeachingSessionId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<StudentEnrollment>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.StudentId, x.EnrollmentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.StudentId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMembership>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.RecordedByMembershipId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<AttendanceAuditEntry>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Action).HasMaxLength(40).IsRequired();
            entity.Property(x => x.PreviousStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.NewStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.PreviousNote).HasMaxLength(500);
            entity.Property(x => x.NewNote).HasMaxLength(500);
            entity.HasIndex(x => new { x.SchoolId, x.AttendanceRecordId, x.OccurredAtUtc });
            entity.HasOne<AttendanceRecord>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AttendanceRecordId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMembership>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.ActorMembershipId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });
    }

    private void PrepareAttendanceAudit()
    {
        if (ChangeTracker.Entries<AttendanceAuditEntry>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new SecurityException("Attendance audit entries are append-only.");
        }

        var changes = ChangeTracker.Entries<AttendanceRecord>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToArray();
        if (changes.Length == 0)
        {
            return;
        }

        if (requestContext.MembershipId is not Guid actorId)
        {
            throw new SecurityException("An active school membership is required to change attendance.");
        }

        foreach (var entry in changes)
        {
            if (entry.State == EntityState.Deleted)
            {
                throw new SecurityException("Attendance records cannot be deleted; record a correction instead.");
            }

            if (entry.State == EntityState.Added)
            {
                entry.Entity.RecordedByMembershipId = actorId;
                entry.Entity.RecordedAtUtc = DateTimeOffset.UtcNow;
            }
            else
            {
                var allowedChanges = new HashSet<string>(StringComparer.Ordinal)
                {
                    nameof(AttendanceRecord.Status),
                    nameof(AttendanceRecord.Note),
                    nameof(AttendanceRecord.Version)
                };
                if (entry.Properties.Any(x => x.IsModified && !allowedChanges.Contains(x.Metadata.Name)))
                {
                    throw new SecurityException("Attendance identity fields cannot be changed.");
                }
            }

            var oldStatus = entry.State == EntityState.Added
                ? (AttendanceStatus?)null
                : entry.Property(x => x.Status).OriginalValue;
            var oldNote = entry.State == EntityState.Added
                ? null
                : entry.Property(x => x.Note).OriginalValue;
            if (entry.State == EntityState.Modified &&
                oldStatus == entry.Entity.Status &&
                oldNote == entry.Entity.Note)
            {
                throw new SecurityException("Attendance updates must change status or note.");
            }

            var statusChanged = oldStatus != entry.Entity.Status;
            AttendanceAuditEntries.Add(new AttendanceAuditEntry
            {
                SchoolId = entry.Entity.SchoolId,
                AttendanceRecordId = entry.Entity.Id,
                TeachingSessionId = entry.Entity.TeachingSessionId,
                StudentId = entry.Entity.StudentId,
                PreviousStatus = oldStatus,
                NewStatus = entry.Entity.Status,
                PreviousNote = oldNote,
                NewNote = entry.Entity.Note,
                Action = entry.State == EntityState.Added ? "Recorded" : statusChanged ? "Corrected" : "NoteUpdated",
                ActorMembershipId = actorId,
                OccurredAtUtc = DateTimeOffset.UtcNow
            });
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.Version++;
            }
        }
    }

    private void ValidateSchoolBoundary()
    {
        if (requestContext.IsTrustedSystemOperation)
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries().Where(x =>
                 x.Entity is ISchoolOwned && (x.State is EntityState.Added or EntityState.Modified)))
        {
            var schoolOwned = (ISchoolOwned)entry.Entity;
            if (requestContext.SchoolId != schoolOwned.SchoolId)
            {
                throw new SecurityException("The active school does not match the record being changed.");
            }
        }
    }
}