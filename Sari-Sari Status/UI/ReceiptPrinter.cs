using System.Globalization;

namespace ExpirationDateChecker;

/// <summary>Shows receipts on screen. Used by customers and by cashiers/managers.</summary>
public static class ReceiptPrinter
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    public static void Print(Receipt r)
    {
        string thick = new('═', 60);
        string thin = new('─', 60);

        Console.WriteLine();
        ConsoleUi.WriteColored(thick, ConsoleColor.Green);
        ConsoleUi.WriteColored("                         RECEIPT", ConsoleColor.Green);
        ConsoleUi.WriteColored(thick, ConsoleColor.Green);
        Console.WriteLine($"Receipt No : {r.Number}");
        Console.WriteLine($"Date       : {r.Timestamp.ToString(TimeFormat, CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Customer   : {r.CustomerName}");
        Console.WriteLine(thin);

        var rows = r.Lines
            .Select(l => new TableRow(new[]
            {
                l.ProductName,
                l.Quantity.ToString(),
                Money(l.UnitPrice),
                Money(l.LineTotal),
                l.Batches.Length == 0 ? "-" : l.Batches
            }))
            .ToList();
        TablePrinter.Print(new[] { "Product", "Qty", "Price (PHP)", "Total (PHP)", "Taken from batch" }, rows,
                           new[] { false, true, true, true, false }, maxColumnWidth: 40);

        Console.WriteLine($"Products: {r.Lines.Count}    Total units: {r.TotalUnits}");
        ConsoleUi.WriteColored($"TOTAL PRICE: PHP {r.TotalPrice.ToString("0.00", CultureInfo.InvariantCulture)}", ConsoleColor.White);
        Console.WriteLine(thin);

        switch (r.Status)
        {
            case ReceiptStatus.Pending:
                ConsoleUi.Warn("Status: PENDING - waiting for the cashier to validate it.");
                break;
            case ReceiptStatus.Validated:
                ConsoleUi.Success($"Status: VALIDATED by {r.ValidatedBy} on {FormatTime(r.ValidatedAt)}.");
                break;
            case ReceiptStatus.Rejected:
                ConsoleUi.Error($"Status: REJECTED by {r.ValidatedBy} on {FormatTime(r.ValidatedAt)}.");
                break;
        }
        ConsoleUi.WriteColored(thick, ConsoleColor.Green);
    }

    /// <summary>A numbered table of receipts, colour-coded by status.</summary>
    public static void PrintList(IReadOnlyList<Receipt> receipts, string title)
    {
        ConsoleUi.WriteColored(title, ConsoleColor.White);

        if (receipts.Count == 0)
        {
            ConsoleUi.Info("(no receipts to show)");
            return;
        }

        var rows = new List<TableRow>();
        for (int i = 0; i < receipts.Count; i++)
        {
            var r = receipts[i];
            var color = r.Status switch
            {
                ReceiptStatus.Pending => ConsoleColor.Yellow,
                ReceiptStatus.Validated => ConsoleColor.Green,
                _ => ConsoleColor.Red
            };
            rows.Add(new TableRow(new[]
            {
                (i + 1).ToString(),
                r.Number,
                r.Timestamp.ToString(TimeFormat, CultureInfo.InvariantCulture),
                r.CustomerName,
                r.TotalUnits.ToString(),
                r.Status.ToString()
            }, color));
        }

        TablePrinter.Print(new[] { "#", "Receipt No.", "Date", "Customer", "Units", "Status" },
                           rows, new[] { true, false, false, false, true, false });
    }

    /// <summary>A numbered table of validated receipts showing who validated each one and when.</summary>
    public static void PrintValidatedList(IReadOnlyList<Receipt> receipts, string title)
    {
        ConsoleUi.WriteColored(title, ConsoleColor.White);

        if (receipts.Count == 0)
        {
            ConsoleUi.Info("(no receipts to show)");
            return;
        }

        var rows = new List<TableRow>();
        for (int i = 0; i < receipts.Count; i++)
        {
            var r = receipts[i];
            rows.Add(new TableRow(new[]
            {
                (i + 1).ToString(),
                r.Number,
                r.CustomerName,
                r.TotalUnits.ToString(),
                r.ValidatedBy,
                FormatTime(r.ValidatedAt)
            }, ConsoleColor.Green));
        }

        TablePrinter.Print(new[] { "#", "Receipt No.", "Customer", "Units", "Validated by", "Validated at" },
                           rows, new[] { true, false, false, true, false, false });
        Console.WriteLine($"{receipts.Count} receipt(s), {receipts.Sum(r => r.TotalUnits)} unit(s) in total.");
    }

    /// <summary>Same look as the stock tables: two decimals, or "-" when no price is set.</summary>
    private static string Money(decimal value) =>
        value > 0 ? value.ToString("0.00", CultureInfo.InvariantCulture) : "-";

    private static string FormatTime(DateTime? time) =>
        time?.ToString(TimeFormat, CultureInfo.InvariantCulture) ?? "-";
}
