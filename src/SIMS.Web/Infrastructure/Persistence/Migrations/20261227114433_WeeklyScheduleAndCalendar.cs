using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SIMS.Web.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WeeklyScheduleAndCalendar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CalendarEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CalendarEvents", x => x.Id);
                    table.CheckConstraint("CK_CalendarEvent_DateRange", "\"StartsOn\" <= \"EndsOn\"");
                    table.ForeignKey(
                        name: "FK_CalendarEvents_AcademicYears_SchoolId_AcademicYearId",
                        columns: x => new { x.SchoolId, x.AcademicYearId },
                        principalTable: "AcademicYears",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WeeklySchedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassGroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeachingAssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SessionNumber = table.Column<int>(type: "integer", nullable: false),
                    StartsAt = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    EndsAt = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklySchedules", x => x.Id);
                    table.CheckConstraint("CK_WeeklySchedule_TimeRange", "\"StartsAt\" < \"EndsAt\"");
                    table.ForeignKey(
                        name: "FK_WeeklySchedules_TeachingAssignments_SchoolId_AcademicYearId~",
                        columns: x => new { x.SchoolId, x.AcademicYearId, x.ClassGroupId, x.TeachingAssignmentId },
                        principalTable: "TeachingAssignments",
                        principalColumns: new[] { "SchoolId", "AcademicYearId", "ClassGroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvents_SchoolId_AcademicYearId_StartsOn",
                table: "CalendarEvents",
                columns: new[] { "SchoolId", "AcademicYearId", "StartsOn" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklySchedules_SchoolId_AcademicYearId_ClassGroupId_Teachi~",
                table: "WeeklySchedules",
                columns: new[] { "SchoolId", "AcademicYearId", "ClassGroupId", "TeachingAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklySchedules_SchoolId_ClassGroupId_Day_SessionNumber",
                table: "WeeklySchedules",
                columns: new[] { "SchoolId", "ClassGroupId", "Day", "SessionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CalendarEvents");

            migrationBuilder.DropTable(
                name: "WeeklySchedules");
        }
    }
}
