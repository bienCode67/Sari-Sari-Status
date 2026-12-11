namespace ExpirationDateChecker;

/// <summary>Business owner / manager: everything the cashier can do, plus corrections, disposal, sales reports, accounts and audit log. Organised as a main menu with submenus.</summary>
public class ManagerMenu : MenuBase
{
    public ManagerMenu(UserAccount user, InventoryManager inventory, AuthService auth, ActivityLog log,
                       ReceiptService receipts)
        : base(user, inventory, auth, log, receipts) { }

    protected override string MenuTitle => "OWNER / MANAGER MENU";

    protected override IReadOnlyList<MenuItem> BuildMenu() => new List<MenuItem>
    {
        new("Inventory",               () => RunSubmenu("INVENTORY", InventoryItems()),  PauseAfter: false),
        new("Receipts",                () => RunSubmenu("RECEIPTS", ReceiptItems()),     PauseAfter: false),
        new("Add a product (new delivery)", AddProductBatch),
        new("Sales reports",           ShowSalesReport,                                  PauseAfter: false),
        new("Accounts & security",     () => RunSubmenu("ACCOUNTS & SECURITY", AccountItems()), PauseAfter: false),
    };

    private List<MenuItem> InventoryItems() => new()
    {
        new("View all stock",             ViewAllStock),
        new("View stock (FIFO order)",    ViewStockFifo),
        new("Search product / batch",     SearchProduct),
        new("Expiration warnings",        ShowExpirationWarnings),
        new("Correct a batch quantity",   UpdateBatchQuantity),
        new("Remove expired stock",       RemoveExpiredStock),
    };

    private List<MenuItem> ReceiptItems() => new()
    {
        new("Validate customer receipts", ValidateReceipts),
        new("View validated receipts",    ViewValidatedReceipts, PauseAfter: false),
        new("Look up a receipt",          LookupReceipt),
    };

    private List<MenuItem> AccountItems() => new()
    {
        new("Manage user accounts",       ManageAccounts, PauseAfter: false),
        new("View activity log",          ViewActivityLog),
        new("Change my password",         ChangeOwnPassword),
    };

    // ---------- Manager-only: receipts ----------

