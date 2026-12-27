using Microsoft.EntityFrameworkCore;
using SIMS.Web.Modules.Academics;
using SIMS.Web.Modules.Scheduling;

namespace SIMS.Web.Infrastructure.Persistence;

public sealed partial class SimsDbContext
{
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<WeeklySchedule> WeeklySchedules => Set<WeeklySchedule>();

    private void ConfigureScheduling(ModelBuilder builder)
    {
        builder.Entity<CalendarEvent>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            entity.ToTable(t => t.HasCheckConstraint("CK_CalendarEvent_DateRange", "\"StartsOn\" <= \"EndsOn\""));
            entity.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.StartsOn });
            entity.HasOne<AcademicYear>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });

        builder.Entity<WeeklySchedule>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Day).HasConversion<string>().HasMaxLength(10);
            entity.ToTable(t => t.HasCheckConstraint("CK_WeeklySchedule_TimeRange", "\"StartsAt\" < \"EndsAt\""));
            entity.HasIndex(x => new { x.SchoolId, x.ClassGroupId, x.Day, x.SessionNumber }).IsUnique();
            entity.HasOne<TeachingAssignment>().WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.TeachingAssignmentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.Id })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(x => requestContext.SchoolId != null && x.SchoolId == requestContext.SchoolId);
        });
    }
}
