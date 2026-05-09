using System.ComponentModel.DataAnnotations;

namespace BestelApp.Data;

public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    public Order? Order { get; set; }

    public int? ProductId { get; set; }

    [Required, MaxLength(120)]
    public string ProductName { get; set; } = "";

    public ProductCategory ProductCategory { get; set; }

    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }

    public decimal LineTotal { get; set; }
}
