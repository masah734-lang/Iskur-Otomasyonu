using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Iskur.Api.Migrations;

public partial class AccountAndLeadership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("MustChangePassword", "AspNetUsers", "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>("TemporaryPasswordConsumed", "AspNetUsers", "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<DateTimeOffset>("TemporaryPasswordExpiresAt", "AspNetUsers", "datetimeoffset", nullable: true);
        migrationBuilder.AddColumn<string>("PlanningNote", "AspNetUsers", "nvarchar(1000)", maxLength: 1000, nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>("PlanningNoteUpdatedAt", "AspNetUsers", "datetimeoffset", nullable: true);
        migrationBuilder.Sql("""
            IF NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE NormalizedName = N'DEPARTMENTDEPUTYHEAD')
                INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
                VALUES (N'iskur-department-deputy-head', N'DepartmentDeputyHead', N'DEPARTMENTDEPUTYHEAD', NEWID());
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM AspNetUserRoles WHERE RoleId = N'iskur-department-deputy-head';
            DELETE FROM AspNetRoleClaims WHERE RoleId = N'iskur-department-deputy-head';
            DELETE FROM AspNetRoles WHERE Id = N'iskur-department-deputy-head';
            """);
        migrationBuilder.DropColumn("MustChangePassword", "AspNetUsers");
        migrationBuilder.DropColumn("TemporaryPasswordConsumed", "AspNetUsers");
        migrationBuilder.DropColumn("TemporaryPasswordExpiresAt", "AspNetUsers");
        migrationBuilder.DropColumn("PlanningNote", "AspNetUsers");
        migrationBuilder.DropColumn("PlanningNoteUpdatedAt", "AspNetUsers");
    }
}
