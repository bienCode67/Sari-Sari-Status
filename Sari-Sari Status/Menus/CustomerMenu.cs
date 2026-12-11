namespace ExpirationDateChecker;

/// <summary>
/// Customer (no account, no password): can look at what is in stock, search by product or batch number,
/// fill a cart, and check out by typing their name, which produces a unique receipt for the cashier to validate.
/// No access to deliveries, accounts or the audit log.
/// </summary>
public class CustomerMenu : MenuBase
{
    private readonly CartStore _carts;

    public CustomerMenu(UserAccount user, InventoryManager inventory, AuthService auth, ActivityLog log,
                        CartStore carts, ReceiptService receipts)
        : base(user, inventory, auth, log, receipts)
    {
        _carts = carts;
    }

    protected override string MenuTitle => "CUSTOMER MENU";

    protected override IReadOnlyList<MenuItem> BuildMenu() => new List<MenuItem>
    {
        new("View inventory",                ViewInventory),
        new("Popular products (top 5 this year)", ShowPopular),
        new("Search by product or batch no.", SearchInventory),
        new("Add a product to my cart",      AddToCart),
        new("View my cart",                  ViewCart),
        new("Remove an item from my cart",   RemoveFromCart),
        new("Check out and get my receipt",  Checkout),
        new("Check my receipt",              CheckMyReceipt),
    };

    protected override string MenuSubtitle => "Welcome! Browse, fill your cart and get your receipt.";
    protected override string ExitLabel => "Finish (back to the welcome screen)";

    protected override bool ConfirmExit() =>
        _carts.GetItems(CurrentUser.Username).Count == 0 ||
        ConsoleInput.Confirm("Your cart still has items and will be emptied. Leave anyway?");

    /// <summary>The expiry status is shown in the stock table itself, so no staff-style alert banner here.</summary>
    protected override void ShowStockAlert() { }

    // ---------- Browsing ----------

    private void ViewInventory()
    {
        ShowPopular();
        Console.WriteLine();
        ShowProducts(Inventory.GetAvailableBatches(), "Available stock");
    }

    private void SearchInventory()
    {
        string keyword = ConsoleInput.ReadRequiredText("Search (product name or batch number)");
        var results = Inventory.SearchAvailableBatches(keyword);

        Console.WriteLine();
        if (results.Count == 0) ConsoleUi.Warn($"No available product or batch matches '{keyword}'.");
        else ShowProducts(results, $"Results for '{keyword}'");
    }

    /// <summary>Best sellers of the past 12 months (at most 5).</summary>
    private void ShowPopular()
    {
        ConsoleUi.WriteColored($"Popular products - top {AppSettings.PopularCount} best sellers of the past year", ConsoleColor.White);
        var top = Popularity.GetTop(Receipts);
        if (top.Count == 0)
        {
            ConsoleUi.Info("(no sales in the past year yet)");
            return;
        }

        var rows = top.Select(p => new TableRow(new[] { p.Rank.ToString(), p.ProductName, p.UnitsSold.ToString() },
                                                ConsoleColor.Magenta)).ToList();
        TablePrinter.Print(new[] { "Rank", "Product", "Units sold" }, rows, new[] { true, false, true }, maxColumnWidth: 40);
    }

