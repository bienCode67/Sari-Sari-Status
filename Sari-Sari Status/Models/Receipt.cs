namespace ExpirationDateChecker;

public enum ReceiptStatus
{
    Pending,    // created by the customer, waiting for the cashier
    Validated,  // cashier approved it; the stock has been subtracted
    Rejected    // cashier turned it down; stock was never touched
}

public class ReceiptLine
{
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }

    /// <summary>Which batches the units were taken from. Empty until the receipt is validated.</summary>
    public string Batches { get; set; } = "";

    /// <summary>Price of one unit (the average, if the units came from batches with different prices). 0 = no price set.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>What this line costs in total (quantity x price, summed over the batches used).</summary>
    public decimal LineTotal { get; set; }
}

public class Receipt
{
    public string Number { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public string CustomerName { get; set; } = "";
    public string Username { get; set; } = "";
    public ReceiptStatus Status { get; set; } = ReceiptStatus.Pending;
    public string ValidatedBy { get; set; } = "";
    public DateTime? ValidatedAt { get; set; }
    public List<ReceiptLine> Lines { get; set; } = new();

    public int TotalUnits => Lines.Sum(l => l.Quantity);
    public decimal TotalPrice => Lines.Sum(l => l.LineTotal);
}
