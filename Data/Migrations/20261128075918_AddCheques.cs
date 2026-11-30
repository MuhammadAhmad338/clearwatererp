using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClearwaterERP.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCheques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cheques",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    direction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cheque_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bank_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    branch_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cheque_date = table.Column<DateOnly>(type: "date", nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    deposit_account = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    deposited_on = table.Column<DateOnly>(type: "date", nullable: true),
                    cleared_on = table.Column<DateOnly>(type: "date", nullable: true),
                    bounced_on = table.Column<DateOnly>(type: "date", nullable: true),
                    bounce_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    bounce_count = table.Column<int>(type: "integer", nullable: false),
                    cancelled_on = table.Column<DateOnly>(type: "date", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cheques", x => x.id);
                    table.CheckConstraint("ck_cheques_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_cheques_parties_party_id",
                        column: x => x.party_id,
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cheques_payments_payment_id",
                        column: x => x.payment_id,
                        principalTable: "payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cheques_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cheque_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cheque_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    event_date = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cheque_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_cheque_events_cheques_cheque_id",
                        column: x => x.cheque_id,
                        principalTable: "cheques",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cheque_events_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cheque_events_cheque_id",
                table: "cheque_events",
                column: "cheque_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheque_events_tenant_id",
                table: "cheque_events",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheque_events_tenant_id_cheque_id",
                table: "cheque_events",
                columns: new[] { "tenant_id", "cheque_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_party_id",
                table: "cheques",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_payment_id",
                table: "cheques",
                column: "payment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cheques_tenant_id",
                table: "cheques",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_tenant_id_cheque_number",
                table: "cheques",
                columns: new[] { "tenant_id", "cheque_number" });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_tenant_id_direction_status_cheque_date",
                table: "cheques",
                columns: new[] { "tenant_id", "direction", "status", "cheque_date" });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_tenant_id_number",
                table: "cheques",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cheques_tenant_id_party_id",
                table: "cheques",
                columns: new[] { "tenant_id", "party_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cheque_events");

            migrationBuilder.DropTable(
                name: "cheques");
        }
    }
}
