namespace ExpirationDateChecker;

public class ProductBatch
{
    public string ProductName { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public int Quantity { get; set; }
    public DateTime DeliveryDate { get; set; }
    public DateTime ExpirationDate { get; set; }

    /// <summary>Selling price of one unit. 0 means no price has been set yet.</summary>
    public decimal UnitPrice { get; set; }

    public ProductBatch(string name, string batchNumber, int quantity,
                        DateTime deliveryDate, DateTime expirationDate, decimal unitPrice = 0)
    {
        ProductName = name.Trim();
        BatchNumber = batchNumber.Trim();
        Quantity = quantity;
        DeliveryDate = deliveryDate.Date;
        ExpirationDate = expirationDate.Date;
        UnitPrice = Math.Round(unitPrice, 2);
    }

    /// <summary>True once the expiration date has passed (a product is still good ON its expiration date).</summary>
    public bool IsExpired() => ExpirationDate.Date < DateTime.Today;

    /// <summary>True if NOT yet expired but expires within the next <paramref name="days"/> days.</summary>
    public bool IsExpiringWithin(int days) =>
        !IsExpired() && ExpirationDate.Date <= DateTime.Today.AddDays(days);

    public int DaysLeft() => (ExpirationDate.Date - DateTime.Today).Days;

    /// <summary>True when this batch is nearing expiry and therefore sold at a discount.</summary>
    public bool HasDiscount() => IsExpiringWithin(AppSettings.WarningDays);

    /// <summary>What a customer pays for one unit today: UnitPrice, minus the near-expiry discount if it applies.</summary>
    public decimal SalePrice() =>
        HasDiscount() ? Math.Round(UnitPrice * (1 - AppSettings.NearExpiryDiscountRate), 2) : UnitPrice;
}
