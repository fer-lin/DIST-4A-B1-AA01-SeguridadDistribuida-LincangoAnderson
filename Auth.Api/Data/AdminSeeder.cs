using Auth.Api.Models;
using Microsoft.AspNetCore.Identity;

namespace Auth.Api.Data;

/// <summary>
/// Crea los roles obligatorios (Cliente, Administrador) y realiza el seeding seguro
/// del administrador inicial leyendo sus credenciales desde User Secrets o variables de entorno.
/// </summary>
public static class AdminSeeder
{
    public const string RolCliente = "Cliente";
    public const string RolAdministrador = "Administrador";

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AdminSeeder");
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        foreach (var roleName in new[] { RolCliente, RolAdministrador })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
                logger.LogInformation("Rol '{Role}' creado en AuthDB.", roleName);
            }
        }

        var adminEmail = configuration["SeedAdmin:Email"];
        var adminPassword = configuration["SeedAdmin:Password"];
        var adminFullName = configuration["SeedAdmin:FullName"] ?? "Administrador Principal";

        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogWarning(
                "SeedAdmin no configurado en User Secrets/variables de entorno. Configure 'SeedAdmin:Email' y 'SeedAdmin:Password' para crear el administrador inicial.");
            return;
        }

        var normalizedEmail = adminEmail.Trim().ToLowerInvariant();
        var existingAdmins = await userManager.GetUsersInRoleAsync(RolAdministrador);
        if (existingAdmins.Any(a => a.EstaActivo))
        {
            return;
        }

        var existingUser = await userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser is null)
        {
            var adminUser = new ApplicationUser
            {
                UserName = normalizedEmail,
                Email = normalizedEmail,
                EmailConfirmed = true,
                NombreCompleto = adminFullName.Trim(),
                EstaActivo = true,
                FechaCreacionUtc = DateTime.UtcNow
            };

            var createResult = await userManager.CreateAsync(adminUser, adminPassword);
            if (!createResult.Succeeded)
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                logger.LogError("No se pudo crear el administrador inicial: {Errors}", errors);
                return;
            }

            await userManager.AddToRoleAsync(adminUser, RolAdministrador);
            logger.LogInformation("Administrador inicial '{Email}' creado con éxito en AuthDB.", normalizedEmail);
        }
        else if (!await userManager.IsInRoleAsync(existingUser, RolAdministrador))
        {
            await userManager.AddToRoleAsync(existingUser, RolAdministrador);
            existingUser.EstaActivo = true;
            await userManager.UpdateAsync(existingUser);
            logger.LogInformation("Rol Administrador asignado al usuario existente '{Email}'.", normalizedEmail);
        }
    }
}
