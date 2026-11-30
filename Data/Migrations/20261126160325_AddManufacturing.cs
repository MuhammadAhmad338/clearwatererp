using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClearwaterERP.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddManufacturing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bills_of_materials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    output_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    labour_cost_per_unit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    overhead_cost_per_unit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bills_of_materials", x => x.id);
                    table.CheckConstraint("ck_bills_of_materials_costs", "labour_cost_per_unit >= 0 AND overhead_cost_per_unit >= 0");
                    table.CheckConstraint("ck_bills_of_materials_output", "output_quantity > 0");
                    table.ForeignKey(
                        name: "fk_bills_of_materials_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bills_of_materials_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_of_materials_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bill_of_materials_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    component_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    wastage_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bill_of_materials_lines", x => x.id);
                    table.CheckConstraint("ck_bill_of_materials_lines_quantity", "quantity > 0");
                    table.CheckConstraint("ck_bill_of_materials_lines_wastage", "wastage_percent BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "fk_bill_of_materials_lines_bills_of_materials_bill_of_material",
                        column: x => x.bill_of_materials_id,
                        principalTable: "bills_of_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_bill_of_materials_lines_products_component_id",
                        column: x => x.component_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bill_of_materials_lines_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bill_of_materials_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    raw_material_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wip_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    finished_goods_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    planned_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    produced_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    labour_cost_per_unit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    overhead_cost_per_unit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    output_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_production_orders", x => x.id);
                    table.CheckConstraint("ck_production_orders_quantity", "planned_quantity > 0 AND produced_quantity >= 0");
                    table.ForeignKey(
                        name: "fk_production_orders_bills_of_materials_bill_of_materials_id",
                        column: x => x.bill_of_materials_id,
                        principalTable: "bills_of_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_production_orders_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_sales_orders_sales_order_id",
                        column: x => x.sales_order_id,
                        principalTable: "sales_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_warehouses_finished_goods_warehouse_id",
                        column: x => x.finished_goods_warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_warehouses_raw_material_warehouse_id",
                        column: x => x.raw_material_warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_orders_warehouses_wip_warehouse_id",
                        column: x => x.wip_warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    entry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    output_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_production_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_production_entries_production_orders_production_order_id",
                        column: x => x.production_order_id,
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_production_entries_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_order_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    component_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity_per_unit = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    wastage_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    issued_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    issued_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    returned_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    returned_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    consumed_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    consumed_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    written_off_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    written_off_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_production_order_lines", x => x.id);
                    table.CheckConstraint("ck_production_order_lines_quantities", "quantity_per_unit > 0 AND issued_quantity >= 0 AND returned_quantity >= 0 AND consumed_quantity >= 0 AND written_off_quantity >= 0 AND returned_quantity + consumed_quantity + written_off_quantity <= issued_quantity");
                    table.ForeignKey(
                        name: "fk_production_order_lines_production_orders_production_order_id",
                        column: x => x.production_order_id,
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_production_order_lines_products_component_id",
                        column: x => x.component_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_order_lines_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_entry_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    component_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_production_entry_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_production_entry_lines_production_entries_production_entry_",
                        column: x => x.production_entry_id,
                        principalTable: "production_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_production_entry_lines_production_order_lines_production_or",
                        column: x => x.production_order_line_id,
                        principalTable: "production_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_entry_lines_products_component_id",
                        column: x => x.component_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_production_entry_lines_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bill_of_materials_lines_bill_of_materials_id",
                table: "bill_of_materials_lines",
                column: "bill_of_materials_id");

            migrationBuilder.CreateIndex(
                name: "ix_bill_of_materials_lines_component_id",
                table: "bill_of_materials_lines",
                column: "component_id");

            migrationBuilder.CreateIndex(
                name: "ix_bill_of_materials_lines_tenant_id",
                table: "bill_of_materials_lines",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_bills_of_materials_one_default",
                table: "bills_of_materials",
                columns: new[] { "tenant_id", "product_id" },
                unique: true,
                filter: "is_default");

            migrationBuilder.CreateIndex(
                name: "ix_bills_of_materials_product_id",
                table: "bills_of_materials",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_bills_of_materials_tenant_id",
                table: "bills_of_materials",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_bills_of_materials_tenant_id_code",
                table: "bills_of_materials",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bills_of_materials_tenant_id_product_id",
                table: "bills_of_materials",
                columns: new[] { "tenant_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ix_production_entries_production_order_id",
                table: "production_entries",
                column: "production_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_entries_tenant_id",
                table: "production_entries",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_entries_tenant_id_production_order_id_entry_date",
                table: "production_entries",
                columns: new[] { "tenant_id", "production_order_id", "entry_date" });

            migrationBuilder.CreateIndex(
                name: "ix_production_entry_lines_component_id",
                table: "production_entry_lines",
                column: "component_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_entry_lines_production_entry_id",
                table: "production_entry_lines",
                column: "production_entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_entry_lines_production_order_line_id",
                table: "production_entry_lines",
                column: "production_order_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_entry_lines_tenant_id",
                table: "production_entry_lines",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_order_lines_component_id",
                table: "production_order_lines",
                column: "component_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_order_lines_production_order_id",
                table: "production_order_lines",
                column: "production_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_order_lines_tenant_id",
                table: "production_order_lines",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_bill_of_materials_id",
                table: "production_orders",
                column: "bill_of_materials_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_finished_goods_warehouse_id",
                table: "production_orders",
                column: "finished_goods_warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_product_id",
                table: "production_orders",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_raw_material_warehouse_id",
                table: "production_orders",
                column: "raw_material_warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_sales_order_id",
                table: "production_orders",
                column: "sales_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_tenant_id",
                table: "production_orders",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_tenant_id_number",
                table: "production_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_tenant_id_sales_order_id",
                table: "production_orders",
                columns: new[] { "tenant_id", "sales_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_tenant_id_status_start_date",
                table: "production_orders",
                columns: new[] { "tenant_id", "status", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_production_orders_wip_warehouse_id",
                table: "production_orders",
                column: "wip_warehouse_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bill_of_materials_lines");

            migrationBuilder.DropTable(
                name: "production_entry_lines");

            migrationBuilder.DropTable(
                name: "production_entries");

            migrationBuilder.DropTable(
                name: "production_order_lines");

            migrationBuilder.DropTable(
                name: "production_orders");

            migrationBuilder.DropTable(
                name: "bills_of_materials");
        }
    }
}
