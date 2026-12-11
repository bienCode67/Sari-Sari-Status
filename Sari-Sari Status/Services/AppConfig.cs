namespace ExpirationDateChecker;

public static class AppSettings
{
    /// <summary>Batches expiring within this many days are flagged "Expiring soon".</summary>
    public const int WarningDays = 7;

    public const int MinPasswordLength = 6;

    /// <summary>Discount on batches that are "Expiring soon" (within <see cref="WarningDays"/> days).</summary>
    public const decimal NearExpiryDiscountRate = 0.10m;

    /// <summary>How many best sellers the popularity list shows.</summary>
    public const int PopularCount = 5;

    /// <summary>The popularity list counts sales validated within this many months.</summary>
    public const int PopularityMonths = 12;
}

public static class AppPaths
{
    /// <summary>All CSV data files live in this folder, next to the running program.</summary>
    public static string DataDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "Data");

    public static string InventoryFile => Path.Combine(DataDirectory, "inventory.csv");
    public static string UsersFile => Path.Combine(DataDirectory, "users.csv");
    public static string ActivityLogFile => Path.Combine(DataDirectory, "activity.csv");
    public static string ReceiptsFile => Path.Combine(DataDirectory, "receipts.csv");
}
