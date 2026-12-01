using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedGraph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KnowledgeGraph : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_content_reviews_decision",
                table: "content_reviews");

            migrationBuilder.AlterColumn<Guid>(
                name: "knowledge_version_id",
                table: "content_reviews",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "knowledge_relation_id",
                table: "content_reviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "quiz_id",
                table: "content_reviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "relation_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    inverse_label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_symmetric = table.Column<bool>(type: "boolean", nullable: false),
                    canonical_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    color_token = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_relation_types", x => x.id);
                    table.ForeignKey(
                        name: "fk_relation_types_relation_types_canonical_type_id",
                        column: x => x.canonical_type_id,
                        principalTable: "relation_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_relations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    relation_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    context = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    context_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    certainty = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    evidence_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    contributor_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    replaces_relation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_relations", x => x.id);
                    table.CheckConstraint("ck_knowledge_relations_certainty", "certainty IN ('Established', 'ContextDependent', 'Uncertain')");
                    table.CheckConstraint("ck_knowledge_relations_independent_approval", "approved_by IS NULL OR NOT (approved_by = ANY (contributor_ids))");
                    table.CheckConstraint("ck_knowledge_relations_no_self", "source_item_id <> target_item_id");
                    table.CheckConstraint("ck_knowledge_relations_published_is_approved", "status <> 'Published' OR (approved_by IS NOT NULL AND published_at IS NOT NULL)");
                    table.CheckConstraint("ck_knowledge_relations_status", "status IN ('Draft', 'Submitted', 'UnderReview', 'Approved', 'Published', 'Rejected', 'Retired')");
                    table.ForeignKey(
                        name: "fk_knowledge_relations_relation_types_relation_type_id",
                        column: x => x.relation_type_id,
                        principalTable: "relation_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_relations_replaces",
                        column: x => x.replaces_relation_id,
                        principalTable: "knowledge_relations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_relations_source",
                        column: x => x.source_item_id,
                        principalTable: "knowledge_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_relations_target",
                        column: x => x.target_item_id,
                        principalTable: "knowledge_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_relations_users_approved_by",
                        column: x => x.approved_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_knowledge_relations_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "relation_references",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_relation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    locator = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_relation_references", x => x.id);
                    table.ForeignKey(
                        name: "fk_relation_references_knowledge_relations_knowledge_relation_",
                        column: x => x.knowledge_relation_id,
                        principalTable: "knowledge_relations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_relation_references_reference_sources_reference_source_id",
                        column: x => x.reference_source_id,
                        principalTable: "reference_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_content_reviews_knowledge_relation_id",
                table: "content_reviews",
                column: "knowledge_relation_id");

            migrationBuilder.CreateIndex(
                name: "ix_content_reviews_quiz_id",
                table: "content_reviews",
                column: "quiz_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_reviews_decision",
                table: "content_reviews",
                sql: "decision IN ('Claimed', 'ChangesRequested', 'Rejected', 'Approved', 'Published', 'Reopened', 'Retired')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_reviews_one_target",
                table: "content_reviews",
                sql: "num_nonnulls(knowledge_version_id, knowledge_relation_id, quiz_id) = 1");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_approved_by",
                table: "knowledge_relations",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_created_by",
                table: "knowledge_relations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_relation_type_id",
                table: "knowledge_relations",
                column: "relation_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_replaces_relation_id",
                table: "knowledge_relations",
                column: "replaces_relation_id");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_source_item_id_status",
                table: "knowledge_relations",
                columns: new[] { "source_item_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_source_item_id_target_item_id_relation_",
                table: "knowledge_relations",
                columns: new[] { "source_item_id", "target_item_id", "relation_type_id", "context_key" },
                unique: true,
                filter: "status IN ('Draft', 'Submitted', 'UnderReview', 'Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_source_item_id_target_item_id_relation_1",
                table: "knowledge_relations",
                columns: new[] { "source_item_id", "target_item_id", "relation_type_id", "context_key" },
                unique: true,
                filter: "status = 'Published'");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_relations_target_item_id_status",
                table: "knowledge_relations",
                columns: new[] { "target_item_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_relation_references_knowledge_relation_id_reference_source_",
                table: "relation_references",
                columns: new[] { "knowledge_relation_id", "reference_source_id", "locator" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_relation_references_reference_source_id",
                table: "relation_references",
                column: "reference_source_id");

            migrationBuilder.CreateIndex(
                name: "ix_relation_types_canonical_type_id",
                table: "relation_types",
                column: "canonical_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_relation_types_code",
                table: "relation_types",
                column: "code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_content_reviews_knowledge_relations_knowledge_relation_id",
                table: "content_reviews",
                column: "knowledge_relation_id",
                principalTable: "knowledge_relations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_content_reviews_knowledge_relations_knowledge_relation_id",
                table: "content_reviews");

            migrationBuilder.DropTable(
                name: "relation_references");

            migrationBuilder.DropTable(
                name: "knowledge_relations");

            migrationBuilder.DropTable(
                name: "relation_types");

            migrationBuilder.DropIndex(
                name: "ix_content_reviews_knowledge_relation_id",
                table: "content_reviews");

            migrationBuilder.DropIndex(
                name: "ix_content_reviews_quiz_id",
                table: "content_reviews");

            migrationBuilder.DropCheckConstraint(
                name: "ck_content_reviews_decision",
                table: "content_reviews");

            migrationBuilder.DropCheckConstraint(
                name: "ck_content_reviews_one_target",
                table: "content_reviews");

            migrationBuilder.DropColumn(
                name: "knowledge_relation_id",
                table: "content_reviews");

            migrationBuilder.DropColumn(
                name: "quiz_id",
                table: "content_reviews");

            migrationBuilder.AlterColumn<Guid>(
                name: "knowledge_version_id",
                table: "content_reviews",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_content_reviews_decision",
                table: "content_reviews",
                sql: "decision IN ('Claimed', 'ChangesRequested', 'Rejected', 'Approved', 'Published', 'Reopened')");
        }
    }
}
