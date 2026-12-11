using System.Text;

namespace ExpirationDateChecker;

/// <summary>
/// Reads and writes CSV files (RFC 4180 style: fields containing commas, quotes or line breaks are
/// wrapped in "quotes"). Files are UTF-8 with a BOM so Excel shows special characters correctly.
/// Saves are crash-safe: written to a temp file first, then swapped in.
/// </summary>
public static class CsvFileStore
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    /// <summary>Loads every data row (the header row is skipped). Rows that cannot be read are skipped,
    /// a warning is shown, and a copy of the original file is kept so nothing is lost silently.</summary>
    public static List<T> Load<T>(string path, Func<string[], T?> parseRow) where T : class
    {
        var items = new List<T>();
        if (!File.Exists(path)) return items;

        int skipped = 0;
        foreach (var fields in ReadRecords(path))
        {
            T? item;
            try { item = parseRow(fields); }
            catch (Exception) { item = null; }

            if (item is null) skipped++;
            else items.Add(item);
        }

        if (skipped > 0)
        {
            string backup = $"{path}.bad-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(path, backup, overwrite: true);
            ConsoleUi.Warn($"{skipped} row(s) in {Path.GetFileName(path)} could not be read and were skipped. " +
                           $"The original file was copied to {Path.GetFileName(backup)}.");
        }
        return items;
    }

    public static void Save<T>(string path, IReadOnlyList<string> header,
                               IEnumerable<T> items, Func<T, string[]> toFields)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var sb = new StringBuilder();
        sb.AppendLine(FormatRow(header));
        foreach (var item in items)
            sb.AppendLine(FormatRow(toFields(item)));

        string temp = path + ".tmp";
        File.WriteAllText(temp, sb.ToString(), Utf8WithBom);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Creates the file with just a header row if it does not exist yet.</summary>
    public static void EnsureFileWithHeader(string path, IReadOnlyList<string> header)
    {
        if (File.Exists(path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, FormatRow(header) + Environment.NewLine, Utf8WithBom);
    }

    public static void AppendRow(string path, IEnumerable<string> fields) =>
        File.AppendAllText(path, FormatRow(fields) + Environment.NewLine, new UTF8Encoding(false));

    /// <summary>All data rows of a CSV file, without the header row.</summary>
    public static List<string[]> ReadRecords(string path)
    {
        if (!File.Exists(path)) return new List<string[]>();
        return Parse(File.ReadAllText(path)).Skip(1).ToList();
    }

    public static string FormatRow(IEnumerable<string> fields) =>
        string.Join(",", fields.Select(Escape));

    private static string Escape(string field) =>
        field.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
            ? "\"" + field.Replace("\"", "\"\"") + "\""
            : field;

    /// <summary>Splits CSV text into records and fields. Handles quoted fields, "" escapes and line breaks inside quotes.</summary>
    public static List<string[]> Parse(string text)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        void EndRecord()
        {
            fields.Add(field.ToString());
            field.Clear();
            bool blankLine = fields.Count == 1 && fields[0].Length == 0;
            if (!blankLine) records.Add(fields.ToArray());
            fields.Clear();
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
            }
            else
            {
                switch (c)
                {
                    case '"': inQuotes = true; break;
                    case ',': fields.Add(field.ToString()); field.Clear(); break;
                    case '\r': break;
                    case '\n': EndRecord(); break;
                    default: field.Append(c); break;
                }
            }
        }

        EndRecord(); // last line when the file does not end with a line break
        return records;
    }
}
