using System.Globalization;

namespace ExpirationDateChecker;

public enum ReportPeriod { Day, Month, Year }

/// <summary>
/// Sales report for one day, month or year, built from VALIDATED receipts only
/// (pending and rejected receipts never touched the stock, so they are not sales).
/// A receipt belongs to the day it was validated. Sales are counted in units and in money earned (PHP).
/// </summary>
public static class SalesReport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Money(decimal value) => value.ToString("0.00", Inv);

    public static void Show(ReceiptService receipts, ReportPeriod period, DateTime anchor)
    {
        DateTime from, to;
        string title;
        switch (period)
        {
            case ReportPeriod.Day:
                from = anchor.Date;
                to = from.AddDays(1);
                title = $"Sales report for {from.ToString("yyyy-MM-dd (dddd)", Inv)}";
                break;
            case ReportPeriod.Month:
                from = new DateTime(anchor.Year, anchor.Month, 1);
                to = from.AddMonths(1);
                title = $"Sales report for {from.ToString("MMMM yyyy", Inv)}";
                break;
            default:
                from = new DateTime(anchor.Year, 1, 1);
                to = from.AddYears(1);
                title = $"Sales report for the year {from.Year}";
                break;
        }

        var sales = receipts.GetValidated()
            .Where(r => ReceiptService.SaleTime(r) >= from && ReceiptService.SaleTime(r) < to)
            .OrderBy(ReceiptService.SaleTime)
            .ToList();

        ConsoleUi.WriteColored(title, ConsoleColor.White);
        Console.WriteLine();

        if (sales.Count == 0)
        {
            ConsoleUi.Info("No validated receipts in this period.");
            return;
        }

        int totalUnits = sales.Sum(r => r.TotalUnits);
        decimal totalEarned = sales.Sum(r => r.TotalPrice);
        var productTotals = sales
            .SelectMany(r => r.Lines.Select(l => (Receipt: r, Line: l)))
            .GroupBy(x => x.Line.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key,
                          Units: g.Sum(x => x.Line.Quantity),
                          Receipts: g.Select(x => x.Receipt.Number).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                          Earned: g.Sum(x => x.Line.LineTotal)))
            .OrderByDescending(p => p.Units).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // ----- summary -----
        Console.WriteLine($"  Receipts validated : {sales.Count}");
        Console.WriteLine($"  Units sold         : {totalUnits}");
        ConsoleUi.WriteColored($"  Total earned       : PHP {Money(totalEarned)}", ConsoleColor.White);
        Console.WriteLine($"  Different products : {productTotals.Count}");
        Console.WriteLine($"  Customers          : {sales.Select(r => r.CustomerName.Trim().ToLowerInvariant()).Distinct().Count()}");
        Console.WriteLine();

        // ----- breakdown over time -----
        if (period == ReportPeriod.Day)
        {
            ConsoleUi.WriteColored("Receipts of the day", ConsoleColor.White);
            var rows = sales.Select(r => new TableRow(new[]
            {
                ReceiptService.SaleTime(r).ToString("HH:mm:ss", Inv),
                r.Number,
                r.CustomerName,
                r.TotalUnits.ToString(),
                Money(r.TotalPrice),
                r.ValidatedBy
            }, ConsoleColor.Green)).ToList();
            TablePrinter.Print(new[] { "Time", "Receipt No.", "Customer", "Units", "Total (PHP)", "Validated by" },
                               rows, new[] { false, false, false, true, true, false });
        }
        else
        {
            bool monthly = period == ReportPeriod.Year;
            ConsoleUi.WriteColored(monthly ? "Sales per month" : "Sales per day", ConsoleColor.White);

            var buckets = new List<(string Label, int Receipts, int Units, decimal Earned)>();
            for (var start = from; start < to; start = monthly ? start.AddMonths(1) : start.AddDays(1))
            {
                var end = monthly ? start.AddMonths(1) : start.AddDays(1);
                var inBucket = sales.Where(r => ReceiptService.SaleTime(r) >= start && ReceiptService.SaleTime(r) < end).ToList();
                // A month shows only days that had sales; a year always shows all 12 months.
                if (!monthly && inBucket.Count == 0) continue;
                buckets.Add((start.ToString(monthly ? "MMMM yyyy" : "yyyy-MM-dd ddd", Inv),
                             inBucket.Count, inBucket.Sum(r => r.TotalUnits), inBucket.Sum(r => r.TotalPrice)));
            }

            var rows = buckets.Select(b => new TableRow(new[]
            {
                b.Label, b.Receipts.ToString(), b.Units.ToString(), Money(b.Earned)
            }, b.Receipts == 0 ? ConsoleColor.DarkGray : ConsoleColor.Green)).ToList();
            TablePrinter.Print(new[] { monthly ? "Month" : "Day", "Receipts", "Units", "Earned (PHP)" },
                               rows, new[] { false, true, true, true });

            var best = buckets.OrderByDescending(b => b.Units).First();
            Console.WriteLine($"Best {(monthly ? "month" : "day")}: {best.Label} with {best.Units} unit(s) and PHP {Money(best.Earned)} earned.");
            Console.WriteLine();

            // Bar graph: compare how much was earned in each day / month.
            BarChart.Print(monthly ? "Graph: earned per month (PHP)" : "Graph: earned per day (PHP)",
                           buckets.Select(b => new BarItem(b.Label, b.Earned)).ToList(),
                           v => Money(v));
        }
        Console.WriteLine();

        // ----- products -----
        ConsoleUi.WriteColored("Products sold (best sellers first)", ConsoleColor.White);
        var productRows = productTotals.Select((p, i) => new TableRow(new[]
        {
            (i + 1).ToString(),
            p.Name,
            p.Units.ToString(),
            p.Receipts.ToString(),
            Money(p.Earned),
            (p.Units * 100.0 / totalUnits).ToString("F1", Inv) + "%"
        })).ToList();
        TablePrinter.Print(new[] { "#", "Product", "Units sold", "Receipts", "Earned (PHP)", "Share" },
                           productRows, new[] { true, false, true, true, true, true });
        Console.WriteLine();

        // Bar graphs: compare the products (top 10) by money earned and by units sold.
        var top = productTotals.OrderByDescending(p => p.Earned).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                               .Take(10).ToList();
        BarChart.Print("Graph: earned per product (PHP, top 10)",
                       top.Select(p => new BarItem(p.Name, p.Earned)).ToList(), v => Money(v));
        Console.WriteLine();
        BarChart.Print("Graph: units sold per product (top 10)",
                       productTotals.Take(10).Select(p => new BarItem(p.Name, p.Units)).ToList(), v => v.ToString("0"));
    }
}
