using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermitTorch.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEarlyProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "early_projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_id = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    case_type = table.Column<int>(type: "integer", nullable: false),
                    case_number = table.Column<string>(type: "text", nullable: true),
                    title = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: true),
                    status_on = table.Column<DateOnly>(type: "date", nullable: true),
                    filed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    meeting_on = table.Column<DateOnly>(type: "date", nullable: true),
                    meeting_body = table.Column<string>(type: "text", nullable: true),
                    property_use = table.Column<string>(type: "text", nullable: true),
                    street = table.Column<string>(type: "text", nullable: true),
                    city = table.Column<string>(type: "text", nullable: true),
                    state = table.Column<string>(type: "text", nullable: true),
                    zip = table.Column<string>(type: "text", nullable: true),
                    latitude = table.Column<double>(type: "double precision", nullable: true),
                    longitude = table.Column<double>(type: "double precision", nullable: true),
                    parties = table.Column<string>(type: "jsonb", nullable: false),
                    record_url = table.Column<string>(type: "text", nullable: true),
                    document_url = table.Column<string>(type: "text", nullable: true),
                    portal_url = table.Column<string>(type: "text", nullable: true),
                    activity_on = table.Column<DateOnly>(type: "date", nullable: true),
                    score = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    standing = table.Column<int>(type: "integer", nullable: false),
                    first_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    scored_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_run_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_early_projects", x => x.id);
                    table.ForeignKey(
                        name: "fk_early_projects_scraper_runs_last_run_id",
                        column: x => x.last_run_id,
                        principalTable: "scraper_runs",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_early_projects_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "early_project_signals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signal_type = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    weight = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_early_project_signals", x => x.id);
                    table.ForeignKey(
                        name: "fk_early_project_signals_early_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "early_projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_early_project_signals_project_id",
                table: "early_project_signals",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_early_projects_last_run_id",
                table: "early_projects",
                column: "last_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_early_projects_source_id_external_id",
                table: "early_projects",
                columns: new[] { "source_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_early_projects_standing_score",
                table: "early_projects",
                columns: new[] { "standing", "score" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "early_project_signals");

            migrationBuilder.DropTable(
                name: "early_projects");
        }
    }
}
