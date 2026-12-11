namespace ExpirationDateChecker;

/// <summary>Colored, consistent console output.</summary>
public static class ConsoleUi
{
    private const int Width = 70;

    public static void Clear()
    {
        try { if (!Console.IsOutputRedirected) Console.Clear(); }
        catch (IOException) { }
    }

    public static void Banner(string title, string? subtitle = null)
    {
        var line = new string('═', Width);
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(line);
        Console.WriteLine(Center(title));
        if (subtitle is not null) Console.WriteLine(Center(subtitle));
        Console.WriteLine(line);
        Console.ResetColor();
        Console.WriteLine();
    }

    public static void Success(string message) => WriteColored($"[OK] {message}", ConsoleColor.Green);
    public static void Error(string message)   => WriteColored($"[X]  {message}", ConsoleColor.Red);
    public static void Warn(string message)    => WriteColored($"[!]  {message}", ConsoleColor.Yellow);
    public static void Info(string message)    => WriteColored(message, ConsoleColor.Gray);

    public static void WriteColored(string text, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ResetColor();
    }

    public static void Pause()
    {
        Console.WriteLine();
        Console.Write("Press any key to continue...");
        if (Console.IsInputRedirected) Console.ReadLine();
        else Console.ReadKey(intercept: true);
        Console.WriteLine();
    }

    private static string Center(string text)
    {
        int pad = Math.Max(0, (Width - text.Length) / 2);
        return new string(' ', pad) + text;
    }
}
