using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SIMS.Web.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttendanceAuditNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NewNote",
                table: "AttendanceAuditEntries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviousNote",
                table: "AttendanceAuditEntries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NewNote",
                table: "AttendanceAuditEntries");

            migrationBuilder.DropColumn(
                name: "PreviousNote",
                table: "AttendanceAuditEntries");
        }
    }
}
