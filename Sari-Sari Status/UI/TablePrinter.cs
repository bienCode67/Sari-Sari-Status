namespace ExpirationDateChecker;

public record TableRow(IReadOnlyList<string> Cells, ConsoleColor? Color = null);

/// <summary>Draws an aligned, bordered table in the console.</summary>
public static class TablePrinter
{
    public static void Print(IReadOnlyList<string> headers,
                             IReadOnlyList<TableRow> rows,
                             IReadOnlyList<bool>? rightAligned = null,
                             int maxColumnWidth = 24)
    {
        int cols = headers.Count;
        var widths = new int[cols];
        for (int c = 0; c < cols; c++)
        {
            widths[c] = headers[c].Length;
            foreach (var row in rows)
                widths[c] = Math.Max(widths[c], Fit(row.Cells[c], maxColumnWidth).Length);
        }

        Console.WriteLine(Border('┌', '┬', '┐', widths));

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(Line(headers, widths, rightAligned, maxColumnWidth));
        Console.ResetColor();

        Console.WriteLine(Border('├', '┼', '┤', widths));

        foreach (var row in rows)
        {
            if (row.Color is { } color) Console.ForegroundColor = color;
            Console.WriteLine(Line(row.Cells, widths, rightAligned, maxColumnWidth));
            Console.ResetColor();
        }

        Console.WriteLine(Border('└', '┴', '┘', widths));
    }

    private static string Border(char left, char mid, char right, int[] widths) =>
        left + string.Join(mid.ToString(), widths.Select(w => new string('─', w + 2))) + right;

    private static string Line(IReadOnlyList<string> cells, int[] widths,
                               IReadOnlyList<bool>? rightAligned, int max)
    {
        var parts = new string[widths.Length];
        for (int c = 0; c < widths.Length; c++)
        {
            string text = Fit(cells[c], max);
            bool right = rightAligned is not null && c < rightAligned.Count && rightAligned[c];
            parts[c] = " " + (right ? text.PadLeft(widths[c]) : text.PadRight(widths[c])) + " ";
        }
        return "│" + string.Join("│", parts) + "│";
    }

    private static string Fit(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)] + "…";
}
