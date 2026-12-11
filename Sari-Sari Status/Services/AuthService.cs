using System.Text.RegularExpressions;

namespace ExpirationDateChecker;

public record OperationResult(bool Success, string Message);

public class AuthService
{
    private static readonly string[] CsvHeader =
        { "Username", "FullName", "Role", "PasswordHash", "Salt", "MustChangePassword" };

    private readonly string _filePath;
    private readonly List<UserAccount> _users;

    /// <summary>True only on the run where the default accounts were just created.</summary>
    public bool WasSeeded { get; private set; }

    public AuthService(string filePath)
    {
        _filePath = filePath;
        _users = CsvFileStore.Load<UserAccount>(filePath, ParseRow);

        if (_users.Count == 0)
        {
            AddInternal("manager", "Store Manager", "manager123", UserRole.Manager, mustChange: true);
            AddInternal("cashier", "Store Cashier", "cashier123", UserRole.Cashier, mustChange: true);
            Save();
            WasSeeded = true;
        }
    }

    public IReadOnlyList<UserAccount> GetAll() => _users.OrderBy(u => u.Username).ToList();

    public UserAccount? Login(string username, string password)
    {
        var user = Find(username);
        if (user is null) return null;
        if (user.Role == UserRole.Customer) return null;   // customers shop without an account
        return PasswordHasher.Verify(password, user.PasswordHash, user.Salt) ? user : null;
    }

    public OperationResult CreateUser(string username, string fullName, string password, UserRole role)
    {
        username = username.Trim();
        if (!Regex.IsMatch(username, @"^[A-Za-z0-9_.-]{3,20}$"))
            return new(false, "Username must be 3-20 characters: letters, numbers, . _ - only.");
        if (Find(username) is not null)
            return new(false, "That username is already taken.");
        if (string.IsNullOrWhiteSpace(fullName))
            return new(false, "Full name is required.");
        var pwCheck = ValidatePassword(password);
        if (!pwCheck.Success) return pwCheck;

        AddInternal(username, fullName.Trim(), password, role, mustChange: true);
        Save();
        return new(true, $"Account '{username}' created. They must change the password at first login.");
    }

    public OperationResult DeleteUser(string username, UserAccount actingUser)
    {
        var target = Find(username);
        if (target is null) return new(false, "No such account.");
        if (ReferenceEquals(target, actingUser)) return new(false, "You cannot delete your own account.");
        if (target.Role == UserRole.Manager && _users.Count(u => u.Role == UserRole.Manager) == 1)
            return new(false, "You cannot delete the last manager account.");

        _users.Remove(target);
        Save();
        return new(true, $"Account '{target.Username}' deleted.");
    }

    public OperationResult ResetPassword(string username, string newPassword)
    {
        var target = Find(username);
        if (target is null) return new(false, "No such account.");
        var pwCheck = ValidatePassword(newPassword);
        if (!pwCheck.Success) return pwCheck;

        (target.PasswordHash, target.Salt) = PasswordHasher.Hash(newPassword);
        target.MustChangePassword = true;
        Save();
        return new(true, $"Password for '{target.Username}' reset. They must change it at next login.");
    }

    public OperationResult ChangePassword(UserAccount user, string newPassword)
    {
        var pwCheck = ValidatePassword(newPassword);
        if (!pwCheck.Success) return pwCheck;
        if (PasswordHasher.Verify(newPassword, user.PasswordHash, user.Salt))
            return new(false, "The new password must be different from the current one.");

        (user.PasswordHash, user.Salt) = PasswordHasher.Hash(newPassword);
        user.MustChangePassword = false;
        Save();
        return new(true, "Password changed.");
    }

    private static OperationResult ValidatePassword(string password) =>
        password.Length < AppSettings.MinPasswordLength
            ? new OperationResult(false, $"Password must be at least {AppSettings.MinPasswordLength} characters.")
            : new OperationResult(true, "");

    private UserAccount? Find(string username) =>
        _users.FirstOrDefault(u => u.Username.Equals(username.Trim(), StringComparison.OrdinalIgnoreCase));

    private void AddInternal(string username, string fullName, string password, UserRole role, bool mustChange)
    {
        var (hash, salt) = PasswordHasher.Hash(password);
        _users.Add(new UserAccount
        {
            Username = username,
            FullName = fullName,
            Role = role,
            PasswordHash = hash,
            Salt = salt,
            MustChangePassword = mustChange
        });
    }

    private void Save() => CsvFileStore.Save(_filePath, CsvHeader, _users, ToFields);

    private static string[] ToFields(UserAccount u) => new[]
    {
        u.Username,
        u.FullName,
        u.Role.ToString(),
        u.PasswordHash,
        u.Salt,
        u.MustChangePassword ? "true" : "false"
    };

    /// <summary>Returns null for an incomplete or invalid row (it is then skipped with a warning).</summary>
    private static UserAccount? ParseRow(string[] f)
    {
        if (f.Length < 6) return null;
        if (string.IsNullOrWhiteSpace(f[0])) return null;
        if (!Enum.TryParse<UserRole>(f[2].Trim(), ignoreCase: true, out var role) || !Enum.IsDefined(role)) return null;
        if (!IsBase64(f[3]) || !IsBase64(f[4])) return null;
        if (!bool.TryParse(f[5].Trim(), out bool mustChange)) return null;

        return new UserAccount
        {
            Username = f[0].Trim(),
            FullName = f[1],
            Role = role,
            PasswordHash = f[3].Trim(),
            Salt = f[4].Trim(),
            MustChangePassword = mustChange
        };
    }

    private static bool IsBase64(string text)
    {
        text = text.Trim();
        return text.Length > 0 && Convert.TryFromBase64String(text, new byte[text.Length], out _);
    }
}