    /// <summary>
    /// Same layout the manager and cashier see (one row per batch, colour-coded by expiry status),
    /// plus the discounted price, a popularity rank and how many the customer already has in the cart.
    /// Expired batches are hidden: a customer can never buy them.
    /// </summary>
    private void ShowProducts(IReadOnlyList<ProductBatch> batches, string title, bool showNotes = true)
    {
        ConsoleUi.WriteColored(title, ConsoleColor.White);

        if (batches.Count == 0)
        {
            ConsoleUi.Info("(nothing is available right now)");
            return;
        }

        var ranks = Popularity.GetTop(Receipts)
            .ToDictionary(p => p.ProductName, p => p.Rank, StringComparer.OrdinalIgnoreCase);

        var rows = new List<TableRow>();
        for (int i = 0; i < batches.Count; i++)
        {
            var b = batches[i];
            var (status, color) = GetStatus(b);
            int inCart = _carts.GetQuantity(CurrentUser.Username, b.ProductName);
            rows.Add(new TableRow(new[]
            {
                (i + 1).ToString(),
                b.ProductName,
                b.BatchNumber,
                b.Quantity.ToString(),
                Price(b.UnitPrice),
                Price(b.SalePrice()),
                CsvDates.ToCsv(b.DeliveryDate),
                CsvDates.ToCsv(b.ExpirationDate),
                b.DaysLeft().ToString(),
                status,
                ranks.TryGetValue(b.ProductName, out int rank) ? $"#{rank} Popular" : "",
                inCart.ToString()
            }, color));
        }

        TablePrinter.Print(new[] { "#", "Product", "Batch No.", "Qty", "Price (PHP)", "Sale Price", "Delivered", "Expires",
                                   "Days Left", "Status", "Popular", "In my cart" },
                           rows, new[] { true, false, false, true, true, true, false, false, true, false, false, true },
                           maxColumnWidth: 40);
        Console.WriteLine($"{batches.Count} batch(es), {batches.Sum(b => b.Quantity)} unit(s) in stock.");
        if (!showNotes) return;
        ConsoleUi.Info($"Yellow = expiring within {AppSettings.WarningDays} days: {AppSettings.NearExpiryDiscountRate:0%} off (see Sale Price). Green = far from expiry.");
        ConsoleUi.Info("Units are taken from the oldest delivery first; the price you pay follows the batches actually used.");
    }

    private static string Price(decimal v) =>
        v > 0 ? v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "-";

    // ---------- Cart ----------

    /// <summary>Keeps adding products until the customer types "exit". The customer picks a row from the stock table.</summary>
    private void AddToCart()
    {
        string? lastMessage = null;   // only the latest confirmation stays on screen

        while (true)
        {
            // Redraw a clean screen each time so earlier tables and messages do not pile up.
            ConsoleUi.Clear();
            ConsoleUi.Banner("ADD A PRODUCT TO MY CART");

            var batches = Inventory.GetAvailableBatches();
            ShowProducts(batches, "Available stock", showNotes: false);
            if (batches.Count == 0) return;
            Console.WriteLine();

            if (lastMessage is not null)
            {
                ConsoleUi.Success(lastMessage);
                Console.WriteLine();
            }

            int? pick = ConsoleInput.ReadIntOrExit("Row number of the product to add", 1, batches.Count);
            if (pick is null) return;

            ConsoleUi.Clear();
            ConsoleUi.Banner("ADD A PRODUCT TO MY CART");

            var chosen = batches[pick.Value - 1];
            string name = chosen.ProductName;
            int inCart = _carts.GetQuantity(CurrentUser.Username, name);
            int canAdd = Inventory.GetAvailableQuantity(name) - inCart;

            if (canAdd <= 0)
            {
                lastMessage = $"You already have all {inCart} available unit(s) of {name} in your cart.";
                continue;
            }

            string priceText = chosen.HasDiscount()
                ? $"PHP {Price(chosen.SalePrice())} each ({AppSettings.NearExpiryDiscountRate:0%} off, was {Price(chosen.UnitPrice)})"
                : $"PHP {Price(chosen.SalePrice())} each";
            ConsoleUi.Info($"{name}: {priceText}, {canAdd} more can be added.");
            int? quantity = ConsoleInput.ReadIntOrExit($"Quantity of {name}", 1, canAdd);
            if (quantity is null) return;

            _carts.Add(CurrentUser.Username, name, quantity.Value);

            int nowInCart = inCart + quantity.Value;
            decimal lineTotal = Inventory.QuoteTotal(name, nowInCart);
            lastMessage = $"Added {quantity} x {name} to your cart ({nowInCart} in cart = PHP {Money(lineTotal)}).";
            Log.Write(CurrentUser, $"Cart: added {quantity} x {name}");
        }
    }

    private static string Money(decimal value) =>
        value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private decimal CartTotal(IReadOnlyList<CartItem> items) =>
        items.Sum(i => Inventory.QuoteTotal(i.ProductName, i.Quantity));

    private void ViewCart() =>
        ShowCart(_carts.GetItems(CurrentUser.Username));

