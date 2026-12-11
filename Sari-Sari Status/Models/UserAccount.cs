namespace ExpirationDateChecker;

public enum UserRole
{
    Manager,   // Business owner / manager
    Cashier,   // Cashier / office employee
    Customer   // Shopper: no account or password; a built-in guest session (see Program.cs)
}

public class UserAccount
{
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public UserRole Role { get; set; }
    public string PasswordHash { get; set; } = "";
    public string Salt { get; set; } = "";
    public bool MustChangePassword { get; set; }

    public string RoleDisplayName => Role switch
    {
        UserRole.Manager  => "Business Owner / Manager",
        UserRole.Customer => "Customer",
        _                 => "Cashier / Office Employee"
    };
}
