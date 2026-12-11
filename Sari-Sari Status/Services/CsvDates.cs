using System.Globalization;

namespace ExpirationDateChecker;


/// One place that decides how dates look in the CSV files and how they are read back.
/// Dates are always WRITTEN as yyyy-MM-dd (e.g. 2026-12-31): Excel in every region recognises it as a
/// date, it never swaps day and month, and it sorts correctly. READING is forgiving, because Excel
/// may rewrite the cells in the computer's regional style when the file is saved from Excel.
/// </summary>
public static class CsvDates
{
    public const string WriteFormat = "yyyy-MM-dd";

    // Order matters for ambiguous dates: month-first is tried before day-first.
    private static readonly string[] ReadFormats =
    {
        "yyyy-MM-dd", "yyyy-M-d", "yyyy/M/d",
        "M/d/yyyy", "MM/dd/yyyy", "M/d/yy",
        "d/M/yyyy", "dd/MM/yyyy",
        "d-MMM-yyyy", "dd-MMM-yyyy", "d MMM yyyy", "MMM d, yyyy", "MMMM d, yyyy",
        // Excel sometimes appends a time of day to a date
        "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss",
        "M/d/yyyy H:mm", "M/d/yyyy H:mm:ss", "M/d/yyyy h:mm:ss tt", "M/d/yyyy h:mm tt"
    };

    public static string ToCsv(DateTime date) =>
        date.ToString(WriteFormat, CultureInfo.InvariantCulture);

    public static bool TryParse(string? text, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        text = text.Trim().Trim('\'');   // tolerate a leading apostrophe added by Excel's text mode
        if (!DateTime.TryParseExact(text, ReadFormats, CultureInfo.InvariantCulture,
                                    DateTimeStyles.AllowWhiteSpaces, out var parsed))
            return false;

        date = parsed.Date;
        return true;
    }
}
