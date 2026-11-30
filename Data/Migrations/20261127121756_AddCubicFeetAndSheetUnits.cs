using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClearwaterERP.Api.Data.Migrations
{
    /// <summary>
    /// Backfills the "Cubic Feet" (cft) and "Sheet" units, added to TenantDefaults, into existing
    /// tenants. A tenant is skipped for a unit when it already has one with the same symbol or
    /// name (units are unique per tenant by name).
    /// </summary>
    public partial class AddCubicFeetAndSheetUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO units (id, tenant_id, name, symbol, allows_decimals, created_at)
                SELECT gen_random_uuid(), t.id, d.name, d.symbol, d.allows_decimals, now()
                FROM tenants t
                CROSS JOIN (VALUES
                    ('Cubic Feet', 'cft', true),
                    ('Sheet', 'sheet', false)
                ) AS d(name, symbol, allows_decimals)
                WHERE NOT EXISTS (
                    SELECT 1 FROM units u
                    WHERE u.tenant_id = t.id
                      AND (lower(u.symbol) = lower(d.symbol) OR lower(u.name) = lower(d.name))
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only removes these units where no product uses them.
            migrationBuilder.Sql("""
                DELETE FROM units u
                WHERE (u.name, u.symbol) IN (('Cubic Feet', 'cft'), ('Sheet', 'sheet'))
                  AND NOT EXISTS (SELECT 1 FROM products p WHERE p.unit_id = u.id);
                """);
        }
    }
}
