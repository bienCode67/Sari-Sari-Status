using System.Globalization;

namespace ExpirationDateChecker;

public record SaleLine(string BatchNumber, int Quantity, decimal UnitPrice = 0);
public record SaleResult(bool Success, string Message, IReadOnlyList<SaleLine> Lines);

/// <summary>What a customer sees for one product: unexpired units only, summed over all batches.</summary>
public record ProductAvailability(string ProductName, int Available, DateTime EarliestExpiry, string Batches,
                                  decimal MinPrice = 0, decimal MaxPrice = 0);

public record CheckoutLine(string ProductName, int Quantity, IReadOnlyList<SaleLine> Batches);
public record CheckoutResult(bool Success, string Message, IReadOnlyList<CheckoutLine> Lines);

public class InventoryManager
{
    private static readonly string[] CsvHeader =
        { "ProductName", "BatchNumber", "Quantity", "DeliveryDate", "ExpirationDate", "UnitPrice" };

    private readonly string _filePath;
    private readonly List<ProductBatch> _batches;

    public InventoryManager(string filePath)
    {
        _filePath = filePath;
        _batches = CsvFileStore.Load<ProductBatch>(filePath, ParseRow);
    }

    public bool BatchNumberExists(string batchNumber) =>
        _batches.Any(b => b.BatchNumber.Equals(batchNumber.Trim(), StringComparison.OrdinalIgnoreCase));

    public bool AddBatch(ProductBatch batch)
    {
        if (string.IsNullOrWhiteSpace(batch.ProductName) ||
            string.IsNullOrWhiteSpace(batch.BatchNumber) ||
            batch.Quantity <= 0 ||
            batch.UnitPrice < 0 ||
            batch.ExpirationDate.Date < batch.DeliveryDate.Date ||
            BatchNumberExists(batch.BatchNumber))
        {
            return false;
        }

        _batches.Add(batch);
        Save();
        return true;
    }

    /// <summary>Oldest delivery first (First-In, First-Out); ties broken by earliest expiry.</summary>
    public List<ProductBatch> GetBatchesFIFO() =>
        _batches.OrderBy(b => b.DeliveryDate)
                .ThenBy(b => b.ExpirationDate)
                .ThenBy(b => b.ProductName, StringComparer.OrdinalIgnoreCase)
                .ToList();

    public List<ProductBatch> GetExpiringBatches(int days) =>
        _batches.Where(b => b.IsExpiringWithin(days)).OrderBy(b => b.ExpirationDate).ToList();

    public List<ProductBatch> GetExpiredBatches() =>
        _batches.Where(b => b.IsExpired()).OrderBy(b => b.ExpirationDate).ToList();

