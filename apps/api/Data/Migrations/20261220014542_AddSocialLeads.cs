using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermitTorch.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSocialLeads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "social_lead_removals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_lead_removals", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "social_leads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    post_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    published_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    author_kind = table.Column<int>(type: "integer", nullable: false),
                    page_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    group_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    area_slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    place = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    comments_count = table.Column<int>(type: "integer", nullable: false),
                    reactions_count = table.Column<int>(type: "integer", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    first_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_leads", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "social_lead_signals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    social_lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signal_type = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    weight = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_social_lead_signals", x => x.id);
                    table.ForeignKey(
                        name: "fk_social_lead_signals_social_leads_social_lead_id",
                        column: x => x.social_lead_id,
                        principalTable: "social_leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_social_lead_removals_post_id",
                table: "social_lead_removals",
                column: "post_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_lead_signals_social_lead_id",
                table: "social_lead_signals",
                column: "social_lead_id");

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_post_id",
                table: "social_leads",
                column: "post_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_social_leads_trade_published_at",
                table: "social_leads",
                columns: new[] { "trade", "published_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_lead_removals");

            migrationBuilder.DropTable(
                name: "social_lead_signals");

            migrationBuilder.DropTable(
                name: "social_leads");
        }
    }
}
