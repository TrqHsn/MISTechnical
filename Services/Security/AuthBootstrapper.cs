using ADApi.Models.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ADApi.Services.Security;

public static class AuthBootstrapper
{
    public static async Task InitializeDatabaseAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await db.Database.MigrateAsync();
        await AuthDataInitializer.InitializeAsync(
            db,
            scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>());
    }

    public static async Task CreateInitialAdminAsync(IServiceProvider services, string username)
    {
        await InitializeDatabaseAsync(services);
        await using var scope = services.CreateAsyncScope();
        var serviceProvider = scope.ServiceProvider;
        var users = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.Users.AnyAsync(user => user.UserName == username))
            throw new InvalidOperationException($"The account '{username}' already exists.");
        var activeAdmins = await users.GetUsersInRoleAsync("Admin");
        if (activeAdmins.Count > 0)
            throw new InvalidOperationException("An administrator already exists; bootstrap is disabled.");

        Console.Write($"Password for initial administrator '{username}': ");
        var password = ReadPassword();
        Console.WriteLine();
        Console.Write("Confirm password: ");
        var confirmation = ReadPassword();
        Console.WriteLine();

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
            throw new InvalidOperationException("The passwords did not match.");

        var user = new ApplicationUser
        {
            UserName = username,
            DisplayName = "Administrator",
            IsActive = true,
            LockoutEnabled = true
        };
        var createResult = await users.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            var codes = string.Join(", ", createResult.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Initial administrator creation failed: {codes}");
        }

        var roleResult = await users.AddToRoleAsync(user, "Admin");
        if (!roleResult.Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException(
                $"Could not assign the Admin role: {string.Join(", ", roleResult.Errors.Select(error => error.Code))}");
        }

        await WriteBootstrapAuditAsync(serviceProvider, user.Id);
        Console.WriteLine("Initial administrator created. Remove the bootstrap command from your deployment procedure.");
    }

    public static async Task ResetAdminPasswordAsync(IServiceProvider services, string username)
    {
        await InitializeDatabaseAsync(services);
        await using var scope = services.CreateAsyncScope();
        var serviceProvider = scope.ServiceProvider;
        var users = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(username);
        if (user is null || !user.IsActive || !await users.IsInRoleAsync(user, "Admin"))
            throw new InvalidOperationException($"Active administrator account '{username}' was not found.");

        Console.Write($"New password for administrator '{username}': ");
        var password = ReadPassword();
        Console.WriteLine();
        Console.Write("Confirm new password: ");
        var confirmation = ReadPassword();
        Console.WriteLine();

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
            throw new InvalidOperationException("The passwords did not match.");

        var resetToken = await users.GeneratePasswordResetTokenAsync(user);
        var resetResult = await users.ResetPasswordAsync(user, resetToken, password);
        if (!resetResult.Succeeded)
        {
            var codes = string.Join(", ", resetResult.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Administrator password reset failed: {codes}");
        }

        var unlockResult = await users.SetLockoutEndDateAsync(user, null);
        if (!unlockResult.Succeeded)
        {
            var codes = string.Join(", ", unlockResult.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Administrator unlock failed: {codes}");
        }

        var failedCountResult = await users.ResetAccessFailedCountAsync(user);
        if (!failedCountResult.Succeeded)
        {
            var codes = string.Join(", ", failedCountResult.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Administrator lockout reset failed: {codes}");
        }

        await serviceProvider.GetRequiredService<IAuthSessionService>()
            .RevokeAllSessionsAsync(user.Id, CancellationToken.None);

        var db = serviceProvider.GetRequiredService<AuthDbContext>();
        db.AuditLogs.Add(new AuditLogEntry
        {
            TargetUserId = user.Id,
            Action = "AdminPasswordReset",
            Details = "Administrator password reset through the local recovery command."
        });
        await db.SaveChangesAsync();

        Console.WriteLine("Administrator password reset. All active sessions were revoked.");
    }

    private static async Task WriteBootstrapAuditAsync(IServiceProvider services, string userId)
    {
        var db = services.GetRequiredService<AuthDbContext>();
        db.AuditLogs.Add(new AuditLogEntry
        {
            TargetUserId = userId,
            Action = "InitialAdminCreated",
            Details = "Initial administrator created through the interactive bootstrap."
        });
        await db.SaveChangesAsync();
    }

    private static string ReadPassword()
    {
        var value = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
                return value.ToString();
            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                    value.Length--;
                continue;
            }
            if (!char.IsControl(key.KeyChar))
                value.Append(key.KeyChar);
        }
    }
}
