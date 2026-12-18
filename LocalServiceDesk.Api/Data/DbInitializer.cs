using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Содержит процедуры первоначальной настройки системных учётных записей.
/// </summary>
public static class DbInitializer
{
    /// <summary>
    /// Создаёт Root Administrator с указанным адресом электронной почты.
    /// Каждый вызов может создать нового Root, если email ещё не используется.
    /// </summary>
    public static async Task<bool> BootstrapRootAsync(
        IServiceProvider serviceProvider,
        string email,
        string password)
    {
        using var scope = serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var normalizedEmail = email.Trim();
        if (!new EmailAddressAttribute().IsValid(normalizedEmail))
        {
            Console.WriteLine("ОШИБКА: указан некорректный адрес электронной почты.");
            return false;
        }

        // Уникальность email сохраняется для всех пользователей, включая Root.
        var existingUser = await userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser != null)
        {
            Console.WriteLine("ОШИБКА: пользователь с таким email уже существует.");
            return false;
        }

        var rootUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = true,
            FirstName = "System",
            LastName = "Root",
            AccountStatus = AccountStatus.Active,
            SystemRole = SystemRole.RootAdministrator,
            CreatedAt = DateTime.UtcNow
        };

        // Создание выполняется через Identity, поэтому пароль сохраняется только как хэш.
        var result = await userManager.CreateAsync(rootUser, password);
        if (result.Succeeded)
        {
            Console.WriteLine($"Root Administrator {normalizedEmail} успешно создан.");
            return true;
        }

        Console.WriteLine("ОШИБКА при создании Root Administrator:");
        foreach (var error in result.Errors)
        {
            Console.WriteLine($"- {error.Description}");
        }

        return false;
    }
}
