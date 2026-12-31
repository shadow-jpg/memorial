using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Memorial.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReadingLibraryAndProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "active_reading_interval",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interval_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    active_seconds = table.Column<int>(type: "integer", nullable: false),
                    was_visible = table.Column<bool>(type: "boolean", nullable: false),
                    had_interaction = table.Column<bool>(type: "boolean", nullable: false),
                    utc_date = table.Column<DateOnly>(type: "date", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_active_reading_interval", x => x.id);
                    table.ForeignKey(
                        name: "fk_active_reading_interval_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_active_reading_interval_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "author_subscription",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_author_subscription", x => new { x.user_id, x.author_id });
                    table.ForeignKey(
                        name: "fk_author_subscription_author_author_id",
                        column: x => x.author_id,
                        principalTable: "author",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "delivery_token_record",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_token_record", x => x.id);
                    table.ForeignKey(
                        name: "fk_delivery_token_record_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_delivery_token_record_work_version_work_version_id",
                        column: x => x.work_version_id,
                        principalTable: "work_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_delivery_token_record_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "library_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shelf = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_favorite = table.Column<bool>(type: "boolean", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_library_entry", x => x.id);
                    table.ForeignKey(
                        name: "fk_library_entry_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notification_item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dedup_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_notification_item_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "position_sync_command",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applied = table.Column<bool>(type: "boolean", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_position_sync_command", x => new { x.user_id, x.command_id });
                    table.ForeignKey(
                        name: "fk_position_sync_command_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reading_history_entry",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reading_history_entry", x => new { x.user_id, x.work_id, x.work_part_id });
                    table.ForeignKey(
                        name: "fk_reading_history_entry_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reading_history_entry_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reading_position_device_state",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    block_id = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    character_offset = table.Column<int>(type: "integer", nullable: false),
                    text_prefix = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    text_suffix = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    block_scroll_ratio = table.Column<double>(type: "double precision", nullable: false),
                    viewport_width = table.Column<int>(type: "integer", nullable: false),
                    viewport_height = table.Column<int>(type: "integer", nullable: false),
                    reader_settings_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    client_revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    overall_progress = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reading_position_device_state", x => new { x.user_id, x.work_id, x.device_id });
                    table.ForeignKey(
                        name: "fk_reading_position_device_state_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reading_position_device_state_work_version_work_version_id",
                        column: x => x.work_version_id,
                        principalTable: "work_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reading_position_device_state_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_block_visit",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    block_id = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    first_visited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_block_visit", x => new { x.user_id, x.work_part_id, x.block_id });
                    table.ForeignKey(
                        name: "fk_user_block_visit_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_part_progress",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text_block_count = table.Column<int>(type: "integer", nullable: false),
                    visited_text_blocks = table.Column<int>(type: "integer", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_part_progress", x => new { x.user_id, x.work_part_id });
                    table.ForeignKey(
                        name: "fk_user_part_progress_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_reading_position",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    block_id = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    character_offset = table.Column<int>(type: "integer", nullable: false),
                    text_prefix = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    text_suffix = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    block_scroll_ratio = table.Column<double>(type: "double precision", nullable: false),
                    viewport_width = table.Column<int>(type: "integer", nullable: false),
                    viewport_height = table.Column<int>(type: "integer", nullable: false),
                    reader_settings_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    client_revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    server_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    overall_progress = table.Column<double>(type: "double precision", nullable: false),
                    last_command_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_reading_position", x => new { x.user_id, x.work_id });
                    table.ForeignKey(
                        name: "fk_user_reading_position_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_reading_position_work_version_work_version_id",
                        column: x => x.work_version_id,
                        principalTable: "work_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_reading_position_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_reading_total",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_active_seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_reading_total", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "user_work_access",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_work_access", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_work_access_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_work_completion",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    work_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_work_completion", x => new { x.user_id, x.work_id });
                    table.ForeignKey(
                        name: "fk_user_work_completion_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_active_reading_interval_user_id_interval_id",
                table: "active_reading_interval",
                columns: new[] { "user_id", "interval_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_active_reading_interval_user_id_utc_date",
                table: "active_reading_interval",
                columns: new[] { "user_id", "utc_date" });

            migrationBuilder.CreateIndex(
                name: "ix_active_reading_interval_work_id",
                table: "active_reading_interval",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_active_reading_interval_work_part_id",
                table: "active_reading_interval",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_author_subscription_author_id",
                table: "author_subscription",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_token_record_token_hash",
                table: "delivery_token_record",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_delivery_token_record_user_id_expires_at",
                table: "delivery_token_record",
                columns: new[] { "user_id", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_delivery_token_record_work_id",
                table: "delivery_token_record",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_token_record_work_part_id",
                table: "delivery_token_record",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_token_record_work_version_id",
                table: "delivery_token_record",
                column: "work_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_library_entry_user_id_updated_at",
                table: "library_entry",
                columns: new[] { "user_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_library_entry_user_id_work_id",
                table: "library_entry",
                columns: new[] { "user_id", "work_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_library_entry_work_id",
                table: "library_entry",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_notification_item_user_id_created_at",
                table: "notification_item",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_item_user_id_dedup_key",
                table: "notification_item",
                columns: new[] { "user_id", "dedup_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_item_work_id",
                table: "notification_item",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_position_sync_command_user_id_work_id_processed_at",
                table: "position_sync_command",
                columns: new[] { "user_id", "work_id", "processed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_position_sync_command_work_id",
                table: "position_sync_command",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_history_entry_user_id_last_read_at",
                table: "reading_history_entry",
                columns: new[] { "user_id", "last_read_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reading_history_entry_work_id",
                table: "reading_history_entry",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_history_entry_work_part_id",
                table: "reading_history_entry",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_position_device_state_work_id",
                table: "reading_position_device_state",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_position_device_state_work_part_id",
                table: "reading_position_device_state",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_reading_position_device_state_work_version_id",
                table: "reading_position_device_state",
                column: "work_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_block_visit_work_part_id",
                table: "user_block_visit",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_part_progress_user_id_completed_at",
                table: "user_part_progress",
                columns: new[] { "user_id", "completed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_user_part_progress_work_part_id",
                table: "user_part_progress",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_reading_position_user_id_server_updated_at",
                table: "user_reading_position",
                columns: new[] { "user_id", "server_updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_user_reading_position_work_id",
                table: "user_reading_position",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_reading_position_work_part_id",
                table: "user_reading_position",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_reading_position_work_version_id",
                table: "user_reading_position",
                column: "work_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_work_access_user_id_work_id",
                table: "user_work_access",
                columns: new[] { "user_id", "work_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_work_access_work_id",
                table: "user_work_access",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_work_completion_user_id_completed_at",
                table: "user_work_completion",
                columns: new[] { "user_id", "completed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_user_work_completion_work_id",
                table: "user_work_completion",
                column: "work_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "active_reading_interval");

            migrationBuilder.DropTable(
                name: "author_subscription");

            migrationBuilder.DropTable(
                name: "delivery_token_record");

            migrationBuilder.DropTable(
                name: "library_entry");

            migrationBuilder.DropTable(
                name: "notification_item");

            migrationBuilder.DropTable(
                name: "position_sync_command");

            migrationBuilder.DropTable(
                name: "reading_history_entry");

            migrationBuilder.DropTable(
                name: "reading_position_device_state");

            migrationBuilder.DropTable(
                name: "user_block_visit");

            migrationBuilder.DropTable(
                name: "user_part_progress");

            migrationBuilder.DropTable(
                name: "user_reading_position");

            migrationBuilder.DropTable(
                name: "user_reading_total");

            migrationBuilder.DropTable(
                name: "user_work_access");

            migrationBuilder.DropTable(
                name: "user_work_completion");
        }
    }
}
