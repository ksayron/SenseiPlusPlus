using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OnboardingOwnershipConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_work_invitations_OwnerId",
                schema: "onboarding",
                table: "work_invitations",
                column: "OwnerId");

            migrationBuilder.AddForeignKey(
                name: "FK_personal_workspace_moves_users_PrivateOwnerId",
                schema: "onboarding",
                table: "personal_workspace_moves",
                column: "PrivateOwnerId",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_personal_workspace_moves_users_WorkOwnerId",
                schema: "onboarding",
                table: "personal_workspace_moves",
                column: "WorkOwnerId",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_work_invitations_users_OwnerId",
                schema: "onboarding",
                table: "work_invitations",
                column: "OwnerId",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_personal_workspace_moves_users_PrivateOwnerId",
                schema: "onboarding",
                table: "personal_workspace_moves");

            migrationBuilder.DropForeignKey(
                name: "FK_personal_workspace_moves_users_WorkOwnerId",
                schema: "onboarding",
                table: "personal_workspace_moves");

            migrationBuilder.DropForeignKey(
                name: "FK_work_invitations_users_OwnerId",
                schema: "onboarding",
                table: "work_invitations");

            migrationBuilder.DropIndex(
                name: "IX_work_invitations_OwnerId",
                schema: "onboarding",
                table: "work_invitations");
        }
    }
}
