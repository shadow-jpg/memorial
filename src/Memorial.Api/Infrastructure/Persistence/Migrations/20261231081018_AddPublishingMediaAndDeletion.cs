using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Memorial.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublishingMediaAndDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_draft",
                table: "work_version",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "cover_media_id",
                table: "work",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "has_sold_copies",
                table: "work",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_submitted_for_review",
                table: "work",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "owner_user_id",
                table: "work",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "restrict_copying",
                table: "work",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "submission_status",
                table: "work",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "none");

            migrationBuilder.CreateTable(
                name: "audit_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_role = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    target_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_event", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "deletion_confirmation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failed_attempts = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deletion_confirmation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "media_asset",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    external_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    width = table.Column<int>(type: "integer", nullable: true),
                    height = table.Column<int>(type: "integer", nullable: true),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    alt = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    caption = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    source = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    rights = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_private = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_media_asset", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "storage_cleanup_task",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    media_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_storage_cleanup_task", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "work_version_media",
                columns: table => new
                {
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    media_asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_version_media", x => new { x.work_version_id, x.media_asset_id });
                    table.ForeignKey(
                        name: "fk_work_version_media_media_asset_media_asset_id",
                        column: x => x.media_asset_id,
                        principalTable: "media_asset",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_version_media_work_version_work_version_id",
                        column: x => x.work_version_id,
                        principalTable: "work_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_is_submitted_for_review_submission_status",
                table: "work",
                columns: new[] { "is_submitted_for_review", "submission_status" });

            migrationBuilder.CreateIndex(
                name: "ix_work_owner_user_id",
                table: "work",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_event_occurred_at",
                table: "audit_event",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_event_target_kind_target_id",
                table: "audit_event",
                columns: new[] { "target_kind", "target_id" });

            migrationBuilder.CreateIndex(
                name: "ix_deletion_confirmation_token_hash",
                table: "deletion_confirmation",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deletion_confirmation_user_id_target_kind_target_id",
                table: "deletion_confirmation",
                columns: new[] { "user_id", "target_kind", "target_id" });

            migrationBuilder.CreateIndex(
                name: "ix_media_asset_owner_user_id",
                table: "media_asset",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_media_asset_status_deleted_at",
                table: "media_asset",
                columns: new[] { "status", "deleted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_media_asset_storage_key",
                table: "media_asset",
                column: "storage_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_storage_cleanup_task_status_next_attempt_at",
                table: "storage_cleanup_task",
                columns: new[] { "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_version_media_media_asset_id",
                table: "work_version_media",
                column: "media_asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_version_media_work_id",
                table: "work_version_media",
                column: "work_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_event");

            migrationBuilder.DropTable(
                name: "deletion_confirmation");

            migrationBuilder.DropTable(
                name: "storage_cleanup_task");

            migrationBuilder.DropTable(
                name: "work_version_media");

            migrationBuilder.DropTable(
                name: "media_asset");

            migrationBuilder.DropIndex(
                name: "ix_work_is_submitted_for_review_submission_status",
                table: "work");

            migrationBuilder.DropIndex(
                name: "ix_work_owner_user_id",
                table: "work");

            migrationBuilder.DropColumn(
                name: "is_draft",
                table: "work_version");

            migrationBuilder.DropColumn(
                name: "cover_media_id",
                table: "work");

            migrationBuilder.DropColumn(
                name: "has_sold_copies",
                table: "work");

            migrationBuilder.DropColumn(
                name: "is_submitted_for_review",
                table: "work");

            migrationBuilder.DropColumn(
                name: "owner_user_id",
                table: "work");

            migrationBuilder.DropColumn(
                name: "restrict_copying",
                table: "work");

            migrationBuilder.DropColumn(
                name: "submission_status",
                table: "work");
        }
    }
}
