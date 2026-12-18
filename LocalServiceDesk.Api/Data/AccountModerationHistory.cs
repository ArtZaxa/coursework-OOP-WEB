namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Тип глобального решения, принятого Root Administrator в отношении учётной записи.
/// </summary>
public enum AccountModerationAction
{
    Approved = 0,
    Rejected = 1,
    Blocked = 2,
    Unblocked = 3,
    Reopened = 4
}

/// <summary>
/// Неизменяемая запись аудита глобальных действий над пользовательскими аккаунтами.
/// </summary>
public class AccountModerationHistory
{
    /// <summary>Уникальный идентификатор события аудита.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Идентификатор аккаунта, к которому применено решение.</summary>
    public Guid TargetUserId { get; set; }

    /// <summary>Ссылка на аккаунт, состояние которого было изменено.</summary>
    public ApplicationUser TargetUser { get; set; } = null!;

    /// <summary>Идентификатор Root Administrator, выполнившего действие.</summary>
    public Guid ActorUserId { get; set; }

    /// <summary>Ссылка на Root Administrator, выполнившего действие.</summary>
    public ApplicationUser ActorUser { get; set; } = null!;

    /// <summary>Тип выполненного глобального действия.</summary>
    public AccountModerationAction ActionType { get; set; }

    /// <summary>Статус аккаунта до выполнения решения.</summary>
    public AccountStatus PreviousStatus { get; set; }

    /// <summary>Статус аккаунта после выполнения решения.</summary>
    public AccountStatus NewStatus { get; set; }

    /// <summary>Причина решения, указанная администратором; поле необязательное.</summary>
    public string? Reason { get; set; }

    /// <summary>Дата и время фиксации решения в UTC.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