    public List<ProductBatch> Search(string keyword)
    {
        keyword = keyword.Trim();
        return _batches.Where(b =>
                    b.ProductName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                    b.BatchNumber.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .OrderBy(b => b.ProductName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.ExpirationDate)
                .ToList();
    }

    /// <summary>Sets a batch's quantity. A quantity of 0 removes the (empty) batch.</summary>
    public bool UpdateQuantity(string batchNumber, int newQuantity)
    {
        if (newQuantity < 0) return false;

        var batch = _batches.FirstOrDefault(b =>
            b.BatchNumber.Equals(batchNumber.Trim(), StringComparison.OrdinalIgnoreCase));
        if (batch is null) return false;

        if (newQuantity == 0) _batches.Remove(batch);
        else batch.Quantity = newQuantity;

        Save();
        return true;
    }

    /// <summary>Deducts stock for a sale, oldest delivery first, skipping expired batches.</summary>
    public SaleResult RecordSale(string productName, int quantity)
    {
        var none = Array.Empty<SaleLine>();
        if (quantity <= 0) return new SaleResult(false, "Quantity must be at least 1.", none);

        var ofProduct = _batches
            .Where(b => b.ProductName.Equals(productName.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (ofProduct.Count == 0)
            return new SaleResult(false, "Product not found in stock.", none);

        var sellable = ofProduct.Where(b => !b.IsExpired())
                                .OrderBy(b => b.DeliveryDate)
                                .ThenBy(b => b.ExpirationDate)
                                .ToList();
        if (sellable.Count == 0)
            return new SaleResult(false, "All stock of this product is expired and cannot be sold.", none);

        int available = sellable.Sum(b => b.Quantity);
        if (available < quantity)
            return new SaleResult(false, $"Not enough stock. Only {available} unexpired unit(s) available.", none);

        var lines = DeductStock(productName, quantity);

        Save();
        return new SaleResult(true, "Sale recorded.", lines);
    }

    /// <summary>
    /// Takes <paramref name="quantity"/> units of a product from its unexpired batches, oldest delivery first.
    /// The caller must already have checked that enough stock exists, and must call Save() afterwards.
    /// </summary>
    private List<SaleLine> DeductStock(string productName, int quantity)
    {
        var sellable = _batches
            .Where(b => b.ProductName.Equals(productName.Trim(), StringComparison.OrdinalIgnoreCase) && !b.IsExpired())
            .OrderBy(b => b.DeliveryDate)
            .ThenBy(b => b.ExpirationDate)
            .ToList();

        int remaining = quantity;
        var lines = new List<SaleLine>();
        foreach (var batch in sellable)
        {
            if (remaining == 0) break;
            int take = Math.Min(batch.Quantity, remaining);
            batch.Quantity -= take;
            remaining -= take;
            lines.Add(new SaleLine(batch.BatchNumber, take, batch.SalePrice()));
            if (batch.Quantity == 0) _batches.Remove(batch);
        }
        return lines;
    }

    // ---------- Customer shopping ----------

    /// <summary>Products a customer can buy right now (expired stock is hidden), A-Z.</summary>
    public List<ProductAvailability> GetAvailableProducts() =>
        _batches.Where(b => !b.IsExpired())
                .GroupBy(b => b.ProductName, StringComparer.OrdinalIgnoreCase)
                .Select(g => new ProductAvailability(g.First().ProductName,
                                                     g.Sum(b => b.Quantity),
                                                     g.Min(b => b.ExpirationDate),
                                                     string.Join("; ", g.OrderBy(b => b.DeliveryDate)
                                                                        .ThenBy(b => b.ExpirationDate)
                                                                        .Select(b => b.BatchNumber)),
                                                     g.Min(b => b.UnitPrice),
                                                     g.Max(b => b.UnitPrice)))
                .OrderBy(p => p.ProductName, StringComparer.OrdinalIgnoreCase)
                .ToList();

    /// <summary>Every unexpired batch a customer can buy from, A-Z then earliest expiry (same shape staff see).</summary>
    public List<ProductBatch> GetAvailableBatches() =>
        _batches.Where(b => !b.IsExpired())
                .OrderBy(b => b.ProductName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.ExpirationDate)
                .ToList();

    /// <summary>Unexpired batches whose product name OR batch number contains the keyword.</summary>
    public List<ProductBatch> SearchAvailableBatches(string keyword)
    {
        keyword = keyword.Trim();
        return GetAvailableBatches()
            .Where(b => b.ProductName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                        b.BatchNumber.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>Buyable products whose name OR one of whose (unexpired) batch numbers contains the keyword.</summary>
    public List<ProductAvailability> SearchAvailable(string keyword)
    {
        keyword = keyword.Trim();
        return GetAvailableProducts()
            .Where(p => p.ProductName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                        _batches.Any(b => !b.IsExpired() &&
                                          b.ProductName.Equals(p.ProductName, StringComparison.OrdinalIgnoreCase) &&
                                          b.BatchNumber.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// What <paramref name="quantity"/> units of a product cost right now (near-expiry discount included), taken from the unexpired batches
    /// oldest delivery first (the same order a sale uses). Changes nothing.
    /// </summary>
    public decimal QuoteTotal(string productName, int quantity)
    {
        decimal total = 0;
        int remaining = quantity;
        foreach (var batch in _batches
                     .Where(b => b.ProductName.Equals(productName.Trim(), StringComparison.OrdinalIgnoreCase) && !b.IsExpired())
                     .OrderBy(b => b.DeliveryDate).ThenBy(b => b.ExpirationDate))
        {
            if (remaining <= 0) break;
            int take = Math.Min(batch.Quantity, remaining);
            total += take * batch.SalePrice();
            remaining -= take;
        }
        return total;
    }

    /// <summary>Unexpired units of a product that can be sold right now.</summary>
    public int GetAvailableQuantity(string productName) =>
        _batches.Where(b => !b.IsExpired() &&
                            b.ProductName.Equals(productName.Trim(), StringComparison.OrdinalIgnoreCase))
                .Sum(b => b.Quantity);

    /// <summary>
    /// Buys a whole cart in one go. Everything is checked first, so either every item is taken
    /// from stock (oldest delivery first, never expired) or nothing is changed at all.
    /// </summary>
    public CheckoutResult Checkout(IReadOnlyList<CartItem> items)
    {
        var none = Array.Empty<CheckoutLine>();

        var wanted = items
            .GroupBy(i => i.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.First().ProductName.Trim(), Quantity: g.Sum(i => i.Quantity)))
            .ToList();

        if (wanted.Count == 0)
            return new CheckoutResult(false, "The cart is empty.", none);

        foreach (var (name, quantity) in wanted)
        {
            int available = GetAvailableQuantity(name);
            if (available == 0)
                return new CheckoutResult(false, $"'{name}' is no longer available.", none);
            if (quantity > available)
                return new CheckoutResult(false, $"Only {available} of '{name}' left, but {quantity} are needed.", none);
        }

        var lines = new List<CheckoutLine>();
        foreach (var (name, quantity) in wanted)
            lines.Add(new CheckoutLine(name, quantity, DeductStock(name, quantity)));

        Save();
        return new CheckoutResult(true, "Checkout complete.", lines);
    }

    /// <summary>Removes every expired batch and returns how many batches were removed.</summary>
    public int RemoveExpiredStock()
    {
        int removed = _batches.RemoveAll(b => b.IsExpired());
        if (removed > 0) Save();
        return removed;
    }

    public List<ProductBatch> GetAllBatches() =>
        _batches.OrderBy(b => b.ProductName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.ExpirationDate)
                .ToList();

    private void Save() => CsvFileStore.Save(_filePath, CsvHeader, _batches, ToFields);

    private static string[] ToFields(ProductBatch b) => new[]
    {
        b.ProductName,
        b.BatchNumber,
        b.Quantity.ToString(CultureInfo.InvariantCulture),
        CsvDates.ToCsv(b.DeliveryDate),
        CsvDates.ToCsv(b.ExpirationDate),
        b.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture)
    };

    /// <summary>Returns null for a row that is incomplete or invalid (it is then skipped with a warning).</summary>
    private static ProductBatch? ParseRow(string[] f)
    {
        if (f.Length < 5) return null;
        if (string.IsNullOrWhiteSpace(f[0]) || string.IsNullOrWhiteSpace(f[1])) return null;
        if (!int.TryParse(f[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int quantity) || quantity <= 0)
            return null;
        if (!CsvDates.TryParse(f[3], out var delivery))
            return null;
        if (!CsvDates.TryParse(f[4], out var expiration))
            return null;

        // Column 6 (UnitPrice) is optional so older inventory files still load; a missing price means "not set" (0).
        decimal price = 0;
        if (f.Length >= 6 && !string.IsNullOrWhiteSpace(f[5]) &&
            (!decimal.TryParse(f[5].Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out price) || price < 0))
            return null;

        return new ProductBatch(f[0], f[1], quantity, delivery, expiration, price);
    }
}
