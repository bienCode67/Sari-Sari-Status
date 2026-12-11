using System.Globalization;
using System.Text;

namespace ExpirationDateChecker;

/// <summary>Validated keyboard input. Every method keeps asking until the answer is valid.</summary>
public static class ConsoleInput
{
    public static string ReadRequiredText(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt}: ");
            string? value = Console.ReadLine()?.Trim();
            if (!string.IsNullOrEmpty(value)) return value;
            ConsoleUi.Error("This field cannot be empty.");
        }
    }

    public static int ReadInt(string prompt, int minimum)
    {
        while (true)
        {
            Console.Write($"{prompt} (min {minimum}): ");
            if (int.TryParse(Console.ReadLine()?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                && value >= minimum)
                return value;
            ConsoleUi.Error($"Please enter a whole number of {minimum} or more.");
        }
    }

    /// <summary>A whole number between min and max, or null if the person types "exit".</summary>
    public static int? ReadIntOrExit(string prompt, int min, int max)
    {
        while (true)
        {
            Console.Write($"{prompt} [{min}-{max}, or type exit]: ");
            string? text = Console.ReadLine()?.Trim();
            if (text is not null && text.Equals("exit", StringComparison.OrdinalIgnoreCase)) return null;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                && value >= min && value <= max)
                return value;
            ConsoleUi.Error($"Please enter a number from {min} to {max}, or type exit.");
        }
    }

    /// <summary>A price per unit: a number above 0, at most 2 decimals (e.g. 85 or 85.50).</summary>
    public static decimal ReadPrice(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt}: ");
            if (decimal.TryParse(Console.ReadLine()?.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands,
                                 CultureInfo.InvariantCulture, out decimal value) && value > 0)
                return Math.Round(value, 2);
            ConsoleUi.Error("Please enter a price above 0, for example 85 or 85.50.");
        }
    }

    /// <summary>Accepts yyyy-MM-dd (preferred) or MM/dd/yyyy. If a default is given, pressing Enter uses it.</summary>
    public static DateTime ReadDate(string prompt, DateTime? defaultValue = null)
    {
        string hint = defaultValue is null
            ? "yyyy-MM-dd"
            : $"yyyy-MM-dd, Enter = {defaultValue.Value:yyyy-MM-dd}";

        while (true)
        {
            Console.Write($"{prompt} ({hint}): ");
            string? text = Console.ReadLine()?.Trim();

            if (string.IsNullOrEmpty(text) && defaultValue is not null)
                return defaultValue.Value.Date;

            if (CsvDates.TryParse(text, out var date))
                return date;

            ConsoleUi.Error("Invalid date. Example: 2026-12-31 or 12/31/2026.");
        }
    }

    public static int ReadMenuChoice(int min, int max, string prompt = "Select an option")
    {
        while (true)
        {
            Console.Write($"{prompt} [{min}-{max}]: ");
            if (int.TryParse(Console.ReadLine()?.Trim(), out int choice) && choice >= min && choice <= max)
                return choice;
            ConsoleUi.Error("Invalid choice.");
        }
    }

    public static bool Confirm(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt} (y/n): ");
            string? answer = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (answer is "y" or "yes") return true;
            if (answer is "n" or "no") return false;
        }
    }

    /// <summary>Reads a password and shows * instead of the characters.</summary>
    public static string ReadPassword()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";

        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return sb.ToString(); }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (sb.Length > 0) { sb.Length--; Console.Write("\b \b"); }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                sb.Append(key.KeyChar);
                Console.Write('*');
            }
        }
    }
}
