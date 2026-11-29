using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClearwaterERP.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "products",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Backfill stock products (services stay null):
            //   has its own BOM → FinishedGood; else used as a BOM component → RawMaterial; else TradingGood.
            migrationBuilder.Sql("""
                UPDATE products p
                SET kind = CASE
                    WHEN EXISTS (SELECT 1 FROM bills_of_materials b
                                 WHERE b.product_id = p.id AND b.tenant_id = p.tenant_id) THEN 'FinishedGood'
                    WHEN EXISTS (SELECT 1 FROM bill_of_materials_lines l
                                 WHERE l.component_id = p.id AND l.tenant_id = p.tenant_id) THEN 'RawMaterial'
                    ELSE 'TradingGood'
                END
                WHERE p.type = 'Stock';
                """);

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_kind",
                table: "products",
                columns: new[] { "tenant_id", "kind" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_products_tenant_id_kind",
                table: "products");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "products");
        }
    }
}
