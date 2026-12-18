namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Состояния приглашения пользователя в рабочую группу.
/// </summary>
public enum InvitationStatus
{
    Pending = 0,
    Accepted = 1,
    Declined = 2,
    Revoked = 3,
    Expired = 4
}

/// <summary>
/// Приглашение зарегистрированного пользователя в рабочую группу.
/// </summary>
public class GroupInvitation
{
    /// <summary>Уникальный идентификатор приглашения.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Идентификатор группы, в которую отправлено приглашение.</summary>
    public Guid GroupId { get; set; }

    /// <summary>Навигационная ссылка на группу.</summary>
    public WorkGroup Group { get; set; } = null!;

    /// <summary>Идентификатор приглашаемого пользователя.</summary>
    public Guid InvitedUserId { get; set; }

    /// <summary>Навигационная ссылка на приглашаемого пользователя.</summary>
    public ApplicationUser InvitedUser { get; set; } = null!;

    /// <summary>Идентификатор пользователя, отправившего приглашение.</summary>
    public Guid InvitedByUserId { get; set; }

    /// <summary>Текущее состояние приглашения.</summary>
    public InvitationStatus Status { get; set; } = InvitationStatus.Pending;

    /// <summary>Дата создания приглашения.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Срок действия приглашения; по умолчанию семь дней с момента создания.</summary>
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(7);
}
