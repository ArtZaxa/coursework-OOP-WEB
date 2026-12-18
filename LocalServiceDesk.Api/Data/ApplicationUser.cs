using Microsoft.AspNetCore.Identity;

namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Состояния обычной учётной записи в процессе регистрации и использования системы.
/// </summary>
public enum AccountStatus
{
    PendingVerification = 0,
    Active = 1,
    Rejected = 2,
    Blocked = 3
}

/// <summary>
/// Глобальная роль пользователя на уровне всего экземпляра приложения.
/// </summary>
public enum SystemRole
{
    None = 0,
    RootAdministrator = 1
}

/// <summary>
/// Пользовательская сущность Identity с дополнительными полями профиля и системного статуса.
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
    /// <summary>Имя, отображаемое в интерфейсе.</summary>
    public string FirstName { get; set; } = string.Empty;

    /// <summary>Фамилия, отображаемая в интерфейсе.</summary>
    public string LastName { get; set; } = string.Empty;

    /// <summary>Состояние допуска к работе в системе.</summary>
    public AccountStatus AccountStatus { get; set; } = AccountStatus.PendingVerification;

    /// <summary>Глобальная системная роль, не связанная с ролью внутри группы.</summary>
    public SystemRole SystemRole { get; set; } = SystemRole.None;

    /// <summary>Дата создания учётной записи в формате UTC.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Дата последнего успешного входа; null означает отсутствие входов.</summary>
    public DateTime? LastLoginAt { get; set; }
}
