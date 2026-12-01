using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedGraph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnreviewedAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "content_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    show_unreviewed = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_content_settings", x => x.id);
                    table.CheckConstraint("ck_content_settings_singleton", "id = '00000000-0000-0000-0000-000000000001'");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "content_settings");
        }
    }
}
