using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Memorial.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecommendationsAndGamification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "achievement_definition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    milestone = table.Column<int>(type: "integer", nullable: false),
                    unit_label = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    rule_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_achievement_definition", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "editorial_pick",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shelf_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_editorial_pick", x => x.id);
                    table.ForeignKey(
                        name: "fk_editorial_pick_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "purchase_record",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    refunded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_record", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "user_gamification_settings",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    achievements_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    show_public = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_gamification_settings", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "user_memorial_exploration",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    first_opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_memorial_exploration", x => new { x.user_id, x.kind, x.target_key });
                });

            migrationBuilder.CreateTable(
                name: "user_work_feedback",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    feedback = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_work_feedback", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_work_feedback_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_achievement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    achievement_definition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    earned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    calculation_source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_achievement", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_achievement_achievement_definition_achievement_definit",
                        column: x => x.achievement_definition_id,
                        principalTable: "achievement_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_achievement_definition_category",
                table: "achievement_definition",
                column: "category");

            migrationBuilder.CreateIndex(
                name: "ix_achievement_definition_code",
                table: "achievement_definition",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_editorial_pick_shelf_key_is_active",
                table: "editorial_pick",
                columns: new[] { "shelf_key", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_editorial_pick_shelf_key_work_id",
                table: "editorial_pick",
                columns: new[] { "shelf_key", "work_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_editorial_pick_work_id",
                table: "editorial_pick",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_record_user_id_idempotency_key",
                table: "purchase_record",
                columns: new[] { "user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_record_user_id_refunded_at",
                table: "purchase_record",
                columns: new[] { "user_id", "refunded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_user_achievement_achievement_definition_id",
                table: "user_achievement",
                column: "achievement_definition_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_achievement_user_id_achievement_definition_id",
                table: "user_achievement",
                columns: new[] { "user_id", "achievement_definition_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_work_feedback_user_id_work_id",
                table: "user_work_feedback",
                columns: new[] { "user_id", "work_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_work_feedback_work_id",
                table: "user_work_feedback",
                column: "work_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "editorial_pick");

            migrationBuilder.DropTable(
                name: "purchase_record");

            migrationBuilder.DropTable(
                name: "user_achievement");

            migrationBuilder.DropTable(
                name: "user_gamification_settings");

            migrationBuilder.DropTable(
                name: "user_memorial_exploration");

            migrationBuilder.DropTable(
                name: "user_work_feedback");

            migrationBuilder.DropTable(
                name: "achievement_definition");
        }
    }
}
