namespace ExpirationDateChecker;

/// <summary>Append-only audit trail (CSV) so the owner can see who did what, and when.</summary>
public class ActivityLog
{
    private static readonly string[] CsvHeader = { "Timestamp", "Username", "Role", "Action" };

    private readonly string _filePath;

    public ActivityLog(string filePath)
    {
        _filePath = filePath;
        try { CsvFileStore.EnsureFileWithHeader(filePath, CsvHeader); }
        catch (IOException) { /* logging must never stop the program from starting */ }
    }

    public void Write(UserAccount? user, string action)
    {
        var row = new[]
        {
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            user?.Username ?? "-",
            user?.Role.ToString() ?? "-",
            action
        };

        try { CsvFileStore.AppendRow(_filePath, row); }
        catch (IOException) { /* logging must never crash the program (e.g. file open in Excel) */ }
    }

    /// <summary>The most recent entries, newest first, formatted for display.</summary>
    public List<string> ReadLast(int count)
    {
        try
        {
            return CsvFileStore.ReadRecords(_filePath)
                .Where(r => r.Length >= 4)
                .TakeLast(count)
                .Reverse()
                .Select(r => $"{r[0]} | {r[1]} ({r[2]}) | {r[3]}")
                .ToList();
        }
        catch (IOException)
        {
            return new List<string>();
        }
    }
}
