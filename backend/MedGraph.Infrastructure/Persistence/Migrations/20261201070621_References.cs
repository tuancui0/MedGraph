using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedGraph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class References : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reference_sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    normalized_title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    authors = table.Column<string>(type: "jsonb", nullable: false),
                    container_title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    publisher = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    publication_year = table.Column<int>(type: "integer", nullable: true),
                    edition = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    volume = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    issue = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    pages = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    doi = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    normalized_doi = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    isbn = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    accessed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    license_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    license_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    usage_notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ai_use = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reference_sources", x => x.id);
                    table.CheckConstraint("ck_reference_sources_ai_use", "ai_use IN ('Unknown', 'Permitted', 'Prohibited')");
                    table.CheckConstraint("ck_reference_sources_traceable", "doi IS NOT NULL OR isbn IS NOT NULL OR url IS NOT NULL OR publisher IS NOT NULL");
                    table.CheckConstraint("ck_reference_sources_type", "type IN ('Book', 'JournalArticle', 'Guideline', 'Website', 'Other')");
                    table.ForeignKey(
                        name: "fk_reference_sources_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reference_sources_users_verified_by",
                        column: x => x.verified_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_references",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    locator = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_references", x => x.id);
                    table.ForeignKey(
                        name: "fk_knowledge_references_reference_sources_reference_source_id",
                        column: x => x.reference_source_id,
                        principalTable: "reference_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_references_knowledge_version_id_reference_source_",
                table: "knowledge_references",
                columns: new[] { "knowledge_version_id", "reference_source_id", "locator" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_references_reference_source_id",
                table: "knowledge_references",
                column: "reference_source_id");

            migrationBuilder.CreateIndex(
                name: "ix_reference_sources_created_by",
                table: "reference_sources",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_reference_sources_normalized_doi",
                table: "reference_sources",
                column: "normalized_doi",
                unique: true,
                filter: "normalized_doi IS NOT NULL AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_reference_sources_normalized_title",
                table: "reference_sources",
                column: "normalized_title")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_reference_sources_verified_by",
                table: "reference_sources",
                column: "verified_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "knowledge_references");

            migrationBuilder.DropTable(
                name: "reference_sources");
        }
    }
}
