using System.Text;

namespace ExpirationDateChecker;

internal static class Program
{
    private static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            Run();
        }
        catch (Exception ex)
        {
            // Show a readable message instead of a crash, and wait so it can be read.
            ConsoleUi.Error($"The program has to close: {ex.Message}");
            ConsoleUi.Pause();
        }
    }

    private static void Run()
    {
        var auth = new AuthService(AppPaths.UsersFile);
        var inventory = new InventoryManager(AppPaths.InventoryFile);
        var log = new ActivityLog(AppPaths.ActivityLogFile);
        var receipts = new ReceiptService(AppPaths.ReceiptsFile);

        while (true)
        {
            var user = Welcome(auth);
            if (user is null) break;

            bool isCustomer = user.Role == UserRole.Customer;
            log.Write(user, isCustomer ? "Customer session started" : "Logged in");

            if (!isCustomer && user.MustChangePassword)
            {
                ConsoleUi.Warn("You must choose a new password before continuing.");
                PasswordFlow.Change(auth, user, forced: true);
                log.Write(user, "Set a new password (required change)");
                ConsoleUi.Pause();
            }

            MenuBase menu = user.Role switch
            {
                UserRole.Manager  => new ManagerMenu(user, inventory, auth, log, receipts),
                UserRole.Customer => new CustomerMenu(user, inventory, auth, log, new CartStore(), receipts),
                _                 => new CashierMenu(user, inventory, auth, log, receipts)
            };

            menu.Run();
            log.Write(user, isCustomer ? "Customer session ended" : "Logged out");
        }

        ConsoleUi.Clear();
        ConsoleUi.Info("Goodbye!");
    }

    /// <summary>
    /// First screen. Customers go straight in (a guest session, no password); staff log in.
    /// Returns null if the user chose to exit the program.
    /// </summary>
    private static UserAccount? Welcome(AuthService auth)
    {
        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner("SARI-SARI STATUS", "Welcome");
            Console.WriteLine("  1. I am a customer (no password needed)");
            Console.WriteLine("  2. Staff login (cashier / manager)");
            Console.WriteLine("   0. Exit");
            Console.WriteLine();

            int choice = ConsoleInput.ReadMenuChoice(0, 2);
            if (choice == 0) return null;
            if (choice == 1)
                return new UserAccount { Username = "customer", FullName = "Customer", Role = UserRole.Customer };

            var staff = Login(auth);
            if (staff is not null) return staff;
        }
    }

    /// <summary>Returns the logged-in staff account, or null if the user went back.</summary>
    private static UserAccount? Login(AuthService auth)
    {
        int failedAttempts = 0;

        while (true)
        {
            ConsoleUi.Clear();
            ConsoleUi.Banner("SARI-SARI STATUS", "Please log in");

            if (auth.WasSeeded)
            {
                ConsoleUi.Warn("First run: default accounts were created.");
                Console.WriteLine("     manager / manager123   (owner / manager)");
                Console.WriteLine("     cashier / cashier123   (cashier / office)");
                Console.WriteLine("     You will be asked to choose a new password at first login.");
                Console.WriteLine();
            }

            Console.Write("Username (type 'back' to go back): ");
            string? username = Console.ReadLine();
            if (username is null) Environment.Exit(0);               // input closed
            username = username!.Trim();
            if (username.Equals("back", StringComparison.OrdinalIgnoreCase) ||
                username.Equals("exit", StringComparison.OrdinalIgnoreCase)) return null;
            if (username.Length == 0) continue;

            Console.Write("Password: ");
            string password = ConsoleInput.ReadPassword();

            var user = auth.Login(username, password);
            if (user is not null) return user;

            failedAttempts++;
            ConsoleUi.Error("Wrong username or password.");

            if (failedAttempts >= 3)
            {
                ConsoleUi.Warn("Too many failed attempts. Please wait 5 seconds...");
                Thread.Sleep(5000);
                failedAttempts = 0;
            }
            else
            {
                ConsoleUi.Pause();
            }
        }
    }
}
