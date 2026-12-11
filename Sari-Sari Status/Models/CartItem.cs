namespace ExpirationDateChecker;

/// <summary>One product line in a customer's shopping cart.</summary>
public class CartItem
{
    public string Username { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
}
