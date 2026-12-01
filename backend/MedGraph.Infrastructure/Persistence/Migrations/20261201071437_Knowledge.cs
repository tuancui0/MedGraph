using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace MedGraph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Knowledge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "knowledge_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    color_token = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    icon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_types", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "content_reviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_content_reviews", x => x.id);
                    table.CheckConstraint("ck_content_reviews_decision", "decision IN ('Claimed', 'ChangesRequested', 'Rejected', 'Approved', 'Published', 'Reopened')");
                    table.ForeignKey(
                        name: "fk_content_reviews_users_reviewer_id",
                        column: x => x.reviewer_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_aliases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alias = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_alias = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_aliases", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    canonical_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    current_published_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_knowledge_items_knowledge_types_knowledge_type_id",
                        column: x => x.knowledge_type_id,
                        principalTable: "knowledge_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_items_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_specialties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    specialty_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_specialties", x => x.id);
                    table.ForeignKey(
                        name: "fk_knowledge_specialties_knowledge_items_knowledge_item_id",
                        column: x => x.knowledge_item_id,
                        principalTable: "knowledge_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_knowledge_specialties_specialties_specialty_id",
                        column: x => x.specialty_id,
                        principalTable: "specialties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: false),
                    content_schema_version = table.Column<int>(type: "integer", nullable: false),
                    change_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    origin = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    search_title = table.Column<string>(type: "text", nullable: false),
                    search_summary = table.Column<string>(type: "text", nullable: false),
                    search_body = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    contributor_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    review_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    search_vector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "setweight(to_tsvector('simple', search_title), 'A') || setweight(to_tsvector('simple', search_summary), 'B') || setweight(to_tsvector('simple', search_body), 'C')", stored: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_versions", x => x.id);
                    table.CheckConstraint("ck_knowledge_versions_independent_approval", "approved_by IS NULL OR NOT (approved_by = ANY (contributor_ids))");
                    table.CheckConstraint("ck_knowledge_versions_origin", "origin IN ('Human', 'Import', 'Ai')");
                    table.CheckConstraint("ck_knowledge_versions_published_is_approved", "status <> 'Published' OR (approved_by IS NOT NULL AND published_at IS NOT NULL)");
                    table.CheckConstraint("ck_knowledge_versions_status", "status IN ('Draft', 'Submitted', 'UnderReview', 'Approved', 'Published', 'Rejected', 'Superseded')");
                    table.ForeignKey(
                        name: "fk_knowledge_versions_knowledge_items_knowledge_item_id",
                        column: x => x.knowledge_item_id,
                        principalTable: "knowledge_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_versions_users_approved_by",
                        column: x => x.approved_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_versions_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_versions_users_published_by",
                        column: x => x.published_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "topic_knowledge_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_topic_knowledge_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_topic_knowledge_items_knowledge_items_knowledge_item_id",
                        column: x => x.knowledge_item_id,
                        principalTable: "knowledge_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_topic_knowledge_items_topics_topic_id",
                        column: x => x.topic_id,
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_content_reviews_knowledge_version_id",
                table: "content_reviews",
                column: "knowledge_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_content_reviews_reviewer_id",
                table: "content_reviews",
                column: "reviewer_id");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_aliases_knowledge_item_id_normalized_alias",
                table: "knowledge_aliases",
                columns: new[] { "knowledge_item_id", "normalized_alias" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_aliases_normalized_alias",
                table: "knowledge_aliases",
                column: "normalized_alias")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_items_created_by",
                table: "knowledge_items",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_items_current_published_version_id",
                table: "knowledge_items",
                column: "current_published_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_items_knowledge_type_id_normalized_name",
                table: "knowledge_items",
                columns: new[] { "knowledge_type_id", "normalized_name" },
                unique: true,
                filter: "archived_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_items_normalized_name",
                table: "knowledge_items",
                column: "normalized_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_items_slug",
                table: "knowledge_items",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_specialties_knowledge_item_id",
                table: "knowledge_specialties",
                column: "knowledge_item_id",
                unique: true,
                filter: "is_primary");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_specialties_knowledge_item_id_specialty_id",
                table: "knowledge_specialties",
                columns: new[] { "knowledge_item_id", "specialty_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_specialties_specialty_id",
                table: "knowledge_specialties",
                column: "specialty_id");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_types_normalized_code",
                table: "knowledge_types",
                column: "normalized_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_approved_by",
                table: "knowledge_versions",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_created_by",
                table: "knowledge_versions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_knowledge_item_id",
                table: "knowledge_versions",
                column: "knowledge_item_id",
                unique: true,
                filter: "status IN ('Draft', 'Submitted', 'UnderReview', 'Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_knowledge_item_id_version_number",
                table: "knowledge_versions",
                columns: new[] { "knowledge_item_id", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_knowledge_item_id1",
                table: "knowledge_versions",
                column: "knowledge_item_id",
                unique: true,
                filter: "status = 'Published'");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_published_by",
                table: "knowledge_versions",
                column: "published_by");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_search_vector",
                table: "knowledge_versions",
                column: "search_vector")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_versions_status_submitted_at",
                table: "knowledge_versions",
                columns: new[] { "status", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_topic_knowledge_items_knowledge_item_id",
                table: "topic_knowledge_items",
                column: "knowledge_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_topic_knowledge_items_topic_id_knowledge_item_id",
                table: "topic_knowledge_items",
                columns: new[] { "topic_id", "knowledge_item_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_knowledge_references_knowledge_versions_knowledge_version_id",
                table: "knowledge_references",
                column: "knowledge_version_id",
                principalTable: "knowledge_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_content_reviews_knowledge_versions_knowledge_version_id",
                table: "content_reviews",
                column: "knowledge_version_id",
                principalTable: "knowledge_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_knowledge_aliases_knowledge_items_knowledge_item_id",
                table: "knowledge_aliases",
                column: "knowledge_item_id",
                principalTable: "knowledge_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_knowledge_items_knowledge_versions_current_published_versio",
                table: "knowledge_items",
                column: "current_published_version_id",
                principalTable: "knowledge_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_knowledge_references_knowledge_versions_knowledge_version_id",
                table: "knowledge_references");

            migrationBuilder.DropForeignKey(
                name: "fk_knowledge_items_knowledge_versions_current_published_versio",
                table: "knowledge_items");

            migrationBuilder.DropTable(
                name: "content_reviews");

            migrationBuilder.DropTable(
                name: "knowledge_aliases");

            migrationBuilder.DropTable(
                name: "knowledge_specialties");

            migrationBuilder.DropTable(
                name: "topic_knowledge_items");

            migrationBuilder.DropTable(
                name: "knowledge_versions");

            migrationBuilder.DropTable(
                name: "knowledge_items");

            migrationBuilder.DropTable(
                name: "knowledge_types");
        }
    }
}
