using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflineOwnerBoundaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_offline_devices_users_owner_id",
                schema: "learning",
                table: "offline_devices",
                column: "owner_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_offline_pack_grants_users_owner_id",
                schema: "learning",
                table: "offline_pack_grants",
                column: "owner_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_preferences_users_owner_id",
                schema: "learning",
                table: "preferences",
                column: "owner_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sync_heads_users_id",
                schema: "learning",
                table: "sync_heads",
                column: "id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sync_receipts_users_owner_id",
                schema: "learning",
                table: "sync_receipts",
                column: "owner_id",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_offline_devices_users_owner_id",
                schema: "learning",
                table: "offline_devices");

            migrationBuilder.DropForeignKey(
                name: "FK_offline_pack_grants_users_owner_id",
                schema: "learning",
                table: "offline_pack_grants");

            migrationBuilder.DropForeignKey(
                name: "FK_preferences_users_owner_id",
                schema: "learning",
                table: "preferences");

            migrationBuilder.DropForeignKey(
                name: "FK_sync_heads_users_id",
                schema: "learning",
                table: "sync_heads");

            migrationBuilder.DropForeignKey(
                name: "FK_sync_receipts_users_owner_id",
                schema: "learning",
                table: "sync_receipts");
        }
    }
}
