namespace LocalServiceDesk.Api.Data;

/// <summary>
/// Роль пользователя внутри одной рабочей группы.
/// </summary>
public enum GroupRole
{
    Member = 0,
    Administrator = 1
}

/// <summary>
/// Состояние членства пользователя в рабочей группе.
/// </summary>
public enum MembershipStatus
{
    Active = 0,
    Removed = 1
}

/// <summary>
/// Рабочая группа с собственным списком участников и задач.
/// </summary>
public class WorkGroup
{
    /// <summary>Уникальный идентификатор группы.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Название, уникальное в пределах системы.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Дополнительное описание назначения группы.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Признак доступности группы.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Дата создания группы в формате UTC.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Идентификатор пользователя, создавшего группу.</summary>
    public Guid CreatedById { get; set; }

    /// <summary>Навигационная ссылка на создателя группы.</summary>
    public ApplicationUser CreatedBy { get; set; } = null!;

    /// <summary>Связанные записи членства.</summary>
    public ICollection<GroupMembership> Memberships { get; set; } = new List<GroupMembership>();
}

/// <summary>
/// Связь пользователя с рабочей группой и его ролью в этой группе.
/// </summary>
public class GroupMembership
{
    /// <summary>Уникальный идентификатор членства.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Идентификатор участника.</summary>
    public Guid UserId { get; set; }

    /// <summary>Навигационная ссылка на участника.</summary>
    public ApplicationUser User { get; set; } = null!;

    /// <summary>Идентификатор рабочей группы.</summary>
    public Guid GroupId { get; set; }

    /// <summary>Навигационная ссылка на рабочую группу.</summary>
    public WorkGroup Group { get; set; } = null!;

    /// <summary>Роль пользователя в текущей группе.</summary>
    public GroupRole GroupRole { get; set; } = GroupRole.Member;

    /// <summary>Текущее состояние членства.</summary>
    public MembershipStatus MembershipStatus { get; set; } = MembershipStatus.Active;

    /// <summary>Дата добавления участника в группу.</summary>
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Идентификатор пользователя, выполнившего добавление.</summary>
    public Guid AddedById { get; set; }
}
