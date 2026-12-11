namespace ExpirationDateChecker;

public static class PasswordFlow
{
    /// <summary>
    /// Asks for a new password (twice). When <paramref name="forced"/> is true (first login / after a reset)
    /// it keeps asking until it succeeds; otherwise the current password is verified first and there is one try.
    /// </summary>
    public static bool Change(AuthService auth, UserAccount user, bool forced)
    {
        if (!forced)
        {
            Console.Write("Current password: ");
            if (auth.Login(user.Username, ConsoleInput.ReadPassword()) is null)
            {
                ConsoleUi.Error("Current password is incorrect.");
                return false;
            }
        }

        while (true)
        {
            Console.Write("New password: ");
            string first = ConsoleInput.ReadPassword();
            Console.Write("Confirm new password: ");
            string second = ConsoleInput.ReadPassword();

            if (first != second)
            {
                ConsoleUi.Error("Passwords do not match.");
            }
            else
            {
                var result = auth.ChangePassword(user, first);
                if (result.Success) { ConsoleUi.Success(result.Message); return true; }
                ConsoleUi.Error(result.Message);
            }

            if (!forced) return false;
        }
    }
}
