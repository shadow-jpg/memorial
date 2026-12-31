using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Memorial.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicArchiveCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "archive_media_item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    alt = table.Column<string>(type: "text", nullable: false),
                    caption = table.Column<string>(type: "text", nullable: false),
                    source_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    rights = table.Column<string>(type: "text", nullable: false),
                    transcript = table.Column<string>(type: "text", nullable: true),
                    transcript_verified = table.Column<bool>(type: "boolean", nullable: false),
                    duration_seconds = table.Column<int>(type: "integer", nullable: true),
                    is_published = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_archive_media_item", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "author",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    display_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    biography = table.Column<string>(type: "text", nullable: false),
                    is_memorial_poet = table.Column<bool>(type: "boolean", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_author", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chronology_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    date_label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    sort_year = table.Column<int>(type: "integer", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    source_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    source_title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    verification_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chronology_event", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "removed_content_tombstone",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    original_slug = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_role = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_removed_content_tombstone", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    slug = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    annotation = table.Column<string>(type: "text", nullable: false),
                    isbn = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    publication_year = table.Column<int>(type: "integer", nullable: true),
                    is_completed = table.Column<bool>(type: "boolean", nullable: false),
                    access_model = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    anonymous_access_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    is_memorial = table.Column<bool>(type: "boolean", nullable: false),
                    has_public_text = table.Column<bool>(type: "boolean", nullable: false),
                    rights_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    moderation_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    moderation_rejection_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    indexing_policy_allows = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    delete_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tags = table.Column<string[]>(type: "text[]", nullable: false),
                    cover_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    cover_alt = table.Column<string>(type: "text", nullable: true),
                    source_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_author_author_id",
                        column: x => x.author_id,
                        principalTable: "author",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_part",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    slug = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    is_preview = table.Column<bool>(type: "boolean", nullable: false),
                    current_published_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_part", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_part_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_slug_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    old_slug = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_slug_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_slug_history_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_version",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    blocks = table.Column<string>(type: "jsonb", nullable: false),
                    change_summary = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_version", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_version_work_part_work_part_id",
                        column: x => x.work_part_id,
                        principalTable: "work_part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_archive_media_item_is_published_sort_order",
                table: "archive_media_item",
                columns: new[] { "is_published", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_author_display_name",
                table: "author",
                column: "display_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_author_slug",
                table: "author",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chronology_event_sort_year_sort_order",
                table: "chronology_event",
                columns: new[] { "sort_year", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_removed_content_tombstone_original_slug",
                table: "removed_content_tombstone",
                column: "original_slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_annotation",
                table: "work",
                column: "annotation")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_work_author_id",
                table: "work",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_slug",
                table: "work",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_status_moderation_status_published_at",
                table: "work",
                columns: new[] { "status", "moderation_status", "published_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_tags",
                table: "work",
                column: "tags")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_work_title",
                table: "work",
                column: "title")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_work_part_work_id_order",
                table: "work_part",
                columns: new[] { "work_id", "order" });

            migrationBuilder.CreateIndex(
                name: "ix_work_part_work_id_slug",
                table: "work_part",
                columns: new[] { "work_id", "slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_slug_history_old_slug",
                table: "work_slug_history",
                column: "old_slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_slug_history_work_id",
                table: "work_slug_history",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_version_work_id",
                table: "work_version",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_version_work_part_id_version_number",
                table: "work_version",
                columns: new[] { "work_part_id", "version_number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "archive_media_item");

            migrationBuilder.DropTable(
                name: "chronology_event");

            migrationBuilder.DropTable(
                name: "removed_content_tombstone");

            migrationBuilder.DropTable(
                name: "work_slug_history");

            migrationBuilder.DropTable(
                name: "work_version");

            migrationBuilder.DropTable(
                name: "work_part");

            migrationBuilder.DropTable(
                name: "work");

            migrationBuilder.DropTable(
                name: "author");
        }
    }
}
