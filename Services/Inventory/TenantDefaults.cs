using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.Services.Inventory;

/// <summary>What a new company gets at sign-up so it can add products straight away.</summary>
public static class TenantDefaults
{
    public static IEnumerable<object> InventoryFor(Guid tenantId) =>
    [
        new Warehouse { TenantId = tenantId, Code = "MAIN", Name = "Main Warehouse", IsDefault = true },
        new Unit { TenantId = tenantId, Name = "Piece", Symbol = "pcs", AllowsDecimals = false },
        new Unit { TenantId = tenantId, Name = "Box", Symbol = "box", AllowsDecimals = false },
        new Unit { TenantId = tenantId, Name = "Kilogram", Symbol = "kg", AllowsDecimals = true },
        new Unit { TenantId = tenantId, Name = "Litre", Symbol = "L", AllowsDecimals = true },
        new Unit { TenantId = tenantId, Name = "Metre", Symbol = "m", AllowsDecimals = true },
        new Unit { TenantId = tenantId, Name = "Cubic Feet", Symbol = "cft", AllowsDecimals = true },
        new Unit { TenantId = tenantId, Name = "Sheet", Symbol = "sheet", AllowsDecimals = false },
    ];
}
