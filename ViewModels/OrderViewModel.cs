using System.Globalization;
using System.Security.Claims;
using BestelApp.Data;
using BestelApp.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace BestelApp.ViewModels;

public sealed class OrderViewModel(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AuthenticationStateProvider authenticationStateProvider,
    OrderNotificationService notifications)
{
    private static readonly CultureInfo BelgianCulture = CultureInfo.GetCultureInfo("nl-BE");
    private readonly Dictionary<int, int> cart = [];

    public List<Product> Products { get; private set; } = [];

    public string SearchText { get; set; } = "";

    public string? Note { get; set; }

    public string? StatusMessage { get; private set; }

    public ProductCategory? SelectedCategory { get; set; }

    public bool IsLoading { get; private set; } = true;

    public bool IsSubmitting { get; private set; }

    public bool CartOpen { get; set; }

    public IEnumerable<Product> VisibleProducts => Products
        .Where(product => product.IsActive)
        .Where(product => SelectedCategory is null || product.Category == SelectedCategory)
        .Where(product => string.IsNullOrWhiteSpace(SearchText)
            || product.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || (product.Description?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ?? false))
        .OrderBy(product => product.Category)
        .ThenBy(product => product.Name);

    public IEnumerable<CartLineViewModel> CartLines => cart
        .Select(entry => new CartLineViewModel(Products.First(product => product.Id == entry.Key), entry.Value))
        .Where(line => line.Quantity > 0);

    public int CartItemCount => cart.Values.Sum();

    public decimal CartTotal => CartLines.Sum(line => line.Product.Price * line.Quantity);

    public async Task InitializeAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        Products = await db.Products.AsNoTracking()
            .OrderBy(product => product.Category)
            .ThenBy(product => product.Name)
            .ToListAsync();
        IsLoading = false;
    }

    public void AddToCart(int productId)
    {
        cart[productId] = cart.GetValueOrDefault(productId) + 1;
        StatusMessage = null;
    }

    public void ChangeQuantity(int productId, int delta)
    {
        var newQuantity = cart.GetValueOrDefault(productId) + delta;
        if (newQuantity <= 0)
        {
            cart.Remove(productId);
        }
        else
        {
            cart[productId] = newQuantity;
        }
    }

    public async Task PlaceOrderAsync()
    {
        if (!cart.Any())
        {
            return;
        }

        IsSubmitting = true;
        StatusMessage = null;

        var authState = await authenticationStateProvider.GetAuthenticationStateAsync();
        var userId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            StatusMessage = "Je sessie is verlopen. Log opnieuw in.";
            IsSubmitting = false;
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var productIds = cart.Keys.ToList();
        var orderProducts = await db.Products
            .Where(product => productIds.Contains(product.Id) && product.IsActive)
            .ToListAsync();

        var items = orderProducts
            .Select(product =>
            {
                var quantity = cart[product.Id];
                return new OrderItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    ProductCategory = product.Category,
                    UnitPrice = product.Price,
                    Quantity = quantity,
                    LineTotal = product.Price * quantity
                };
            })
            .Where(item => item.Quantity > 0)
            .ToList();

        if (!items.Any())
        {
            StatusMessage = "Deze producten zijn niet meer beschikbaar.";
            IsSubmitting = false;
            return;
        }

        db.Orders.Add(new Order
        {
            CreatedByUserId = userId,
            Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
            Total = items.Sum(item => item.LineTotal),
            Items = items
        });
        await db.SaveChangesAsync();
        await notifications.NotifyOrdersChangedAsync();

        cart.Clear();
        Note = null;
        CartOpen = false;
        StatusMessage = "Bestelling verzonden.";
        IsSubmitting = false;
    }

    public string CategoryButtonClass(ProductCategory? category) =>
        SelectedCategory == category ? "active" : "";

    public static string CategoryLabel(ProductCategory category) => category switch
    {
        ProductCategory.Drank => "Drank",
        ProductCategory.Eten => "Eten",
        _ => "Overig"
    };

    public static string Money(decimal amount) => amount.ToString("C", BelgianCulture);

    public sealed record CartLineViewModel(Product Product, int Quantity);
}
