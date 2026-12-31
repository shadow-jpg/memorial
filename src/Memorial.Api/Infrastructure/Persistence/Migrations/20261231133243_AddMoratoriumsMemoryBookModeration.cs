using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Memorial.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMoratoriumsMemoryBookModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_search_index_visible",
                table: "work",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_submitted_at",
                table: "work",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_visibility_index_at",
                table: "work",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "pending_visibility_reindex",
                table: "work",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "memory_book_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_display_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    moderated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    moderated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    moderation_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    spam_suspected = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_memory_book_entry", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "moratorium",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reason_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    internal_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    initial_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_indefinite = table.Column<bool>(type: "boolean", nullable: false),
                    lifted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    lifted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lift_reason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    expired_processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moratorium", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "notification_outbox",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    plain_text_body = table.Column<string>(type: "text", nullable: false),
                    template_kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    send_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_error = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_outbox", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "user_reputation_ledger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delta = table.Column<int>(type: "integer", nullable: false),
                    reversed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_reputation_ledger", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "moratorium_appeal",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    moratorium_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appellant_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reviewer_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moratorium_appeal", x => x.id);
                    table.ForeignKey(
                        name: "fk_moratorium_appeal_moratorium_moratorium_id",
                        column: x => x.moratorium_id,
                        principalTable: "moratorium",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "moratorium_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    moratorium_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    old_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    new_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_indefinite = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moratorium_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_moratorium_history_moratorium_moratorium_id",
                        column: x => x.moratorium_id,
                        principalTable: "moratorium",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_pending_visibility_reindex",
                table: "work",
                column: "pending_visibility_reindex");

            migrationBuilder.CreateIndex(
                name: "ix_memory_book_entry_author_user_id",
                table: "memory_book_entry",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_memory_book_entry_author_user_id_idempotency_key",
                table: "memory_book_entry",
                columns: new[] { "author_user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_memory_book_entry_status_created_at",
                table: "memory_book_entry",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_created_by_idempotency_key",
                table: "moratorium",
                columns: new[] { "created_by", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_is_indefinite_lifted_at_ends_at_expired_processe",
                table: "moratorium",
                columns: new[] { "is_indefinite", "lifted_at", "ends_at", "expired_processed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_target_type_target_id",
                table: "moratorium",
                columns: new[] { "target_type", "target_id" });

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_work_id",
                table: "moratorium",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_appeal_moratorium_id_appellant_user_id_status",
                table: "moratorium_appeal",
                columns: new[] { "moratorium_id", "appellant_user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_appeal_status_created_at",
                table: "moratorium_appeal",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_moratorium_history_moratorium_id_occurred_at_id",
                table: "moratorium_history",
                columns: new[] { "moratorium_id", "occurred_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_outbox_idempotency_key",
                table: "notification_outbox",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_outbox_sent_at_send_after_created_at",
                table: "notification_outbox",
                columns: new[] { "sent_at", "send_after", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_user_reputation_ledger_source_kind_source_record_id",
                table: "user_reputation_ledger",
                columns: new[] { "source_kind", "source_record_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_reputation_ledger_user_id_reversed",
                table: "user_reputation_ledger",
                columns: new[] { "user_id", "reversed" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "memory_book_entry");

            migrationBuilder.DropTable(
                name: "moratorium_appeal");

            migrationBuilder.DropTable(
                name: "moratorium_history");

            migrationBuilder.DropTable(
                name: "notification_outbox");

            migrationBuilder.DropTable(
                name: "user_reputation_ledger");

            migrationBuilder.DropTable(
                name: "moratorium");

            migrationBuilder.DropIndex(
                name: "ix_work_pending_visibility_reindex",
                table: "work");

            migrationBuilder.DropColumn(
                name: "is_search_index_visible",
                table: "work");

            migrationBuilder.DropColumn(
                name: "last_submitted_at",
                table: "work");

            migrationBuilder.DropColumn(
                name: "last_visibility_index_at",
                table: "work");

            migrationBuilder.DropColumn(
                name: "pending_visibility_reindex",
                table: "work");
        }
    }
}
