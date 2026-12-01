using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedGraph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndexNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "ix_quiz_attempts_user_id_quiz_id",
                table: "quiz_attempts",
                newName: "ix_quiz_attempts_one_open");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_versions_knowledge_item_id1",
                table: "knowledge_versions",
                newName: "ix_knowledge_versions_one_published");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_versions_knowledge_item_id",
                table: "knowledge_versions",
                newName: "ix_knowledge_versions_one_open");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_specialties_knowledge_item_id",
                table: "knowledge_specialties",
                newName: "ix_knowledge_specialties_primary");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_relations_source_item_id_target_item_id_relation_1",
                table: "knowledge_relations",
                newName: "ix_knowledge_relations_one_published");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_relations_source_item_id_target_item_id_relation_",
                table: "knowledge_relations",
                newName: "ix_knowledge_relations_one_open");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_items_normalized_name",
                table: "knowledge_items",
                newName: "ix_knowledge_items_normalized_name_trgm");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "ix_quiz_attempts_one_open",
                table: "quiz_attempts",
                newName: "ix_quiz_attempts_user_id_quiz_id");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_versions_one_published",
                table: "knowledge_versions",
                newName: "ix_knowledge_versions_knowledge_item_id1");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_versions_one_open",
                table: "knowledge_versions",
                newName: "ix_knowledge_versions_knowledge_item_id");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_specialties_primary",
                table: "knowledge_specialties",
                newName: "ix_knowledge_specialties_knowledge_item_id");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_relations_one_published",
                table: "knowledge_relations",
                newName: "ix_knowledge_relations_source_item_id_target_item_id_relation_1");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_relations_one_open",
                table: "knowledge_relations",
                newName: "ix_knowledge_relations_source_item_id_target_item_id_relation_");

            migrationBuilder.RenameIndex(
                name: "ix_knowledge_items_normalized_name_trgm",
                table: "knowledge_items",
                newName: "ix_knowledge_items_normalized_name");
        }
    }
}
