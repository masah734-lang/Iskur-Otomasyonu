using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Iskur.Api.Migrations;

public partial class DailyEntryExit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DailyAttendance",
            columns: table => new
            {
                PlanDayId = table.Column<int>(type: "int", nullable: false),
                AssignmentId = table.Column<int>(type: "int", nullable: false),
                CheckInAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CheckOutAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DailyAttendance", x => x.PlanDayId);
                table.ForeignKey("FK_DailyAttendance_Assignments_AssignmentId", x => x.AssignmentId,
                    "Assignments", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_DailyAttendance_PlanDays_PlanDayId", x => x.PlanDayId,
                    "PlanDays", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_DailyAttendance_Punches",
                    "([CheckInAt] IS NOT NULL OR [CheckOutAt] IS NOT NULL) AND ([CheckInAt] IS NULL OR [CheckOutAt] IS NULL OR [CheckInAt] <= [CheckOutAt])");
            });

        migrationBuilder.CreateIndex("IX_DailyAttendance_AssignmentId", "DailyAttendance", "AssignmentId");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("DailyAttendance");
}
