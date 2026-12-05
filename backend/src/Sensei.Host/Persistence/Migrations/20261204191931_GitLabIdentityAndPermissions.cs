using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GitLabIdentityAndPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gitlab_configuration",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    ClientId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ProtectedSecret = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gitlab_configuration", x => x.OrganizationId);
                    table.ForeignKey(
                        name: "FK_gitlab_configuration_companies_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gitlab_connections",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Instance = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ProviderUserId = table.Column<long>(type: "bigint", nullable: true),
                    Username = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CorporateEmailMatched = table.Column<bool>(type: "boolean", nullable: false),
                    ProtectedTokens = table.Column<string>(type: "text", nullable: false),
                    TokenExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConnectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gitlab_connections", x => new { x.OrganizationId, x.OwnerId });
                    table.ForeignKey(
                        name: "FK_gitlab_connections_companies_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_gitlab_connections_users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gitlab_repository_identities",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderProjectId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gitlab_repository_identities", x => new { x.OrganizationId, x.RepositoryId });
                    table.ForeignKey(
                        name: "FK_gitlab_repository_identities_repositories_OrganizationId_Re~",
                        columns: x => new { x.OrganizationId, x.RepositoryId },
                        principalSchema: "organizations",
                        principalTable: "repositories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gitlab_flows",
                schema: "organizations",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectionVersion = table.Column<int>(type: "integer", nullable: false),
                    ConfigurationVersion = table.Column<int>(type: "integer", nullable: false),
                    SecurityStamp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    BindingHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProtectedVerifier = table.Column<string>(type: "text", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gitlab_flows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_gitlab_flows_gitlab_connections_OrganizationId_OwnerId",
                        columns: x => new { x.OrganizationId, x.OwnerId },
                        principalSchema: "organizations",
                        principalTable: "gitlab_connections",
                        principalColumns: new[] { "OrganizationId", "OwnerId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gitlab_permissions",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectionVersion = table.Column<int>(type: "integer", nullable: false),
                    ConfigurationVersion = table.Column<int>(type: "integer", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Error = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gitlab_permissions", x => new { x.OrganizationId, x.OwnerId, x.RepositoryId });
                    table.ForeignKey(
                        name: "FK_gitlab_permissions_gitlab_connections_OrganizationId_OwnerId",
                        columns: x => new { x.OrganizationId, x.OwnerId },
                        principalSchema: "organizations",
                        principalTable: "gitlab_connections",
                        principalColumns: new[] { "OrganizationId", "OwnerId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_gitlab_permissions_repositories_OrganizationId_RepositoryId",
                        columns: x => new { x.OrganizationId, x.RepositoryId },
                        principalSchema: "organizations",
                        principalTable: "repositories",
                        principalColumns: new[] { "organization_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_connections_OrganizationId_Instance_ProviderUserId",
                schema: "organizations",
                table: "gitlab_connections",
                columns: new[] { "OrganizationId", "Instance", "ProviderUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_connections_OwnerId",
                schema: "organizations",
                table: "gitlab_connections",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_flows_ExpiresAt",
                schema: "organizations",
                table: "gitlab_flows",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_flows_OrganizationId_OwnerId",
                schema: "organizations",
                table: "gitlab_flows",
                columns: new[] { "OrganizationId", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_gitlab_permissions_OrganizationId_RepositoryId",
                schema: "organizations",
                table: "gitlab_permissions",
                columns: new[] { "OrganizationId", "RepositoryId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gitlab_configuration",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "gitlab_flows",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "gitlab_permissions",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "gitlab_repository_identities",
                schema: "organizations");

            migrationBuilder.DropTable(
                name: "gitlab_connections",
                schema: "organizations");
        }
    }
}
