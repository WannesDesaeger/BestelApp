using System.ComponentModel.DataAnnotations;
using System.Globalization;
using BestelApp.Data;
using BestelApp.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BestelApp.ViewModels;

public sealed class AdminViewModel(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    UserManager<ApplicationUser> userManager,
    OrderNotificationService notifications) : IDisposable
{
    private static readonly CultureInfo BelgianCulture = CultureInfo.GetCultureInfo("nl-BE");
    private readonly Dictionary<int, int> manualCart = [];
    private bool initialized;
    private int? editingProductId;

    public event Func<Task>? Changed;

    public AdminTab ActiveTab { get; set; } = AdminTab.RunningOrders;

    public List<Order> RunningOrders { get; private set; } = [];

    public List<Order> CompletedOrders { get; private set; } = [];

    public List<Product> Products { get; private set; } = [];

    public List<ApplicationUser> Users { get; private set; } = [];

    public ProductFormModel ProductForm { get; private set; } = ProductFormModel.New();

    public OrderEditFormModel? OrderEditForm { get; private set; }

    public UserFormModel UserForm { get; set; } = new();

    public IReadOnlyDictionary<int, int> ManualCart => manualCart;

    public bool IsEditingProduct => editingProductId is not null;

    public bool IsEditingOrder => OrderEditForm is not null;

    public string? UserMessage { get; private set; }

    public string? ProductMessage { get; private set; }

    public string? ManualMessage { get; private set; }

    public string? ManualUserId { get; set; }

    public string? ManualNote { get; set; }

    public decimal ManualTotal => manualCart
        .Select(entry => Products.FirstOrDefault(product => product.Id == entry.Key)?.Price * entry.Value ?? 0)
        .Sum();

    public async Task InitializeAsync()
    {
        if (!initialized)
        {
            notifications.OrdersChanged += OnOrdersChangedAsync;
            initialized = true;
        }

        await LoadDataAsync();
    }

    public async Task LoadDataAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        RunningOrders = await OrderQuery(db)
            .Where(order => order.Status == OrderStatus.Lopend)
            .OrderByDescending(order => order.CreatedAt)
            .ToListAsync();

        CompletedOrders = await OrderQuery(db)
            .Where(order => order.Status == OrderStatus.Afgerond)
            .OrderByDescending(order => order.CompletedAt ?? order.CreatedAt)
            .Take(30)
            .ToListAsync();

        Products = await db.Products.AsNoTracking()
            .OrderBy(product => product.Category)
            .ThenBy(product => product.Name)
            .ToListAsync();

        Users = await userManager.Users.OrderBy(user => user.UserName).ToListAsync();
    }

    public async Task CompleteOrderAsync(int orderId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders.FindAsync(orderId);
        if (order is null)
        {
            return;
        }

        order.Status = OrderStatus.Afgerond;
        order.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await LoadDataAsync();
        await notifications.NotifyOrdersChangedAsync();
    }

    public async Task DeleteOrderAsync(int orderId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders.Include(item => item.Items).FirstOrDefaultAsync(order => order.Id == orderId);
        if (order is null)
        {
            return;
        }

        db.Orders.Remove(order);
        await db.SaveChangesAsync();
        if (OrderEditForm?.OrderId == orderId)
        {
            OrderEditForm = null;
        }
        await LoadDataAsync();
        await notifications.NotifyOrdersChangedAsync();
    }

    public async Task StartEditOrderAsync(int orderId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders
            .AsNoTracking()
            .Include(order => order.Items)
            .FirstOrDefaultAsync(order => order.Id == orderId && order.Status == OrderStatus.Lopend);

        if (order is null)
        {
            OrderEditForm = null;
            return;
        }

        var existingQuantities = order.Items
            .Where(item => item.ProductId is not null)
            .ToDictionary(item => item.ProductId!.Value, item => item.Quantity);

        var lines = Products
            .Where(product => product.IsActive || existingQuantities.ContainsKey(product.Id))
            .OrderBy(product => product.Category)
            .ThenBy(product => product.Name)
            .Select(product => new OrderEditLineModel
            {
                ProductId = product.Id,
                ProductName = product.Name,
                ProductCategory = product.Category,
                UnitPrice = product.Price,
                Quantity = existingQuantities.GetValueOrDefault(product.Id)
            })
            .ToList();

        OrderEditForm = new OrderEditFormModel
        {
            OrderId = order.Id,
            Note = order.Note,
            Lines = lines
        };
    }

    public void CancelEditOrder()
    {
        OrderEditForm = null;
    }

    public void ChangeEditOrderQuantity(int productId, int delta)
    {
        var line = OrderEditForm?.Lines.FirstOrDefault(line => line.ProductId == productId);
        if (line is null)
        {
            return;
        }

        line.Quantity = Math.Max(0, line.Quantity + delta);
    }

    public async Task SaveEditedOrderAsync()
    {
        if (OrderEditForm is null)
        {
            return;
        }

        var selectedLines = OrderEditForm.Lines
            .Where(line => line.Quantity > 0)
            .ToList();

        if (!selectedLines.Any())
        {
            OrderEditForm.Message = "Een bestelling moet minstens een product bevatten.";
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders
            .Include(order => order.Items)
            .FirstOrDefaultAsync(order => order.Id == OrderEditForm.OrderId && order.Status == OrderStatus.Lopend);

        if (order is null)
        {
            OrderEditForm = null;
            return;
        }

        db.OrderItems.RemoveRange(order.Items);
        order.Note = string.IsNullOrWhiteSpace(OrderEditForm.Note) ? null : OrderEditForm.Note.Trim();
        order.Items = selectedLines.Select(line => new OrderItem
        {
            ProductId = line.ProductId,
            ProductName = line.ProductName,
            ProductCategory = line.ProductCategory,
            UnitPrice = line.UnitPrice,
            Quantity = line.Quantity,
            LineTotal = line.LineTotal
        }).ToList();
        order.Total = order.Items.Sum(item => item.LineTotal);

        await db.SaveChangesAsync();
        OrderEditForm = null;
        await LoadDataAsync();
        await notifications.NotifyOrdersChangedAsync();
    }

    public async Task SaveProductAsync()
    {
        ProductMessage = null;
        await using var db = await dbFactory.CreateDbContextAsync();
        if (editingProductId is null)
        {
            db.Products.Add(ProductForm.ToProduct());
        }
        else
        {
            var product = await db.Products.FindAsync(editingProductId.Value);
            ProductForm.ApplyTo(product);
        }

        await db.SaveChangesAsync();
        ResetProductForm();
        await LoadDataAsync();
    }

    public async Task DeleteProductAsync(int productId)
    {
        ProductMessage = null;
        await using var db = await dbFactory.CreateDbContextAsync();
        var product = await db.Products.FindAsync(productId);
        if (product is null)
        {
            return;
        }

        var isUsedInOrders = await db.OrderItems.AnyAsync(item => item.ProductId == productId);
        if (isUsedInOrders)
        {
            product.IsActive = false;
            ProductMessage = $"{product.Name} zit al in bestellingen en werd daarom inactief gezet.";
        }
        else
        {
            db.Products.Remove(product);
            ProductMessage = $"{product.Name} werd verwijderd.";
        }

        if (editingProductId == productId)
        {
            ResetProductForm();
        }

        await db.SaveChangesAsync();
        await LoadDataAsync();
    }

    public void EditProduct(Product product)
    {
        editingProductId = product.Id;
        ProductForm = ProductFormModel.FromProduct(product);
    }

    public void ResetProductForm()
    {
        editingProductId = null;
        ProductForm = ProductFormModel.New();
    }

    public async Task CreateUserAsync()
    {
        UserMessage = null;
        var username = UserForm.Username.Trim();
        var user = new ApplicationUser
        {
            UserName = username,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(user, UserForm.Password);
        if (!result.Succeeded)
        {
            UserMessage = string.Join(", ", result.Errors.Select(error => error.Description));
            return;
        }

        await userManager.AddToRoleAsync(user, AppRoles.User);
        UserForm = new();
        UserMessage = "User aangemaakt.";
        await LoadDataAsync();
    }

    public void ChangeManualQuantity(int productId, int delta)
    {
        var quantity = manualCart.GetValueOrDefault(productId) + delta;
        if (quantity <= 0)
        {
            manualCart.Remove(productId);
        }
        else
        {
            manualCart[productId] = quantity;
        }
    }

    public async Task CreateManualOrderAsync()
    {
        ManualMessage = null;
        if (string.IsNullOrWhiteSpace(ManualUserId))
        {
            ManualMessage = "Kies eerst een gebruiker.";
            return;
        }

        var items = Products
            .Where(product => manualCart.ContainsKey(product.Id) && manualCart[product.Id] > 0)
            .Select(product => new OrderItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                ProductCategory = product.Category,
                UnitPrice = product.Price,
                Quantity = manualCart[product.Id],
                LineTotal = product.Price * manualCart[product.Id]
            })
            .ToList();

        if (!items.Any())
        {
            ManualMessage = "Voeg minstens een product toe.";
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        db.Orders.Add(new Order
        {
            CreatedByUserId = ManualUserId,
            Note = string.IsNullOrWhiteSpace(ManualNote) ? null : ManualNote.Trim(),
            Total = items.Sum(item => item.LineTotal),
            Items = items
        });
        await db.SaveChangesAsync();

        manualCart.Clear();
        ManualNote = null;
        ManualMessage = "Bestelling aangemaakt.";
        await LoadDataAsync();
        await notifications.NotifyOrdersChangedAsync();
    }

    private static IQueryable<Order> OrderQuery(ApplicationDbContext db) =>
        db.Orders.AsNoTracking()
            .Include(order => order.CreatedByUser)
            .Include(order => order.Items);

    private async Task OnOrdersChangedAsync()
    {
        await LoadDataAsync();
        if (Changed is not null)
        {
            await Changed.Invoke();
        }
    }

    public static string DisplayUser(Order order) => order.CreatedByUser?.UserName ?? "Onbekende gebruiker";

    public static string LocalTime(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM HH:mm");

    public static string CategoryLabel(ProductCategory category) => OrderViewModel.CategoryLabel(category);

    public static string Money(decimal amount) => amount.ToString("C", BelgianCulture);

    public void Dispose()
    {
        notifications.OrdersChanged -= OnOrdersChangedAsync;
    }

    public string TabButtonClass(AdminTab tab) => ActiveTab == tab ? "active" : "";

    public sealed class ProductFormModel
    {
        [Required, MaxLength(120)]
        public string Name { get; set; } = "";

        [Range(0, 9999)]
        public decimal Price { get; set; } = 0.00m;

        [MaxLength(300)]
        public string? Description { get; set; }

        public ProductCategory Category { get; set; }

        public bool IsActive { get; set; }

        public static ProductFormModel New() => new()
        {
            Category = ProductCategory.Drank,
            IsActive = true
        };

        public static ProductFormModel FromProduct(Product product) => new()
        {
            Name = product.Name,
            Price = product.Price,
            Description = product.Description,
            Category = product.Category,
            IsActive = product.IsActive
        };

        public Product ToProduct() => new()
        {
            Name = Name.Trim(),
            Price = Price,
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Category = Category,
            IsActive = IsActive
        };

        public void ApplyTo(Product? product)
        {
            if (product is null)
            {
                return;
            }

            product.Name = Name.Trim();
            product.Price = Price;
            product.Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
            product.Category = Category;
            product.IsActive = IsActive;
        }
    }

    public sealed class UserFormModel
    {
        [Required, MinLength(3), MaxLength(80)]
        public string Username { get; set; } = "";

        [Required, MinLength(6)]
        public string Password { get; set; } = "";
    }

    public sealed class OrderEditFormModel
    {
        public int OrderId { get; set; }

        [MaxLength(300)]
        public string? Note { get; set; }

        public string? Message { get; set; }

        public List<OrderEditLineModel> Lines { get; set; } = [];

        public decimal Total => Lines.Sum(line => line.LineTotal);
    }

    public sealed class OrderEditLineModel
    {
        public int ProductId { get; set; }

        public string ProductName { get; set; } = "";

        public ProductCategory ProductCategory { get; set; }

        public decimal UnitPrice { get; set; }

        public int Quantity { get; set; }

        public decimal LineTotal => UnitPrice * Quantity;
    }
}

public enum AdminTab
{
    RunningOrders,
    CompletedOrders,
    Products,
    Users,
    ManualOrder
}
