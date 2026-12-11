using System.Globalization;

namespace ExpirationDateChecker;

/// <summary>A customer's shopping cart. With a file path it is kept in a CSV file; without one it lives only for the session.</summary>
public class CartStore
{
    private static readonly string[] CsvHeader = { "Username", "ProductName", "Quantity" };

    private readonly string? _filePath;
    private readonly List<CartItem> _items;

    public CartStore(string? filePath = null)
    {
        _filePath = filePath;
        _items = filePath is null
            ? new List<CartItem>()
            : CsvFileStore.Load<CartItem>(filePath, ParseRow);
    }

    public List<CartItem> GetItems(string username) =>
        _items.Where(i => SameUser(i, username))
              .OrderBy(i => i.ProductName, StringComparer.OrdinalIgnoreCase)
              .ToList();

    public int GetQuantity(string username, string productName) =>
        Find(username, productName)?.Quantity ?? 0;

    /// <summary>Adds units to the cart; adding a product that is already there raises its quantity.</summary>
    public void Add(string username, string productName, int quantity)
    {
        var existing = Find(username, productName);
        if (existing is null)
            _items.Add(new CartItem { Username = username, ProductName = productName.Trim(), Quantity = quantity });
        else
            existing.Quantity += quantity;
        Save();
    }

    public bool Remove(string username, string productName)
    {
        var existing = Find(username, productName);
        if (existing is null) return false;
        _items.Remove(existing);
        Save();
        return true;
    }

    public void Clear(string username)
    {
        if (_items.RemoveAll(i => SameUser(i, username)) > 0) Save();
    }

    private static bool SameUser(CartItem item, string username) =>
        item.Username.Equals(username.Trim(), StringComparison.OrdinalIgnoreCase);

    private CartItem? Find(string username, string productName) =>
        _items.FirstOrDefault(i => SameUser(i, username) &&
                                   i.ProductName.Equals(productName.Trim(), StringComparison.OrdinalIgnoreCase));

    private void Save()
    {
        if (_filePath is not null) CsvFileStore.Save(_filePath, CsvHeader, _items, ToFields);
    }

    private static string[] ToFields(CartItem i) => new[]
    {
        i.Username,
        i.ProductName,
        i.Quantity.ToString(CultureInfo.InvariantCulture)
    };

    /// <summary>Returns null for an incomplete or invalid row (it is then skipped with a warning).</summary>
    private static CartItem? ParseRow(string[] f)
    {
        if (f.Length < 3) return null;
        if (string.IsNullOrWhiteSpace(f[0]) || string.IsNullOrWhiteSpace(f[1])) return null;
        if (!int.TryParse(f[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int quantity) || quantity <= 0)
            return null;

        return new CartItem { Username = f[0].Trim(), ProductName = f[1].Trim(), Quantity = quantity };
    }
}