    private void ShowCart(IReadOnlyList<CartItem> items)
    {
        ConsoleUi.WriteColored("My cart", ConsoleColor.White);

        if (items.Count == 0)
        {
            ConsoleUi.Info("(your cart is empty)");
            return;
        }

        var rows = items
            .Select((item, i) =>
            {
                decimal total = Inventory.QuoteTotal(item.ProductName, item.Quantity);
                decimal unit = item.Quantity > 0 ? Math.Round(total / item.Quantity, 2) : 0;
                return new TableRow(new[]
                {
                    (i + 1).ToString(), item.ProductName, item.Quantity.ToString(),
                    unit > 0 ? Money(unit) : "-", total > 0 ? Money(total) : "-"
                });
            })
            .ToList();

        TablePrinter.Print(new[] { "#", "Product", "Qty", "Price (PHP)", "Total (PHP)" }, rows,
                           new[] { true, false, true, true, true });
        Console.WriteLine($"{items.Count} product(s), {items.Sum(i => i.Quantity)} unit(s) in total.");
        ConsoleUi.WriteColored($"CART TOTAL: PHP {Money(CartTotal(items))}", ConsoleColor.White);
    }

    private void RemoveFromCart()
    {
        var items = _carts.GetItems(CurrentUser.Username);
        ShowCart(items);
        if (items.Count == 0) return;
        Console.WriteLine();

        int pick = ConsoleInput.ReadMenuChoice(0, items.Count, "Item number to remove (0 = cancel)");
        if (pick == 0) return;

        ConsoleUi.Clear();
        ConsoleUi.Banner("REMOVE AN ITEM FROM MY CART");

        var item = items[pick - 1];
        if (!ConsoleInput.Confirm($"Remove {item.Quantity} x {item.ProductName} from your cart?")) return;

        if (_carts.Remove(CurrentUser.Username, item.ProductName))
        {
            ConsoleUi.Success("Item removed from your cart.");
            Log.Write(CurrentUser, $"Cart: removed {item.Quantity} x {item.ProductName}");
        }
    }

    // ---------- Checkout & receipt ----------

    /// <summary>
    /// Creates a PENDING receipt. The stock is not subtracted here: that happens when the cashier validates it.
    /// </summary>
    private void Checkout()
    {
        var items = _carts.GetItems(CurrentUser.Username);
        if (items.Count == 0)
        {
            ConsoleUi.Warn("Your cart is empty. Add a product first.");
            return;
        }

        ShowCart(items);
        Console.WriteLine();

        // Stock can change while a cart sits there, so check again before issuing a receipt.
        foreach (var item in items)
        {
            int available = Inventory.GetAvailableQuantity(item.ProductName);
            if (item.Quantity > available)
            {
                ConsoleUi.Error(available == 0
                    ? $"'{item.ProductName}' is no longer available. Please remove it from your cart."
                    : $"Only {available} of '{item.ProductName}' left, but your cart has {item.Quantity}. Please adjust your cart.");
                return;
            }
        }

        string customerName = ConsoleInput.ReadRequiredText("Type your name for the receipt");
        int units = items.Sum(i => i.Quantity);
        if (!ConsoleInput.Confirm($"Get a receipt for {units} unit(s) as '{customerName}'?")) return;

        var receipt = Receipts.Create(CurrentUser, customerName, items, Inventory);

        try { _carts.Clear(CurrentUser.Username); }
        catch (IOException) { ConsoleUi.Warn("Your cart file could not be updated. Please clear your cart manually."); }

        ReceiptPrinter.Print(receipt);
        Console.WriteLine();
        ConsoleUi.Info("Show this receipt number to the cashier. The items are taken from the");
        ConsoleUi.Info("inventory once the cashier validates it. To check on it later, keep");
        ConsoleUi.Info("your receipt number and the name you typed.");

        Log.Write(CurrentUser, $"Receipt {receipt.Number} created: {receipt.TotalUnits} unit(s) for '{receipt.CustomerName}' (pending)");
    }

    private void CheckMyReceipt()
    {
        string number = ConsoleInput.ReadRequiredText("Receipt number");
        string name = ConsoleInput.ReadRequiredText("Name on the receipt");

        var receipt = Receipts.FindForCustomer(number, name);
        if (receipt is null)
        {
            ConsoleUi.Error("No receipt found with that number and name.");
            return;
        }

        ReceiptPrinter.Print(receipt);
    }
}
