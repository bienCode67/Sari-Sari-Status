namespace ExpirationDateChecker;

/// <summary>
/// Cashier / office employee: looks at stock and handles customer receipts.
/// Validating a receipt is what subtracts the items from the inventory.
/// No deliveries, no corrections, no accounts, no password changes (the manager handles those).
/// </summary>
public class CashierMenu : MenuBase
{
    public CashierMenu(UserAccount user, InventoryManager inventory, AuthService auth, ActivityLog log,
                       ReceiptService receipts)
        : base(user, inventory, auth, log, receipts) { }

    protected override string MenuTitle => "CASHIER / OFFICE MENU";

    protected override IReadOnlyList<MenuItem> BuildMenu() => new List<MenuItem>
    {
        new("View all stock",              ViewAllStock),
        new("View stock (FIFO order)",     ViewStockFifo),
        new("Search product / batch",      SearchProduct),
        new("Expiration warnings",         ShowExpirationWarnings),
        new("Validate customer receipts",  ValidateReceipts),
        new("Look up a receipt",           LookupReceipt),
    };
}
