using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermitTorch.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRoofLeads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "apify_task_id",
                table: "scraper_runs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "roof_opt_outs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    address_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roof_opt_outs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roof_properties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    address_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    market_slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    city = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    zip = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    county = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    building_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    roof_event = table.Column<int>(type: "integer", nullable: true),
                    roof_date = table.Column<DateOnly>(type: "date", nullable: true),
                    roof_source = table.Column<int>(type: "integer", nullable: true),
                    roof_source_record_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    confidence = table.Column<int>(type: "integer", nullable: true),
                    records_area = table.Column<bool>(type: "boolean", nullable: false),
                    partial_reroof_date = table.Column<DateOnly>(type: "date", nullable: true),
                    last_checked_on = table.Column<DateOnly>(type: "date", nullable: true),
                    latest_work_on = table.Column<DateOnly>(type: "date", nullable: true),
                    score = table.Column<int>(type: "integer", nullable: false),
                    scored_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    first_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roof_properties", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roof_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    source_record_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    event_date = table.Column<DateOnly>(type: "date", nullable: false),
                    address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    building_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    contractor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    valuation = table.Column<decimal>(type: "numeric", nullable: true),
                    records_area = table.Column<bool>(type: "boolean", nullable: false),
                    record_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    scraped_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    first_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roof_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_roof_events_roof_properties_property_id",
                        column: x => x.property_id,
                        principalTable: "roof_properties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "roof_lead_outcomes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outcome = table.Column<int>(type: "integer", nullable: false),
                    score_at_tag = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roof_lead_outcomes", x => x.id);
                    table.ForeignKey(
                        name: "fk_roof_lead_outcomes_app_users_user_id",
                        column: x => x.user_id,
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_roof_lead_outcomes_roof_properties_property_id",
                        column: x => x.property_id,
                        principalTable: "roof_properties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "roof_lead_signals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signal_type = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    weight = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roof_lead_signals", x => x.id);
                    table.ForeignKey(
                        name: "fk_roof_lead_signals_roof_properties_property_id",
                        column: x => x.property_id,
                        principalTable: "roof_properties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_roof_events_kind_event_date",
                table: "roof_events",
                columns: new[] { "kind", "event_date" });

            migrationBuilder.CreateIndex(
                name: "ix_roof_events_property_id",
                table: "roof_events",
                column: "property_id");

            migrationBuilder.CreateIndex(
                name: "ix_roof_events_source_source_record_id_kind_property_id",
                table: "roof_events",
                columns: new[] { "source", "source_record_id", "kind", "property_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_roof_lead_outcomes_property_id",
                table: "roof_lead_outcomes",
                column: "property_id");

            migrationBuilder.CreateIndex(
                name: "ix_roof_lead_outcomes_user_id_property_id",
                table: "roof_lead_outcomes",
                columns: new[] { "user_id", "property_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_roof_lead_signals_property_id",
                table: "roof_lead_signals",
                column: "property_id");

            migrationBuilder.CreateIndex(
                name: "ix_roof_opt_outs_address_key",
                table: "roof_opt_outs",
                column: "address_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_roof_properties_address_key",
                table: "roof_properties",
                column: "address_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_roof_properties_market_slug_zip_score",
                table: "roof_properties",
                columns: new[] { "market_slug", "zip", "score" });

            migrationBuilder.CreateIndex(
                name: "ix_roof_properties_zip_street",
                table: "roof_properties",
                columns: new[] { "zip", "street" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "roof_events");

            migrationBuilder.DropTable(
                name: "roof_lead_outcomes");

            migrationBuilder.DropTable(
                name: "roof_lead_signals");

            migrationBuilder.DropTable(
                name: "roof_opt_outs");

            migrationBuilder.DropTable(
                name: "roof_properties");

            migrationBuilder.DropColumn(
                name: "apify_task_id",
                table: "scraper_runs");
        }
    }
}
