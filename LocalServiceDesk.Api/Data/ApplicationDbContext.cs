using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;


/// <summary>
/// Предоставляет доступ к данным приложения и настраивает связи между сущностями.
/// </summary>
public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    /// <summary>Глобальные настройки экземпляра системы.</summary>
    public DbSet<SystemSettings> SystemSettings { get; set; }

    /// <summary>Рабочие группы.</summary>
    public DbSet<WorkGroup> WorkGroups { get; set; }

    /// <summary>Связи пользователей с рабочими группами.</summary>
    public DbSet<GroupMembership> GroupMemberships { get; set; }

    /// <summary>Приглашения в рабочие группы.</summary>
    public DbSet<GroupInvitation> GroupInvitations { get; set; }

    /// <summary>Задачи рабочих групп.</summary>
    public DbSet<Ticket> Tickets { get; set; }

    /// <summary>Комментарии к задачам.</summary>
    public DbSet<TicketComment> TicketComments { get; set; }

    /// <summary>История изменений задач.</summary>
    public DbSet<TicketHistory> TicketHistories { get; set; }

    /// <summary>История глобальных решений Root Administrator по аккаунтам.</summary>
    public DbSet<AccountModerationHistory> AccountModerationHistories { get; set; }

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    /// <summary>
    /// Определяет индексы, ограничения и правила удаления связанных записей.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Настройки системы создаются вместе со схемой и доступны до первой регистрации.
        builder.Entity<SystemSettings>().HasData(new SystemSettings
        {
            Id = 1,
            AllowPublicRegistration = true,
            UpdatedAt = DateTime.SpecifyKind(new DateTime(2026, 11, 18), DateTimeKind.Utc)
        });

        // Название группы уникально, чтобы одинаковые группы не появлялись в общем списке.
        builder.Entity<WorkGroup>()
            .HasIndex(group => group.Name)
            .IsUnique();

        // Одна учётная запись может иметь только одну запись членства в конкретной группе.
        builder.Entity<GroupMembership>()
            .HasIndex(membership => new { membership.UserId, membership.GroupId })
            .IsUnique();

        builder.Entity<GroupMembership>()
            .HasOne(membership => membership.Group)
            .WithMany(group => group.Memberships)
            .HasForeignKey(membership => membership.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        // Уникальность ограничивается только активными приглашениями.
        builder.Entity<GroupInvitation>()
            .HasIndex(invitation => new { invitation.GroupId, invitation.InvitedUserId })
            .HasFilter("\"Status\" = 0")
            .IsUnique();

        // Номер задачи используется как уникальный идентификатор в интерфейсе.
        builder.Entity<Ticket>()
            .HasIndex(ticket => ticket.TicketNumber)
            .IsUnique();

        // Индексы ускоряют выборки досок по группе и личных задач по исполнителю.
        builder.Entity<Ticket>()
            .HasIndex(ticket => new { ticket.GroupId, ticket.Status });

        builder.Entity<Ticket>()
            .HasIndex(ticket => new { ticket.AssigneeId, ticket.Status });

        // Аудит хранит отдельные ссылки на целевой аккаунт и Root, выполнивший действие.
        // Ограничение Restrict не позволяет удалить пользователя, пока существуют записи аудита.
        builder.Entity<AccountModerationHistory>()
            .HasOne(history => history.TargetUser)
            .WithMany()
            .HasForeignKey(history => history.TargetUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<AccountModerationHistory>()
            .HasOne(history => history.ActorUser)
            .WithMany()
            .HasForeignKey(history => history.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // История обычно открывается по целевому аккаунту в обратном хронологическом порядке.
        builder.Entity<AccountModerationHistory>()
            .HasIndex(history => new { history.TargetUserId, history.CreatedAt });

        builder.Entity<AccountModerationHistory>()
            .HasIndex(history => new { history.ActorUserId, history.CreatedAt });

        // При удалении исполнителя задача остаётся в системе без назначенного пользователя.
        builder.Entity<Ticket>()
            .HasOne(ticket => ticket.Assignee)
            .WithMany()
            .HasForeignKey(ticket => ticket.AssigneeId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
