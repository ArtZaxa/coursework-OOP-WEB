namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Уровни приоритета задачи.
/// </summary>
public enum TicketPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

/// <summary>
/// Состояния жизненного цикла задачи.
/// </summary>
public enum TicketStatus
{
    Open = 0,
    InProgress = 1,
    Blocked = 2,
    Review = 3,
    Done = 4,
    Cancelled = 5
}

/// <summary>
/// Основная сущность задачи, относящейся к одной рабочей группе.
/// </summary>
public class Ticket
{
    /// <summary>Уникальный идентификатор задачи.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Короткий номер задачи для отображения в интерфейсе.</summary>
    public string TicketNumber { get; set; } = string.Empty;

    /// <summary>Краткая формулировка задачи.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Подробное описание задачи.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Идентификатор группы, в которой размещена задача.</summary>
    public Guid GroupId { get; set; }

    /// <summary>Навигационная ссылка на рабочую группу.</summary>
    public WorkGroup Group { get; set; } = null!;

    /// <summary>Идентификатор автора задачи.</summary>
    public Guid CreatedById { get; set; }

    /// <summary>Навигационная ссылка на автора задачи.</summary>
    public ApplicationUser CreatedBy { get; set; } = null!;

    /// <summary>Идентификатор исполнителя; null означает свободную задачу.</summary>
    public Guid? AssigneeId { get; set; }

    /// <summary>Навигационная ссылка на исполнителя.</summary>
    public ApplicationUser? Assignee { get; set; }

    /// <summary>Текущий приоритет задачи.</summary>
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;

    /// <summary>Текущий статус задачи.</summary>
    public TicketStatus Status { get; set; } = TicketStatus.Open;

    /// <summary>Дата создания задачи.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Дата последнего изменения задачи.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Плановый срок выполнения; null означает отсутствие установленного срока.</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>Дата завершения задачи; null означает, что задача не завершена.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Комментарии, относящиеся к задаче.</summary>
    public ICollection<TicketComment> Comments { get; set; } = new List<TicketComment>();

    /// <summary>История изменений задачи.</summary>
    public ICollection<TicketHistory> History { get; set; } = new List<TicketHistory>();
}

/// <summary>
/// Комментарий участника рабочей группы к задаче.
/// </summary>
public class TicketComment
{
    /// <summary>Уникальный идентификатор комментария.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Идентификатор задачи, к которой относится комментарий.</summary>
    public Guid TicketId { get; set; }

    /// <summary>Навигационная ссылка на задачу.</summary>
    public Ticket Ticket { get; set; } = null!;

    /// <summary>Идентификатор автора комментария.</summary>
    public Guid AuthorId { get; set; }

    /// <summary>Навигационная ссылка на автора комментария.</summary>
    public ApplicationUser Author { get; set; } = null!;

    /// <summary>Текст комментария.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Дата создания комментария.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Неизменяемая запись о событии, произошедшем с задачей.
/// </summary>
public class TicketHistory
{
    /// <summary>Уникальный идентификатор записи истории.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Идентификатор задачи.</summary>
    public Guid TicketId { get; set; }

    /// <summary>Навигационная ссылка на задачу.</summary>
    public Ticket Ticket { get; set; } = null!;

    /// <summary>Идентификатор пользователя, выполнившего действие.</summary>
    public Guid ChangedById { get; set; }

    /// <summary>Навигационная ссылка на пользователя, выполнившего действие.</summary>
    public ApplicationUser ChangedBy { get; set; } = null!;

    /// <summary>Код типа события, например Created или StatusChanged.</summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>Значение поля до изменения.</summary>
    public string? OldValue { get; set; }

    /// <summary>Значение поля после изменения.</summary>
    public string? NewValue { get; set; }

    /// <summary>Дата фиксации события.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
