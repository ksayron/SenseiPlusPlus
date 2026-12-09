using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GitLabExternalContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_gitlab_flows_gitlab_connections_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_flows");

            migrationBuilder.DropForeignKey(
                name: "FK_gitlab_permissions_gitlab_connections_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_permissions");

            migrationBuilder.DropIndex(
                name: "IX_gitlab_flows_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_flows");

            migrationBuilder.DropPrimaryKey(
                name: "PK_gitlab_connections",
                schema: "organizations",
                table: "gitlab_connections");

            migrationBuilder.DropIndex(
                name: "IX_gitlab_connections_OrganizationId_Instance_ProviderUserId",
                schema: "organizations",
                table: "gitlab_connections");

            migrationBuilder.DropPrimaryKey(
                name: "PK_gitlab_configuration",
                schema: "organizations",
                table: "gitlab_configuration");

            migrationBuilder.AddColumn<bool>(
                name: "ContextWarningAccepted",
                schema: "organizations",
                table: "work_reports",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ExternalContext",
                schema: "organizations",
                table: "work_reports",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_repository_identities",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_permissions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_flows",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_connections",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_configuration",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "Instance",
                schema: "organizations",
                table: "gitlab_configuration",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "https://gitlab.com");

            migrationBuilder.AddPrimaryKey(
                name: "PK_gitlab_connections",
                schema: "organizations",
                table: "gitlab_connections",
                columns: new[] { "OrganizationId", "OwnerId", "InstanceId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_gitlab_configuration",
                schema: "organizations",
                table: "gitlab_configuration",
                columns: new[] { "OrganizationId", "InstanceId" });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_permissions_OrganizationId_OwnerId_InstanceId",
                schema: "organizations",
                table: "gitlab_permissions",
                columns: new[] { "OrganizationId", "OwnerId", "InstanceId" });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_flows_OrganizationId_OwnerId_InstanceId",
                schema: "organizations",
                table: "gitlab_flows",
                columns: new[] { "OrganizationId", "OwnerId", "InstanceId" });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_connections_OrganizationId_InstanceId_ProviderUserId",
                schema: "organizations",
                table: "gitlab_connections",
                columns: new[] { "OrganizationId", "InstanceId", "ProviderUserId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_gitlab_flows_gitlab_connections_OrganizationId_OwnerId_Inst~",
                schema: "organizations",
                table: "gitlab_flows",
                columns: new[] { "OrganizationId", "OwnerId", "InstanceId" },
                principalSchema: "organizations",
                principalTable: "gitlab_connections",
                principalColumns: new[] { "OrganizationId", "OwnerId", "InstanceId" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_gitlab_permissions_gitlab_connections_OrganizationId_OwnerI~",
                schema: "organizations",
                table: "gitlab_permissions",
                columns: new[] { "OrganizationId", "OwnerId", "InstanceId" },
                principalSchema: "organizations",
                principalTable: "gitlab_connections",
                principalColumns: new[] { "OrganizationId", "OwnerId", "InstanceId" },
                onDelete: ReferentialAction.Cascade);
            // Existing GitLab.com identities and protected token purposes remain intact.
            // Cached grants must be reverified after introducing the instance dimension.
            migrationBuilder.Sql("""UPDATE organizations.gitlab_permissions SET "Decision" = 'Unknown', "Error" = 'configuration_changed', "ExpiresAt" = NULL""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_gitlab_flows_gitlab_connections_OrganizationId_OwnerId_Inst~",
                schema: "organizations",
                table: "gitlab_flows");

            migrationBuilder.DropForeignKey(
                name: "FK_gitlab_permissions_gitlab_connections_OrganizationId_OwnerI~",
                schema: "organizations",
                table: "gitlab_permissions");

            migrationBuilder.DropIndex(
                name: "IX_gitlab_permissions_OrganizationId_OwnerId_InstanceId",
                schema: "organizations",
                table: "gitlab_permissions");

            migrationBuilder.DropIndex(
                name: "IX_gitlab_flows_OrganizationId_OwnerId_InstanceId",
                schema: "organizations",
                table: "gitlab_flows");

            migrationBuilder.DropPrimaryKey(
                name: "PK_gitlab_connections",
                schema: "organizations",
                table: "gitlab_connections");

            migrationBuilder.DropIndex(
                name: "IX_gitlab_connections_OrganizationId_InstanceId_ProviderUserId",
                schema: "organizations",
                table: "gitlab_connections");

            migrationBuilder.DropPrimaryKey(
                name: "PK_gitlab_configuration",
                schema: "organizations",
                table: "gitlab_configuration");

            migrationBuilder.DropColumn(
                name: "ContextWarningAccepted",
                schema: "organizations",
                table: "work_reports");

            migrationBuilder.DropColumn(
                name: "ExternalContext",
                schema: "organizations",
                table: "work_reports");

            migrationBuilder.DropColumn(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_repository_identities");

            migrationBuilder.DropColumn(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_permissions");

            migrationBuilder.DropColumn(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_flows");

            migrationBuilder.DropColumn(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_connections");

            migrationBuilder.DropColumn(
                name: "InstanceId",
                schema: "organizations",
                table: "gitlab_configuration");

            migrationBuilder.DropColumn(
                name: "Instance",
                schema: "organizations",
                table: "gitlab_configuration");

            migrationBuilder.AddPrimaryKey(
                name: "PK_gitlab_connections",
                schema: "organizations",
                table: "gitlab_connections",
                columns: new[] { "OrganizationId", "OwnerId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_gitlab_configuration",
                schema: "organizations",
                table: "gitlab_configuration",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_flows_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_flows",
                columns: new[] { "OrganizationId", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_connections_OrganizationId_Instance_ProviderUserId",
                schema: "organizations",
                table: "gitlab_connections",
                columns: new[] { "OrganizationId", "Instance", "ProviderUserId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_gitlab_flows_gitlab_connections_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_flows",
                columns: new[] { "OrganizationId", "OwnerId" },
                principalSchema: "organizations",
                principalTable: "gitlab_connections",
                principalColumns: new[] { "OrganizationId", "OwnerId" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_gitlab_permissions_gitlab_connections_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_permissions",
                columns: new[] { "OrganizationId", "OwnerId" },
                principalSchema: "organizations",
                principalTable: "gitlab_connections",
                principalColumns: new[] { "OrganizationId", "OwnerId" },
                onDelete: ReferentialAction.Cascade);
        }
    }
}
