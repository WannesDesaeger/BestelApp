using System.ComponentModel.DataAnnotations;

namespace BestelApp.Data;

public class Order
{
    public int Id { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Lopend;

    public decimal Total { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }

    [Required]
    public string CreatedByUserId { get; set; } = "";

    public ApplicationUser? CreatedByUser { get; set; }

    public List<OrderItem> Items { get; set; } = [];
}
