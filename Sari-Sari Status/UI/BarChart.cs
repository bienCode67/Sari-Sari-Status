namespace ExpirationDateChecker;

public record BarItem(string Label, decimal Value);

/// <summary>Draws a horizontal bar graph in the console so values can be compared at a glance.</summary>
public static class BarChart
{
    /// <param name="format">Turns a value into the text shown at the end of its bar (e.g. "PHP 120.00").</param>
    public static void Print(string title, IReadOnlyList<BarItem> items, Func<decimal, string> format,
                             int maxBarWidth = 40, int maxLabelWidth = 26)
    {
        ConsoleUi.WriteColored(title, ConsoleColor.White);

        if (items.Count == 0)
        {
            ConsoleUi.Info("(nothing to show)");
            return;
        }

        decimal max = items.Max(i => i.Value);
        int labelWidth = Math.Min(maxLabelWidth, items.Max(i => i.Label.Length));

        foreach (var item in items)
        {
            string label = item.Label.Length <= labelWidth ? item.Label : item.Label[..(labelWidth - 1)] + "…";

            int length = max > 0 ? (int)Math.Round(item.Value / max * maxBarWidth) : 0;
            if (item.Value > 0 && length == 0) length = 1; // a small value is still visible

            Console.Write($"{label.PadRight(labelWidth)} │");

            // The biggest value(s) are green so the winner stands out.
            Console.ForegroundColor = max > 0 && item.Value == max ? ConsoleColor.Green : ConsoleColor.Cyan;
            Console.Write(new string('█', length));
            Console.ResetColor();

            Console.WriteLine($" {format(item.Value)}");
        }

        Console.WriteLine(new string(' ', labelWidth) + " └" + new string('─', maxBarWidth + 1));
    }
}
