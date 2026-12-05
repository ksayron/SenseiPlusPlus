using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sensei.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyModelConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "model_connections",
                schema: "organizations",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    Model = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ProtectedKey = table.Column<string>(type: "text", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    RecipientRevision = table.Column<int>(type: "integer", nullable: false),
                    CredentialRevision = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_model_connections", x => x.OrganizationId);
                    table.CheckConstraint("ck_model_connection_enabled", "NOT \"Enabled\" OR (length(\"Endpoint\") > 0 AND length(\"Model\") > 0 AND length(\"ProtectedKey\") > 0)");
                    table.CheckConstraint("ck_model_connection_revisions", "\"Version\" > 0 AND \"RecipientRevision\" >= 0 AND \"CredentialRevision\" >= 0");
                    table.ForeignKey(
                        name: "FK_model_connections_companies_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "organizations",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "model_connections",
                schema: "organizations");
        }
    }
}
