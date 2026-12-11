namespace ExpirationDateChecker;

public record PopularProduct(int Rank, string ProductName, int UnitsSold);

/// <summary>
/// Popularity system: the best-selling products (most units sold) from receipts validated within the
/// last <see cref="AppSettings.PopularityMonths"/> months, at most <see cref="AppSettings.PopularCount"/> of them.
/// </summary>
public static class Popularity
{
    public static List<PopularProduct> GetTop(ReceiptService receipts)
    {
        DateTime since = DateTime.Today.AddMonths(-AppSettings.PopularityMonths);

        var top = receipts.GetValidated()
            .Where(r => ReceiptService.SaleTime(r) >= since)
            .SelectMany(r => r.Lines)
            .GroupBy(l => l.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.First().ProductName.Trim(), Units: g.Sum(l => l.Quantity)))
            .OrderByDescending(p => p.Units)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(AppSettings.PopularCount)
            .ToList();

        return top.Select((p, i) => new PopularProduct(i + 1, p.Name, p.Units)).ToList();
    }
}
