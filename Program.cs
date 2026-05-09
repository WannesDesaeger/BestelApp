using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Net;
using System.Text;
using BestelApp.Components;
using BestelApp.Components.Account;
using BestelApp.Data;
using BestelApp.Services;
using BestelApp.ViewModels;

var builder = WebApplication.CreateBuilder(args);

var port = builder.Configuration["PORT"];
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthorization();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "Data", "Keys")));

var connectionString = GetPostgresConnectionString(builder.Configuration);
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddDbContextFactory<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString), ServiceLifetime.Scoped);
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = false;
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();
builder.Services.AddSingleton<OrderNotificationService>();
builder.Services.AddScoped<OrderViewModel>();
builder.Services.AddScoped<AdminViewModel>();

var app = builder.Build();

await DatabaseSeeder.SeedAsync(app.Services);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapGet("/admin/export/completed-orders", async (ApplicationDbContext db, HttpContext httpContext) =>
{
    if (httpContext.User.Identity?.IsAuthenticated != true || !httpContext.User.IsInRole(AppRoles.Admin))
    {
        return Results.Forbid();
    }

    var culture = CultureInfo.GetCultureInfo("nl-BE");
    var orders = await db.Orders
        .AsNoTracking()
        .Include(order => order.CreatedByUser)
        .Where(order => order.Status == OrderStatus.Afgerond)
        .OrderByDescending(order => order.CompletedAt ?? order.CreatedAt)
        .ToListAsync();

    var totalRevenue = orders.Sum(order => order.Total);
    var averageOrder = orders.Count == 0 ? 0 : totalRevenue / orders.Count;
    var generatedAt = DateTime.Now.ToString("dd/MM/yyyy HH:mm", culture);
    var fileName = $"afgeronde-bestellingen-{DateTime.Now:yyyyMMdd-HHmm}.xls";

    static string Cell(string? value) => WebUtility.HtmlEncode(value ?? "");
    static string LocalDate(DateTime? utc, CultureInfo culture) =>
        utc is null ? "" : DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", culture);

    var html = new StringBuilder();
    html.AppendLine("""
        <html>
        <head>
            <meta charset="utf-8" />
            <style>
                body { font-family: "Segoe UI", Arial, sans-serif; color: #111827; }
                table { border-collapse: collapse; width: 100%; }
                th, td { border: 1px solid #d1d5db; padding: 8px 10px; vertical-align: top; }
                th { background: #111827; color: #ffffff; font-weight: bold; }
                .title { background: #0f766e; color: #ffffff; font-size: 22px; font-weight: bold; height: 34px; }
                .subtitle { background: #ecfdf5; color: #115e59; font-size: 12px; }
                .metric-label { background: #f3f4f6; color: #4b5563; font-size: 11px; font-weight: bold; text-transform: uppercase; }
                .metric-value { background: #ffffff; color: #111827; font-size: 16px; font-weight: bold; }
                .row-even td { background: #ffffff; }
                .row-odd td { background: #f9fafb; }
                .order-id { color: #0f766e; font-weight: bold; }
                .money { mso-number-format:"€ #,##0.00"; text-align: right; }
                .total-row td { background: #dff3f0; color: #064e3b; font-weight: bold; }
                .spacer { height: 12px; border: 0; background: #ffffff; }
            </style>
        </head>
        <body>
        <table>
        """);
    html.AppendLine($"""
        <tr><td class="title" colspan="6">Afgeronde bestellingen</td></tr>
        <tr><td class="subtitle" colspan="6">Gegenereerd op {Cell(generatedAt)}</td></tr>
        <tr><td class="spacer" colspan="6"></td></tr>
        <tr>
            <td class="metric-label" colspan="2">Totale omzet</td>
            <td class="metric-label" colspan="2">Aantal bestellingen</td>
            <td class="metric-label" colspan="2">Gemiddelde bestelling</td>
        </tr>
        <tr>
            <td class="metric-value money" colspan="2">{totalRevenue.ToString("0.00", culture)}</td>
            <td class="metric-value" colspan="2">{orders.Count}</td>
            <td class="metric-value money" colspan="2">{averageOrder.ToString("0.00", culture)}</td>
        </tr>
        <tr><td class="spacer" colspan="6"></td></tr>
        <tr>
            <th>Order</th>
            <th>Gebruiker</th>
            <th>Aangemaakt</th>
            <th>Afgerond</th>
            <th>Opmerking</th>
            <th>Totaal omzet</th>
        </tr>
        """);

    var rowIndex = 0;
    foreach (var order in orders)
    {
        var rowClass = rowIndex++ % 2 == 0 ? "row-even" : "row-odd";

        html.AppendLine($"""
            <tr class="{rowClass}">
                <td class="order-id">#{order.Id}</td>
                <td>{Cell(order.CreatedByUser?.UserName ?? "Onbekend")}</td>
                <td>{Cell(LocalDate(order.CreatedAt, culture))}</td>
                <td>{Cell(LocalDate(order.CompletedAt, culture))}</td>
                <td>{Cell(order.Note)}</td>
                <td class="money">{order.Total.ToString("0.00", culture)}</td>
            </tr>
            """);
    }

    html.AppendLine($"""
        <tr class="total-row"><td colspan="5">Totale omzet</td><td class="money">{totalRevenue.ToString("0.00", culture)}</td></tr>
        </table>
        </body>
        </html>
        """);

    var bytes = Encoding.UTF8.GetBytes(html.ToString());
    return Results.File(bytes, "application/vnd.ms-excel", fileName);
});
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Add additional endpoints required by the Identity /Account Razor components.
app.MapAdditionalIdentityEndpoints();

app.Run();

static string GetPostgresConnectionString(IConfiguration configuration)
{
    var databaseUrl = configuration["DATABASE_URL"];
    if (!string.IsNullOrWhiteSpace(databaseUrl))
    {
        var uri = new Uri(databaseUrl);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
            SslMode = Npgsql.SslMode.Prefer
        };
        builder["GSS Encryption Mode"] = "Disable";

        return builder.ConnectionString;
    }

    var connectionString = configuration.GetConnectionString("DefaultConnection");
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        return connectionString;
    }

    throw new InvalidOperationException("Connection string 'DefaultConnection' or 'DATABASE_URL' not found.");
}
