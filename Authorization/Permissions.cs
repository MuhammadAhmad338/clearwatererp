namespace ClearwaterERP.Api.Authorization;

/// <summary>
/// Every permission key in the system. Add new keys here as modules are built
/// (e.g. "sales.invoices.create"), and add them to <see cref="All"/>.
/// The Owner role picks up new keys automatically.
/// </summary>
public static class Permissions
{
    public const string TenantManage = "tenant.manage";

    public const string UsersView = "users.view";
    public const string UsersManage = "users.manage";

    public const string RolesView = "roles.view";
    public const string RolesManage = "roles.manage";

    /// <summary>See products, categories, units, warehouses, stock levels and the stock ledger.</summary>
    public const string InventoryView = "inventory.view";
    /// <summary>Create and edit products, categories, units and warehouses.</summary>
    public const string InventoryManage = "inventory.manage";
    /// <summary>Post opening stock and stock adjustments (counts, damage, losses).</summary>
    public const string StockAdjust = "stock.adjust";
    /// <summary>Move stock between warehouses.</summary>
    public const string StockTransfer = "stock.transfer";

    public const string CustomersView = "customers.view";
    public const string CustomersManage = "customers.manage";
    /// <summary>Record and void customer receipts, and adjust customer balances.</summary>
    public const string CustomersPayments = "customers.payments";

    public const string SuppliersView = "suppliers.view";
    public const string SuppliersManage = "suppliers.manage";
    /// <summary>Record and void supplier payments, and adjust supplier balances.</summary>
    public const string SuppliersPayments = "suppliers.payments";

    /// <summary>See purchase orders, bills and returns.</summary>
    public const string PurchasesView = "purchases.view";
    /// <summary>Create and edit purchase orders and draft bills.</summary>
    public const string PurchasesManage = "purchases.manage";
    /// <summary>Post and void bills and record returns: the actions that change stock and supplier balances.</summary>
    public const string PurchasesPost = "purchases.post";

    public static readonly IReadOnlyList<string> All =
    [
        TenantManage,
        UsersView,
        UsersManage,
        RolesView,
        RolesManage,
        InventoryView,
        InventoryManage,
        StockAdjust,
        StockTransfer,
        CustomersView,
        CustomersManage,
        CustomersPayments,
        SuppliersView,
        SuppliersManage,
        SuppliersPayments,
        PurchasesView,
        PurchasesManage,
        PurchasesPost,
    ];

    public const string ClaimType = "permission";
}
