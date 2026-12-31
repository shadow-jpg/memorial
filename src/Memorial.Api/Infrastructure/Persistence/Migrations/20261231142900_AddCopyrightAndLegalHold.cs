using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Memorial.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCopyrightAndLegalHold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "copyright_case",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    public_case_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    case_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resolution = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    jurisdiction_profile = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    claimant_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    claimant_email_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    access_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    email_confirmation_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    email_confirmation_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    claimant_public_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    requires_enhanced_review = table.Column<bool>(type: "boolean", nullable: false),
                    spam_signal = table.Column<bool>(type: "boolean", nullable: false),
                    abuse_flag = table.Column<bool>(type: "boolean", nullable: false),
                    abuse_flag_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    last_decision_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    author_notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_copyright_case", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "staff_command_record",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    response_json = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_command_record", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "case_appeal",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appeal_side = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    appellant_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    original_reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assigned_reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolution_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_appeal", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_appeal_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_declaration",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    signature = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_declaration", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_declaration_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    public_summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    internal_detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_event", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_event_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_message",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    author_label = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_message", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_message_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_party",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    public_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    encrypted_email = table.Column<string>(type: "text", nullable: false),
                    encrypted_phone = table.Column<string>(type: "text", nullable: true),
                    encrypted_address = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_party", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_party_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_target",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    work_slug_at_filing = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    block_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    media_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    normalized_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    fragment_description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    content_snapshot = table.Column<string>(type: "text", nullable: false),
                    content_snapshot_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    visibility_state_at_filing = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    linked_moratorium_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_target", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_target_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "claimed_work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    author = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    first_publication_source = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    rights_basis = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    registration_info = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    license_info = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_claimed_work", x => x.id);
                    table.ForeignKey(
                        name: "fk_claimed_work_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "confirmed_infringement_record",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reversed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reversed_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_confirmed_infringement_record", x => x.id);
                    table.ForeignKey(
                        name: "fk_confirmed_infringement_record_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "counter_notice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    objection_text = table.Column<string>(type: "text", nullable: false),
                    is_dmca_counter_notice = table.Column<bool>(type: "boolean", nullable: false),
                    dmca_declarations_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    penalty_of_perjury_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    jurisdiction_consent_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    signature = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    encrypted_contact_email = table.Column<string>(type: "text", nullable: true),
                    share_with_claimant = table.Column<bool>(type: "boolean", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    forwarded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    earliest_reinstatement_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    latest_reinstatement_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_counter_notice", x => x.id);
                    table.ForeignKey(
                        name: "fk_counter_notice_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "court_action",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reported_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_reason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_court_action", x => x.id);
                    table.ForeignKey(
                        name: "fk_court_action_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "evidence_item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    content_type = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    external_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    uploaded_by_side = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scan_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    shared_with_other_party = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_evidence_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_evidence_item_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "legal_hold",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    basis = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    territory = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    review_by = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    lifted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lifted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    lift_reason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_legal_hold", x => x.id);
                    table.ForeignKey(
                        name: "fk_legal_hold_copyright_case_case_id",
                        column: x => x.case_id,
                        principalTable: "copyright_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_case_appeal_case_id_appeal_side_status",
                table: "case_appeal",
                columns: new[] { "case_id", "appeal_side", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_case_appeal_status_created_at",
                table: "case_appeal",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_case_declaration_case_id",
                table: "case_declaration",
                column: "case_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_case_event_case_id_created_at_id",
                table: "case_event",
                columns: new[] { "case_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_case_message_case_id_created_at_id",
                table: "case_message",
                columns: new[] { "case_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_case_party_case_id_role",
                table: "case_party",
                columns: new[] { "case_id", "role" });

            migrationBuilder.CreateIndex(
                name: "ix_case_party_user_id",
                table: "case_party",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_target_case_id_created_at_id",
                table: "case_target",
                columns: new[] { "case_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_case_target_target_type_target_id_action",
                table: "case_target",
                columns: new[] { "target_type", "target_id", "action" });

            migrationBuilder.CreateIndex(
                name: "ix_case_target_work_id",
                table: "case_target",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_target_work_part_id",
                table: "case_target",
                column: "work_part_id");

            migrationBuilder.CreateIndex(
                name: "ix_claimed_work_case_id",
                table: "claimed_work",
                column: "case_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_confirmed_infringement_record_case_id_user_id",
                table: "confirmed_infringement_record",
                columns: new[] { "case_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_confirmed_infringement_record_user_id_reversed_at",
                table: "confirmed_infringement_record",
                columns: new[] { "user_id", "reversed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_copyright_case_case_status_created_at",
                table: "copyright_case",
                columns: new[] { "case_status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_copyright_case_claimant_email_hash",
                table: "copyright_case",
                column: "claimant_email_hash");

            migrationBuilder.CreateIndex(
                name: "ix_copyright_case_idempotency_key",
                table: "copyright_case",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_copyright_case_public_case_number",
                table: "copyright_case",
                column: "public_case_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_counter_notice_case_id",
                table: "counter_notice",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_counter_notice_status_earliest_reinstatement_date",
                table: "counter_notice",
                columns: new[] { "status", "earliest_reinstatement_date" });

            migrationBuilder.CreateIndex(
                name: "ix_court_action_case_id_resolved_at",
                table: "court_action",
                columns: new[] { "case_id", "resolved_at" });

            migrationBuilder.CreateIndex(
                name: "ix_evidence_item_case_id_created_at",
                table: "evidence_item",
                columns: new[] { "case_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_legal_hold_case_id_lifted_at",
                table: "legal_hold",
                columns: new[] { "case_id", "lifted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_legal_hold_target_type_target_id_lifted_at",
                table: "legal_hold",
                columns: new[] { "target_type", "target_id", "lifted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_legal_hold_work_id",
                table: "legal_hold",
                column: "work_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_command_record_case_id",
                table: "staff_command_record",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_command_record_user_id_idempotency_key",
                table: "staff_command_record",
                columns: new[] { "user_id", "idempotency_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_appeal");

            migrationBuilder.DropTable(
                name: "case_declaration");

            migrationBuilder.DropTable(
                name: "case_event");

            migrationBuilder.DropTable(
                name: "case_message");

            migrationBuilder.DropTable(
                name: "case_party");

            migrationBuilder.DropTable(
                name: "case_target");

            migrationBuilder.DropTable(
                name: "claimed_work");

            migrationBuilder.DropTable(
                name: "confirmed_infringement_record");

            migrationBuilder.DropTable(
                name: "counter_notice");

            migrationBuilder.DropTable(
                name: "court_action");

            migrationBuilder.DropTable(
                name: "evidence_item");

            migrationBuilder.DropTable(
                name: "legal_hold");

            migrationBuilder.DropTable(
                name: "staff_command_record");

            migrationBuilder.DropTable(
                name: "copyright_case");
        }
    }
}
