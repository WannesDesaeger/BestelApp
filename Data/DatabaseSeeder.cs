using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BestelApp.Data;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Database.EnsureCreatedAsync();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { AppRoles.Admin, AppRoles.User })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var adminUsername = configuration["AdminSeed:Username"];
        var adminPassword = configuration["AdminSeed:Password"];

        if (string.IsNullOrWhiteSpace(adminUsername))
        {
            throw new InvalidOperationException("Admin seed username is missing. Set AdminSeed:Username or AdminSeed__Username.");
        }

        var admin = await userManager.FindByNameAsync(adminUsername);
        if (admin is null)
        {
            if (string.IsNullOrWhiteSpace(adminPassword))
            {
                throw new InvalidOperationException("Admin seed password is missing. Set AdminSeed:Password or AdminSeed__Password.");
            }

            admin = new ApplicationUser
            {
                UserName = adminUsername,
                EmailConfirmed = true
            };

            var result = await userManager.CreateAsync(admin, adminPassword);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Admin seed failed: {string.Join(", ", result.Errors.Select(e => e.Description))}");
            }
        }

        if (!await userManager.IsInRoleAsync(admin, AppRoles.Admin))
        {
            await userManager.AddToRoleAsync(admin, AppRoles.Admin);
        }

        if (!await context.Products.AnyAsync())
        {
            context.Products.AddRange(
                new Product { Name = "Cola", Price = 2.50m, Category = ProductCategory.Drank, Description = "Frisdrank" },
                new Product { Name = "Water", Price = 2.00m, Category = ProductCategory.Drank, Description = "Plat water" },
                new Product { Name = "Pils", Price = 2.80m, Category = ProductCategory.Drank, Description = "Tapbier" },
                new Product { Name = "Croque", Price = 6.50m, Category = ProductCategory.Eten, Description = "Ham en kaas" },
                new Product { Name = "Portie kaas", Price = 5.00m, Category = ProductCategory.Eten, Description = "Snackportie" },
                new Product { Name = "Waarborg beker", Price = 1.00m, Category = ProductCategory.Overig, Description = "Herbruikbare beker" });

            await context.SaveChangesAsync();
        }
    }
}
