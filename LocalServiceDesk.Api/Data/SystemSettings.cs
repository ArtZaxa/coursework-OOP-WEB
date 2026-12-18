namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Глобальные настройки экземпляра системы.
/// </summary>
public class SystemSettings
{
    /// <summary>Фиксированный идентификатор единственной строки настроек.</summary>
    public int Id { get; set; }

    /// <summary>Разрешена ли публичная регистрация новых пользователей.</summary>
    public bool AllowPublicRegistration { get; set; } = true;

    /// <summary>Дата последнего изменения настроек в формате UTC.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Идентификатор пользователя, изменившего настройки.</summary>
    public Guid? UpdatedById { get; set; }
}
