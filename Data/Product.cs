using System.ComponentModel.DataAnnotations;

namespace BestelApp.Data;

public class Product
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string Name { get; set; } = "";

    [Range(0, 9999)]
    public decimal Price { get; set; }

    [MaxLength(300)]
    public string? Description { get; set; }

    public ProductCategory Category { get; set; }

    public bool IsActive { get; set; } = true;
}
