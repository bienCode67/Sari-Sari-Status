namespace ExpirationDateChecker;

public record MenuItem(string Label, Action Handler, bool PauseAfter = true);

/// <summary>Menu loop + the actions that BOTH roles are allowed to use.</summary>
public abstract class MenuBase
{
    protected readonly UserAccount CurrentUser;
    protected readonly InventoryManager Inventory;
    protected readonly AuthService Auth;
    protected readonly ActivityLog Log;
    protected readonly ReceiptService Receipts;

    protected MenuBase(UserAccount user, InventoryManager inventory, AuthService auth, ActivityLog log,
                       ReceiptService receipts)
    {
        Receipts = receipts;
        CurrentUser = user;
        Inventory = inventory;
        Auth = auth;
        Log = log;
    }

    protected abstract string MenuTitle { get; }

    protected virtual string MenuSubtitle => $"Logged in: {CurrentUser.FullName} - {CurrentUser.RoleDisplayName}";
    protected virtual string ExitLabel => "Log out";

    /// <summary>Called when the user picks the exit option; return false to stay in the menu.</summary>
    protected virtual bool ConfirmExit() => true;
    protected abstract IReadOnlyList<MenuItem> BuildMenu();

    public void Run()
    {
        var items = BuildMenu();

        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner(MenuTitle, MenuSubtitle);
            ShowStockAlert();

            for (int i = 0; i < items.Count; i++)
                Console.WriteLine($"  {i + 1,2}. {items[i].Label}");
            Console.WriteLine($"   0. {ExitLabel}");
            Console.WriteLine();

            int choice = ConsoleInput.ReadMenuChoice(0, items.Count);
            if (choice == 0)
            {
                if (ConfirmExit()) return;
                continue;
            }

            var item = items[choice - 1];
            ConsoleUi.Clear();
            ConsoleUi.Banner(item.Label.ToUpperInvariant());

            try { item.Handler(); }
            catch (Exception ex) { ConsoleUi.Error($"Something went wrong: {ex.Message}"); }

            if (item.PauseAfter) ConsoleUi.Pause();
        }
    }

    /// <summary>A second-level menu: lists the items, runs the chosen one, and returns to the caller on 0.</summary>
    protected void RunSubmenu(string title, IReadOnlyList<MenuItem> items)
    {
        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner(title, MenuSubtitle);

            for (int i = 0; i < items.Count; i++)
                Console.WriteLine($"  {i + 1,2}. {items[i].Label}");
            Console.WriteLine("   0. Back to main menu");
            Console.WriteLine();

            int choice = ConsoleInput.ReadMenuChoice(0, items.Count);
            if (choice == 0) return;

            var item = items[choice - 1];
            ConsoleUi.Clear();
            ConsoleUi.Banner(item.Label.ToUpperInvariant());

            try { item.Handler(); }
            catch (Exception ex) { ConsoleUi.Error($"Something went wrong: {ex.Message}"); }

            if (item.PauseAfter) ConsoleUi.Pause();
        }
    }

    // ---------- Actions shared by both roles ----------

    protected void ViewAllStock() =>
        DisplayBatches(Inventory.GetAllBatches(), "All stock (A-Z)");

    protected void ViewStockFifo() =>
        DisplayBatches(Inventory.GetBatchesFIFO(), "Stock in FIFO order (oldest delivery first)");

    protected void ShowExpirationWarnings()
    {
        var expired = Inventory.GetExpiredBatches();
        var expiring = Inventory.GetExpiringBatches(AppSettings.WarningDays);

        if (expired.Count == 0 && expiring.Count == 0)
        {
            ConsoleUi.Success($"No expired batches and nothing expiring within {AppSettings.WarningDays} days.");
            return;
        }

        if (expired.Count > 0)
        {
            DisplayBatches(expired, "EXPIRED - must not be sold");
            Console.WriteLine();
        }
        if (expiring.Count > 0)
            DisplayBatches(expiring, $"Expiring within {AppSettings.WarningDays} days");
    }

    protected void SearchProduct()
    {
        string keyword = ConsoleInput.ReadRequiredText("Search (product name or batch number)");
        var results = Inventory.Search(keyword);
        Console.WriteLine();
        if (results.Count == 0) ConsoleUi.Warn($"No stock matches '{keyword}'.");
        else DisplayBatches(results, $"Results for '{keyword}'");
    }

    protected void AddProductBatch()
    {
        string name = ConsoleInput.ReadRequiredText("Product name");

        string batchNumber;
        while (true)
        {
            batchNumber = ConsoleInput.ReadRequiredText("Batch number");
            if (!Inventory.BatchNumberExists(batchNumber)) break;
            ConsoleUi.Error("That batch number already exists. Use a different one.");
        }

        int quantity = ConsoleInput.ReadInt("Quantity", 1);
        decimal price = ConsoleInput.ReadPrice("Price per unit (PHP)");
        DateTime delivery = ConsoleInput.ReadDate("Delivery date", DateTime.Today);

        DateTime expiration;
        while (true)
        {
            expiration = ConsoleInput.ReadDate("Expiration date");
            if (expiration.Date < delivery.Date)
            {
                ConsoleUi.Error("Expiration date cannot be earlier than the delivery date.");
                continue;
            }
            if (expiration.Date < DateTime.Today)
            {
                ConsoleUi.Warn("That date has already passed - this batch is already expired.");
                if (!ConsoleInput.Confirm("Add it anyway?")) continue;
            }
            break;
        }

        var batch = new ProductBatch(name, batchNumber, quantity, delivery, expiration, price);
        if (Inventory.AddBatch(batch))
        {
            ConsoleUi.Success($"Added {quantity} x {batch.ProductName} (batch {batch.BatchNumber}) at {batch.UnitPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} each.");
            Log.Write(CurrentUser, $"Added batch {batch.BatchNumber}: {quantity} x {batch.ProductName} at {batch.UnitPrice:0.00} each, expires {expiration:yyyy-MM-dd}");
        }
        else
        {
            ConsoleUi.Error("The batch could not be added.");
        }
    }

    // ---------- Customer receipts: for staff (cashier and manager) ----------

    /// <summary>Opens a pending customer receipt; validating it subtracts its items from the inventory.</summary>
    protected void ValidateReceipts()
    {
        var pending = Receipts.GetPending();
        ReceiptPrinter.PrintList(pending, "Customer receipts waiting for validation");
        if (pending.Count == 0) return;
        Console.WriteLine();

        int pick = ConsoleInput.ReadMenuChoice(0, pending.Count, "Receipt to open (0 = cancel)");
        if (pick == 0) return;
        var receipt = pending[pick - 1];

        ConsoleUi.Clear();
        ConsoleUi.Banner("VALIDATE CUSTOMER RECEIPT");
        ReceiptPrinter.Print(receipt);
        Console.WriteLine();

        bool enough = true;
        foreach (var line in receipt.Lines)
        {
            int available = Inventory.GetAvailableQuantity(line.ProductName);
            if (available < line.Quantity)
            {
                enough = false;
                ConsoleUi.Warn($"Not enough stock of {line.ProductName}: the receipt needs {line.Quantity}, only {available} available.");
            }
        }
        if (enough) ConsoleUi.Info("Stock check: everything on this receipt is available.");
        Console.WriteLine();

        Console.WriteLine("  1. Validate (subtract these items from the inventory)");
        Console.WriteLine("  2. Reject this receipt (stock is not changed)");
        Console.WriteLine("  0. Back");
        Console.WriteLine();
        int choice = ConsoleInput.ReadMenuChoice(0, 2);
        if (choice == 0) return;

        ConsoleUi.Clear();
        ConsoleUi.Banner(choice == 1 ? "VALIDATE RECEIPT" : "REJECT RECEIPT");

        if (choice == 1)
        {
            if (!ConsoleInput.Confirm($"Validate {receipt.Number} and subtract {receipt.TotalUnits} unit(s) from the inventory?")) return;

            var result = Receipts.Validate(receipt, CurrentUser, Inventory);
            if (!result.Success) { ConsoleUi.Error(result.Message); return; }

            ConsoleUi.Success(result.Message);
            Log.Write(CurrentUser, $"Validated receipt {receipt.Number}: {receipt.TotalUnits} unit(s) for '{receipt.CustomerName}' " +
                                   $"({string.Join(", ", receipt.Lines.Select(l => $"{l.Quantity} x {l.ProductName}"))})");

            ShowPrintingMessage();
            ReceiptPrinter.Print(receipt);
        }
        else
        {
            if (!ConsoleInput.Confirm($"Reject {receipt.Number}?")) return;

            var result = Receipts.Reject(receipt, CurrentUser);
            if (!result.Success) { ConsoleUi.Error(result.Message); return; }

            ConsoleUi.Success(result.Message);
            Log.Write(CurrentUser, $"Rejected receipt {receipt.Number} for '{receipt.CustomerName}'");
        }
    }

    /// <summary>Just a message (nothing is actually sent to a printer).</summary>
    private static void ShowPrintingMessage()
    {
        Console.WriteLine();
        ConsoleUi.Info("Printing receipt...");
        Console.WriteLine();
    }

    /// <summary>Finds any receipt (pending, validated or rejected) by number or customer name.</summary>
    protected void LookupReceipt()
    {
        string keyword = ConsoleInput.ReadRequiredText("Receipt number or customer name");
        var results = Receipts.Search(keyword);
        Console.WriteLine();

        if (results.Count == 0)
        {
            ConsoleUi.Warn($"No receipt matches '{keyword}'.");
            return;
        }

        Receipt receipt;
        if (results.Count == 1)
        {
            receipt = results[0];
        }
        else
        {
            ReceiptPrinter.PrintList(results, $"Receipts matching '{keyword}'");
            Console.WriteLine();
            int pick = ConsoleInput.ReadMenuChoice(0, results.Count, "Receipt to open (0 = cancel)");
            if (pick == 0) return;
            receipt = results[pick - 1];
        }

        ConsoleUi.Clear();
        ConsoleUi.Banner("RECEIPT");
        ReceiptPrinter.Print(receipt);
    }

    protected void ChangeOwnPassword()
    {
        if (PasswordFlow.Change(Auth, CurrentUser, forced: false))
            Log.Write(CurrentUser, "Changed own password");
    }

    /// <summary>Prints batches as a table, colour-coded by expiry status, with totals.</summary>
    protected void DisplayBatches(IReadOnlyList<ProductBatch> batches, string title)
    {
        ConsoleUi.WriteColored(title, ConsoleColor.White);

        if (batches.Count == 0)
        {
            ConsoleUi.Info("(no batches to show)");
            return;
        }

        var headers = new[] { "#", "Product", "Batch No.", "Qty", "Price (PHP)", "Sale Price", "Delivered", "Expires", "Days Left", "Status" };
        var rightAligned = new[] { true, false, false, true, true, true, false, false, true, false };

        var rows = new List<TableRow>();
        for (int i = 0; i < batches.Count; i++)
        {
            var b = batches[i];
            var (status, color) = GetStatus(b);
            rows.Add(new TableRow(new[]
            {
                (i + 1).ToString(),
                b.ProductName,
                b.BatchNumber,
                b.Quantity.ToString(),
                b.UnitPrice > 0 ? b.UnitPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "-",
                b.UnitPrice > 0 ? b.SalePrice().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "-",
                CsvDates.ToCsv(b.DeliveryDate),
                CsvDates.ToCsv(b.ExpirationDate),
                b.DaysLeft().ToString(),
                status
            }, color));
        }

        TablePrinter.Print(headers, rows, rightAligned);
        Console.WriteLine($"{batches.Count} batch(es), {batches.Sum(b => b.Quantity)} unit(s) in total.");
    }

    protected static (string Status, ConsoleColor Color) GetStatus(ProductBatch b)
    {
        if (b.IsExpired()) return ("EXPIRED", ConsoleColor.Red);
        if (b.IsExpiringWithin(AppSettings.WarningDays)) return ($"Expiring soon (-{AppSettings.NearExpiryDiscountRate:0%})", ConsoleColor.Yellow);
        return ("OK", ConsoleColor.Green);
    }

    protected virtual void ShowStockAlert()
    {
        int expired = Inventory.GetExpiredBatches().Count;
        int expiring = Inventory.GetExpiringBatches(AppSettings.WarningDays).Count;

        if (expired > 0)
            ConsoleUi.Warn($"{expired} expired batch(es) in stock!");
        if (expiring > 0)
            ConsoleUi.Warn($"{expiring} batch(es) expiring within {AppSettings.WarningDays} days.");
        int pendingReceipts = Receipts.GetPending().Count;
        if (pendingReceipts > 0)
            ConsoleUi.Warn($"{pendingReceipts} customer receipt(s) waiting for validation.");

        if (expired > 0 || expiring > 0 || pendingReceipts > 0)
            Console.WriteLine();
    }
}