    /// <summary>
    /// Lists every receipt a cashier has validated (newest first), with who validated it and when.
    /// The manager can open any of them or narrow the list to one cashier.
    /// </summary>
    private void ViewValidatedReceipts()
    {
        string? cashier = null;

        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner("VALIDATED RECEIPTS");

            var validated = Receipts.GetValidated(cashier);
            ReceiptPrinter.PrintValidatedList(validated, cashier is null
                ? "Validated receipts (most recent first)"
                : $"Receipts validated by '{cashier}' (most recent first)");

            Console.WriteLine();
            Console.WriteLine("  1. Open a receipt");
            Console.WriteLine("  2. Show only one cashier's receipts");
            Console.WriteLine("  3. Show all validated receipts");
            Console.WriteLine("  0. Back");
            Console.WriteLine();

            int choice = ConsoleInput.ReadMenuChoice(0, 3);
            if (choice == 0) return;

            switch (choice)
            {
                case 1:
                    if (validated.Count == 0)
                    {
                        ConsoleUi.Warn("There are no receipts to open.");
                        break;
                    }
                    int pick = ConsoleInput.ReadMenuChoice(0, validated.Count, "Receipt to open (0 = cancel)");
                    if (pick == 0) continue;
                    ConsoleUi.Clear();
                    ConsoleUi.Banner("RECEIPT");
                    ReceiptPrinter.Print(validated[pick - 1]);
                    break;

                case 2:
                    ConsoleUi.Clear();
                    ConsoleUi.Banner("RECEIPTS BY CASHIER");
                    var names = Receipts.GetValidated().Select(r => r.ValidatedBy).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (names.Count > 0) ConsoleUi.Info($"Validated by: {string.Join(", ", names)}");
                    string entered = ConsoleInput.ReadRequiredText("Cashier username");
                    if (Receipts.GetValidated(entered).Count == 0)
                    {
                        ConsoleUi.Warn($"'{entered}' has not validated any receipts.");
                        break;
                    }
                    cashier = entered.Trim();
                    continue;

                case 3:
                    cashier = null;
                    continue;
            }

            ConsoleUi.Pause();
        }
    }

    /// <summary>Sales report for a chosen day, month or year, counted from validated receipts.</summary>
    private void ShowSalesReport()
    {
        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner("SALES REPORT");
            Console.WriteLine("  1. Daily report");
            Console.WriteLine("  2. Monthly report");
            Console.WriteLine("  3. Yearly report");
            Console.WriteLine("  0. Back");
            Console.WriteLine();

            int choice = ConsoleInput.ReadMenuChoice(0, 3);
            if (choice == 0) return;

            var period = (ReportPeriod)(choice - 1);

            // Clear the menu so the date question stands on its own clean screen.
            ConsoleUi.Clear();
            ConsoleUi.Banner(period switch
            {
                ReportPeriod.Day => "DAILY SALES REPORT",
                ReportPeriod.Month => "MONTHLY SALES REPORT",
                _ => "YEARLY SALES REPORT"
            });
            string prompt = period switch
            {
                ReportPeriod.Day => "Date",
                ReportPeriod.Month => "Any date in the month",
                _ => "Any date in the year"
            };
            DateTime anchor = ConsoleInput.ReadDate(prompt, DateTime.Today);

            // Clear again so only the report itself is on screen.
            ConsoleUi.Clear();
            SalesReport.Show(Receipts, period, anchor);
            Console.WriteLine();
            ConsoleUi.Pause();
        }
    }

    // ---------- Manager-only: inventory ----------

    private void UpdateBatchQuantity()
    {
        var all = Inventory.GetAllBatches();
        DisplayBatches(all, "Current stock");
        if (all.Count == 0) return;
        Console.WriteLine();

        string batchNumber = ConsoleInput.ReadRequiredText("Batch number to correct");
        var batch = all.FirstOrDefault(b => b.BatchNumber.Equals(batchNumber, StringComparison.OrdinalIgnoreCase));
        if (batch is null)
        {
            ConsoleUi.Error("No batch with that number.");
            return;
        }

        int oldQuantity = batch.Quantity;
        int newQuantity = ConsoleInput.ReadInt($"New quantity for {batch.ProductName} (currently {oldQuantity}; 0 removes the batch)", 0);

        if (newQuantity == 0 && !ConsoleInput.Confirm("Quantity 0 will remove this batch. Continue?")) return;

        if (Inventory.UpdateQuantity(batch.BatchNumber, newQuantity))
        {
            ConsoleUi.Success(newQuantity == 0 ? "Batch removed." : "Quantity updated.");
            Log.Write(CurrentUser, $"Corrected batch {batch.BatchNumber} ({batch.ProductName}): {oldQuantity} -> {newQuantity}");
        }
        else
        {
            ConsoleUi.Error("The quantity could not be updated.");
        }
    }

    private void RemoveExpiredStock()
    {
        var expired = Inventory.GetExpiredBatches();
        if (expired.Count == 0)
        {
            ConsoleUi.Success("There is no expired stock.");
            return;
        }

        DisplayBatches(expired, "Expired stock to be removed");
        Console.WriteLine();
        if (!ConsoleInput.Confirm($"Permanently remove these {expired.Count} batch(es)?")) return;

        string detail = string.Join(", ", expired.Select(b => $"{b.BatchNumber} ({b.Quantity} x {b.ProductName})"));
        int removed = Inventory.RemoveExpiredStock();

        ConsoleUi.Success($"Removed {removed} expired batch(es).");
        Log.Write(CurrentUser, $"Removed {removed} expired batch(es): {detail}");
    }

    // ---------- Manager-only: accounts & audit ----------

    private void ManageAccounts()
    {
        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner("MANAGE USER ACCOUNTS");
            ShowUsers();
            Console.WriteLine();
            Console.WriteLine("  1. Create account");
            Console.WriteLine("  2. Reset a password");
            Console.WriteLine("  3. Delete account");
            Console.WriteLine("  0. Back");
            Console.WriteLine();

            int choice = ConsoleInput.ReadMenuChoice(0, 3);
            if (choice == 0) return;

            ConsoleUi.Clear();
            ConsoleUi.Banner(choice switch { 1 => "CREATE ACCOUNT", 2 => "RESET A PASSWORD", _ => "DELETE ACCOUNT" });
            if (choice != 1) { ShowUsers(); Console.WriteLine(); }   // handy when picking which account
            try
            {
                switch (choice)
                {
                    case 1: CreateAccount(); break;
                    case 2: ResetPassword(); break;
                    case 3: DeleteAccount(); break;
                }
            }
            catch (Exception ex) { ConsoleUi.Error($"Something went wrong: {ex.Message}"); }

            ConsoleUi.Pause();
        }
    }

    private void ShowUsers()
    {
        var rows = Auth.GetAll()
            .Select(u => new TableRow(new[]
            {
                u.Username,
                u.FullName,
                u.RoleDisplayName,
                u.MustChangePassword ? "Yes" : "No"
            }, ReferenceEquals(u, CurrentUser) ? (ConsoleColor?)ConsoleColor.Cyan : null))
            .ToList();

        TablePrinter.Print(new[] { "Username", "Full Name", "Role", "Must Change Pwd" }, rows);
    }

    private void CreateAccount()
    {
        string username = ConsoleInput.ReadRequiredText("New username");
        string fullName = ConsoleInput.ReadRequiredText("Full name");

        Console.WriteLine("  1. Cashier / Office Employee");
        Console.WriteLine("  2. Business Owner / Manager");
        var role = ConsoleInput.ReadMenuChoice(1, 2, "Role") == 2 ? UserRole.Manager : UserRole.Cashier;

        string password = ReadNewPasswordTwice("Temporary password");
        if (password.Length == 0) return;

        var result = Auth.CreateUser(username, fullName, password, role);
        Report(result);
        if (result.Success) Log.Write(CurrentUser, $"Created {role} account '{username.Trim()}'");
    }

    private void ResetPassword()
    {
        string username = ConsoleInput.ReadRequiredText("Username to reset");
        string password = ReadNewPasswordTwice("New temporary password");
        if (password.Length == 0) return;

        var result = Auth.ResetPassword(username, password);
        Report(result);
        if (result.Success) Log.Write(CurrentUser, $"Reset password of '{username.Trim()}'");
    }

    private void DeleteAccount()
    {
        string username = ConsoleInput.ReadRequiredText("Username to delete");
        if (!ConsoleInput.Confirm($"Delete account '{username}'?")) return;

        var result = Auth.DeleteUser(username, CurrentUser);
        Report(result);
        if (result.Success) Log.Write(CurrentUser, $"Deleted account '{username.Trim()}'");
    }

    private void ViewActivityLog()
    {
        var entries = Log.ReadLast(50);
        if (entries.Count == 0)
        {
            ConsoleUi.Info("No activity recorded yet.");
            return;
        }

        ConsoleUi.WriteColored($"Last {entries.Count} actions (newest first)", ConsoleColor.White);
        Console.WriteLine();
        foreach (var line in entries) Console.WriteLine(line);
    }

    // ---------- helpers ----------

    /// <summary>Returns the password, or an empty string if the two entries did not match.</summary>
    private static string ReadNewPasswordTwice(string label)
    {
        Console.Write($"{label}: ");
        string first = ConsoleInput.ReadPassword();
        Console.Write("Confirm password: ");
        string second = ConsoleInput.ReadPassword();

        if (first != second)
        {
            ConsoleUi.Error("Passwords do not match. Nothing was changed.");
            return "";
        }
        return first;
    }

    private static void Report(OperationResult result)
    {
        if (result.Success) ConsoleUi.Success(result.Message);
        else ConsoleUi.Error(result.Message);
    }
}
