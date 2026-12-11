using System.Globalization;

namespace ExpirationDateChecker;

/// <summary>
/// Receipts, stored as CSV. A customer's checkout creates a PENDING receipt with a unique number
/// (RCP-yyyyMMdd-0001, 0002, ...). The stock is only subtracted when a cashier validates it.
/// Everything is kept in one file, receipts.csv, with one row per product on a receipt.
/// </summary>
public class ReceiptService
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly string[] TimeReadFormats =
    {
        TimeFormat, "yyyy-MM-dd HH:mm", "M/d/yyyy H:mm:ss", "M/d/yyyy H:mm", "M/d/yyyy h:mm:ss tt", "M/d/yyyy h:mm tt"
    };

    private static readonly string[] CsvHeader =
    {
        "ReceiptNumber", "Timestamp", "CustomerName", "Username", "Status",
        "ProductName", "Quantity", "BatchesUsed", "ValidatedBy", "ValidatedAt", "UnitPrice", "LineTotal"
    };

    private readonly string _logFile;
    private readonly List<Receipt> _receipts;

    public ReceiptService(string logFile)
    {
        _logFile = logFile;
        _receipts = LoadReceipts(logFile);
    }

    // ---------- Reading ----------

    /// <summary>Receipts waiting for a cashier, oldest first.</summary>
    public List<Receipt> GetPending() =>
        _receipts.Where(r => r.Status == ReceiptStatus.Pending).OrderBy(r => r.Timestamp).ToList();

    /// <summary>
    /// Receipts a staff member has validated, most recently validated first.
    /// Pass a username to see only the receipts that person validated.
    /// </summary>
    public List<Receipt> GetValidated(string? validatedBy = null) =>
        _receipts.Where(r => r.Status == ReceiptStatus.Validated &&
                             (string.IsNullOrWhiteSpace(validatedBy) ||
                              r.ValidatedBy.Equals(validatedBy.Trim(), StringComparison.OrdinalIgnoreCase)))
                 .OrderByDescending(r => r.ValidatedAt ?? r.Timestamp)
                 .ToList();

    /// <summary>When a receipt counts as sold: the moment a cashier validated it (not when the customer checked out).</summary>
    public static DateTime SaleTime(Receipt r) => r.ValidatedAt ?? r.Timestamp;

    /// <summary>A customer finds their own receipt by its number AND the name typed on it.</summary>
    public Receipt? FindForCustomer(string number, string customerName) =>
        _receipts.FirstOrDefault(r =>
            r.Number.Equals(number.Trim(), StringComparison.OrdinalIgnoreCase) &&
            r.CustomerName.Equals(customerName.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds receipts by number, customer name or account name; newest first.</summary>
    public List<Receipt> Search(string keyword)
    {
        keyword = keyword.Trim();
        return _receipts.Where(r =>
                    r.Number.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.CustomerName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    r.Username.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.Timestamp).ToList();
    }

    // ---------- Creating and deciding ----------

    /// <summary>Creates and saves a PENDING receipt. Stock is not touched. Throws IOException if it cannot be saved.</summary>
    public Receipt Create(UserAccount customer, string customerName, IEnumerable<CartItem> items, InventoryManager inventory)
    {
        var now = DateTime.Now;
        var receipt = new Receipt
        {
            Number = NextNumber(now),
            Timestamp = now,
            CustomerName = customerName.Trim(),
            Username = customer.Username,
            Status = ReceiptStatus.Pending,
            Lines = items.Select(i => PricedLine(i, inventory)).ToList()
        };

        _receipts.Add(receipt);
        try { Save(); }
        catch { _receipts.Remove(receipt); throw; }
        return receipt;
    }

    /// <summary>A receipt line priced from the stock as it is now (oldest delivery first).</summary>
    private static ReceiptLine PricedLine(CartItem item, InventoryManager inventory)
    {
        decimal total = inventory.QuoteTotal(item.ProductName, item.Quantity);
        return new ReceiptLine
        {
            ProductName = item.ProductName,
            Quantity = item.Quantity,
            LineTotal = total,
            UnitPrice = item.Quantity > 0 ? Math.Round(total / item.Quantity, 2) : 0
        };
    }

    /// <summary>Approves a pending receipt and subtracts everything on it from the inventory (oldest delivery first).</summary>
    public OperationResult Validate(Receipt receipt, UserAccount cashier, InventoryManager inventory)
    {
        if (receipt.Status != ReceiptStatus.Pending)
            return new(false, $"Receipt {receipt.Number} is already {receipt.Status.ToString().ToLowerInvariant()}.");

        var items = receipt.Lines
            .Select(l => new CartItem { Username = receipt.Username, ProductName = l.ProductName, Quantity = l.Quantity })
            .ToList();

        // All-or-nothing: if any item is short, no stock is changed.
        var result = inventory.Checkout(items);
        if (!result.Success) return new(false, result.Message);

        foreach (var line in receipt.Lines)
        {
            var sold = result.Lines.FirstOrDefault(s =>
                s.ProductName.Equals(line.ProductName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (sold is not null)
            {
                line.Batches = string.Join("; ", sold.Batches.Select(b => $"{b.BatchNumber} x{b.Quantity}"));

                // The receipt now shows what was really taken from the batches.
                line.LineTotal = sold.Batches.Sum(b => b.UnitPrice * b.Quantity);
                line.UnitPrice = line.Quantity > 0 ? Math.Round(line.LineTotal / line.Quantity, 2) : 0;
            }
        }

        receipt.Status = ReceiptStatus.Validated;
        receipt.ValidatedBy = cashier.Username;
        receipt.ValidatedAt = DateTime.Now;

        try { Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(true, "Receipt validated and the stock was updated, but the receipt file could not be saved " +
                             "(is it open in Excel?). Close it and do not validate this receipt again.");
        }
        return new(true, $"Receipt {receipt.Number} validated. The stock has been updated.");
    }

    /// <summary>Turns a pending receipt down. The stock is not touched.</summary>
    public OperationResult Reject(Receipt receipt, UserAccount cashier)
    {
        if (receipt.Status != ReceiptStatus.Pending)
            return new(false, $"Receipt {receipt.Number} is already {receipt.Status.ToString().ToLowerInvariant()}.");

        receipt.Status = ReceiptStatus.Rejected;
        receipt.ValidatedBy = cashier.Username;
        receipt.ValidatedAt = DateTime.Now;

        try { Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            receipt.Status = ReceiptStatus.Pending;
            receipt.ValidatedBy = "";
            receipt.ValidatedAt = null;
            return new(false, "The receipt file could not be saved (is it open in Excel?). Nothing was changed.");
        }
        return new(true, $"Receipt {receipt.Number} rejected. The stock was not changed.");
    }

    // ---------- Storage ----------

    private string NextNumber(DateTime now)
    {
        string prefix = "RCP-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-";
        int n = _receipts.Count(r => r.Number.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) + 1;

        string number;
        do
        {
            number = prefix + n.ToString("D4", CultureInfo.InvariantCulture);
            n++;
        }
        while (_receipts.Any(r => r.Number.Equals(number, StringComparison.OrdinalIgnoreCase)));

        return number;
    }

    /// <summary>Rewrites receipts.csv.</summary>
    private void Save()
    {
        var rows = _receipts.SelectMany(r => r.Lines.Select(l => (Receipt: r, Line: l)));
        CsvFileStore.Save(_logFile, CsvHeader, rows, x => ToFields(x.Receipt, x.Line));
    }

    private static string[] ToFields(Receipt r, ReceiptLine l) => new[]
    {
        r.Number,
        r.Timestamp.ToString(TimeFormat, CultureInfo.InvariantCulture),
        r.CustomerName,
        r.Username,
        r.Status.ToString(),
        l.ProductName,
        l.Quantity.ToString(CultureInfo.InvariantCulture),
        l.Batches,
        r.ValidatedBy,
        r.ValidatedAt?.ToString(TimeFormat, CultureInfo.InvariantCulture) ?? "",
        l.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture),
        l.LineTotal.ToString("0.00", CultureInfo.InvariantCulture)
    };

    private sealed record Row(Receipt Header, ReceiptLine Line);

    private static List<Receipt> LoadReceipts(string path)
    {
        var rows = CsvFileStore.Load<Row>(path, ParseRow);
        var receipts = new List<Receipt>();

        foreach (var group in rows.GroupBy(r => r.Header.Number, StringComparer.OrdinalIgnoreCase))
        {
            var receipt = group.First().Header;
            receipt.Lines = group.Select(r => r.Line).ToList();
            receipts.Add(receipt);
        }
        return receipts;
    }

    /// <summary>
    /// Reads one CSV row. Also accepts the older 7-column layout (no status), where the stock was already
    /// subtracted at purchase, so those receipts count as validated. Returns null for an invalid row.
    /// </summary>
    private static Row? ParseRow(string[] f)
    {
        if (f.Length != 7 && f.Length < 10) return null;
        if (string.IsNullOrWhiteSpace(f[0]) || string.IsNullOrWhiteSpace(f[2])) return null;
        if (!TryParseTime(f[1], out var timestamp)) return null;

        bool legacy = f.Length == 7;
        string product = legacy ? f[4] : f[5];
        string quantityText = legacy ? f[5] : f[6];
        string batches = legacy ? f[6] : f[7];

        if (string.IsNullOrWhiteSpace(product)) return null;
        if (!int.TryParse(quantityText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int quantity) || quantity <= 0)
            return null;

        ReceiptStatus status;
        string validatedBy;
        DateTime? validatedAt;

        if (legacy)
        {
            status = ReceiptStatus.Validated;
            validatedBy = "-";
            validatedAt = timestamp;
        }
        else
        {
            if (!Enum.TryParse(f[4].Trim(), ignoreCase: true, out status) || !Enum.IsDefined(status)) return null;
            validatedBy = f[8].Trim();
            validatedAt = TryParseTime(f[9], out var at) ? at : null;
        }

        var header = new Receipt
        {
            Number = f[0].Trim(),
            Timestamp = timestamp,
            CustomerName = f[2],
            Username = f[3].Trim(),
            Status = status,
            ValidatedBy = validatedBy,
            ValidatedAt = validatedAt
        };
        // Columns 11-12 (price) are optional so receipts saved before prices existed still load (price 0 = not set).
        decimal unitPrice = 0, lineTotal = 0;
        if (!legacy && f.Length >= 11) TryParseMoney(f[10], out unitPrice);
        if (!legacy && f.Length >= 12) TryParseMoney(f[11], out lineTotal);
        if (lineTotal == 0 && unitPrice > 0) lineTotal = unitPrice * quantity;

        var line = new ReceiptLine
        {
            ProductName = product.Trim(), Quantity = quantity, Batches = batches.Trim(),
            UnitPrice = unitPrice, LineTotal = lineTotal
        };
        return new Row(header, line);
    }

    private static bool TryParseMoney(string? text, out decimal value)
    {
        if (decimal.TryParse(text?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value >= 0)
            return true;
        value = 0;
        return false;
    }

    private static bool TryParseTime(string? text, out DateTime time) =>
        DateTime.TryParseExact(text?.Trim(), TimeReadFormats, CultureInfo.InvariantCulture,
                               DateTimeStyles.AllowWhiteSpaces, out time);
}
