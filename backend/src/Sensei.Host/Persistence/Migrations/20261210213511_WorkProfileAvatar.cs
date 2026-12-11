using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkProfileAvatar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "work_avatar",
                schema: "identity",
                table: "users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_work_avatar",
                schema: "identity",
                table: "users",
                sql: "work_avatar IS NULL OR (account_type = 'Work' AND work_avatar IN ('robot', 'mentor'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_users_work_avatar",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "work_avatar",
                schema: "identity",
                table: "users");
        }
    }
}
