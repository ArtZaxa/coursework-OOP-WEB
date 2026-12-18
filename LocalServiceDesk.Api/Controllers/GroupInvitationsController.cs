using System.ComponentModel.DataAnnotations;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>
/// Данные для поиска пользователя по email и отправки приглашения.
/// Обычный класс позволяет MVC применять атрибуты валидации к свойствам DTO.
/// </summary>
public class InviteUserRequest
{
    [Required]
    [EmailAddress]
    [StringLength(254)]
    public string Email { get; set; } = string.Empty;
}

/// <summary>Информация об исходящем приглашении для администратора группы.</summary>
public record GroupInvitationResponse(
    Guid InvitationId,
    Guid GroupId,
    Guid InvitedUserId,
    string InvitedEmail,
    string InvitedFirstName,
    string InvitedLastName,
    string Status,
    DateTime CreatedAt,
    DateTime ExpiresAt);

/// <summary>
/// Управляет отправкой и обработкой приглашений в рабочие группы.
/// </summary>
[ApiController]
[Route("api")]
[Authorize]
public class GroupInvitationsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public GroupInvitationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    // -------------------------------------------------------------------------
    // ПОЛУЧЕНИЕ ТЕКУЩЕГО ПОЛЬЗОВАТЕЛЯ И ПРОВЕРКА РОЛИ
    // Identity получает пользователя из защищённой cookie.
    // Для исходящих приглашений дополнительно проверяется роль Administrator
    // в конкретной группе, указанной в URL.
    // -------------------------------------------------------------------------

    private async Task<ApplicationUser?> GetActiveUserAsync()
    {
        var user = await _userManager.GetUserAsync(User);

        if (user == null || user.AccountStatus != AccountStatus.Active)
        {
            return null;
        }

        return user;
    }

    private Task<bool> IsGroupAdminAsync(Guid groupId, Guid userId)
    {
        return _context.GroupMemberships.AnyAsync(membership =>
            membership.GroupId == groupId &&
            membership.UserId == userId &&
            membership.GroupRole == GroupRole.Administrator &&
            membership.MembershipStatus == MembershipStatus.Active &&
            membership.Group.IsActive);
    }

    /// <summary>Создаёт приглашение для зарегистрированного и одобренного пользователя.</summary>
    [HttpPost("groups/{groupId:guid}/invitations")]
    public async Task<IActionResult> InviteUser(Guid groupId, InviteUserRequest request)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Отправлять приглашения может только администратор выбранной группы.
        if (!await IsGroupAdminAsync(groupId, currentUser.Id))
            return Forbid();

        // Поиск целевого пользователя выполняется по email в локальной базе Identity.
        var normalizedEmail = request.Email.Trim();
        var targetUser = await _userManager.FindByEmailAsync(normalizedEmail);

        if (targetUser == null)
            return NotFound("Пользователь с таким Email не зарегистрирован.");

        if (targetUser.SystemRole == SystemRole.RootAdministrator)
            return BadRequest("Root Administrator нельзя приглашать в группы.");

        if (targetUser.AccountStatus != AccountStatus.Active)
            return BadRequest("Пригласить можно только пользователя с одобренной учётной записью.");

        var alreadyMember = await _context.GroupMemberships.AnyAsync(membership =>
            membership.GroupId == groupId &&
            membership.UserId == targetUser.Id &&
            membership.MembershipStatus == MembershipStatus.Active);

        if (alreadyMember)
            return Conflict("Пользователь уже состоит в этой группе.");

        // Истёкшие приглашения переводятся в Expired, чтобы они не блокировали повторное приглашение
        // и не конфликтовали с частичным уникальным индексом активных приглашений PostgreSQL.
        var expiredInvitations = await _context.GroupInvitations
            .Where(invitation =>
                invitation.GroupId == groupId &&
                invitation.InvitedUserId == targetUser.Id &&
                invitation.Status == InvitationStatus.Pending &&
                invitation.ExpiresAt <= DateTime.UtcNow)
            .ToListAsync();

        foreach (var expiredInvitation in expiredInvitations)
        {
            expiredInvitation.Status = InvitationStatus.Expired;
        }

        if (expiredInvitations.Count > 0)
        {
            await _context.SaveChangesAsync();
        }

        var hasPendingInvite = await _context.GroupInvitations.AnyAsync(invitation =>
            invitation.GroupId == groupId &&
            invitation.InvitedUserId == targetUser.Id &&
            invitation.Status == InvitationStatus.Pending &&
            invitation.ExpiresAt > DateTime.UtcNow);

        if (hasPendingInvite)
            return Conflict("Пользователю уже отправлено действующее приглашение.");

        var invite = new GroupInvitation
        {
            GroupId = groupId,
            InvitedUserId = targetUser.Id,
            InvitedByUserId = currentUser.Id,
            Status = InvitationStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        // Сохранение выполняется после повторной проверки уникальности приглашения.
        _context.GroupInvitations.Add(invite);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict("Приглашение уже было создано другим запросом.");
        }

        return Ok(new { Message = $"Приглашение отправлено пользователю {targetUser.Email}" });
    }

    /// <summary>Возвращает входящие приглашения текущего пользователя.</summary>
    [HttpGet("invitations")]
    public async Task<IActionResult> GetMyInvitations()
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();

        if (currentUser.SystemRole == SystemRole.RootAdministrator)
            return Ok(Array.Empty<object>());

        // Входящая выборка ограничена текущим UserId из cookie-сессии.
        var invites = await _context.GroupInvitations
            .AsNoTracking()
            .Where(invitation =>
                invitation.InvitedUserId == currentUser.Id &&
                invitation.Status == InvitationStatus.Pending &&
                invitation.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(invitation => invitation.CreatedAt)
            .Select(invitation => new
            {
                InvitationId = invitation.Id,
                GroupId = invitation.GroupId,
                GroupName = invitation.Group.Name,
                InvitedByName = _context.Users
                    .Where(user => user.Id == invitation.InvitedByUserId)
                    .Select(user => user.FirstName + " " + user.LastName)
                    .FirstOrDefault(),
                invitation.CreatedAt,
                invitation.ExpiresAt
            })
            .ToListAsync();

        return Ok(invites);
    }

    /// <summary>Возвращает действующие исходящие приглашения выбранной группы.</summary>
    [HttpGet("groups/{groupId:guid}/invitations")]
    public async Task<IActionResult> GetGroupInvitations(Guid groupId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        if (!await IsGroupAdminAsync(groupId, currentUser.Id))
            return Forbid();

        // Администратор видит только приглашения своей группы.
        var invitations = await _context.GroupInvitations
            .AsNoTracking()
            .Where(invitation =>
                invitation.GroupId == groupId &&
                invitation.Status == InvitationStatus.Pending &&
                invitation.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(invitation => invitation.CreatedAt)
            .Select(invitation => new GroupInvitationResponse(
                invitation.Id,
                invitation.GroupId,
                invitation.InvitedUserId,
                invitation.InvitedUser.Email!,
                invitation.InvitedUser.FirstName,
                invitation.InvitedUser.LastName,
                invitation.Status.ToString(),
                invitation.CreatedAt,
                invitation.ExpiresAt))
            .ToListAsync();

        return Ok(invitations);
    }

    /// <summary>Отзывает ожидающее приглашение; операция доступна администратору его группы.</summary>
    [HttpDelete("groups/{groupId:guid}/invitations/{invitationId:guid}")]
    public async Task<IActionResult> RevokeInvitation(Guid groupId, Guid invitationId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        if (!await IsGroupAdminAsync(groupId, currentUser.Id))
            return Forbid();

        var invitation = await _context.GroupInvitations.FirstOrDefaultAsync(item =>
            item.Id == invitationId &&
            item.GroupId == groupId &&
            item.Status == InvitationStatus.Pending);

        if (invitation == null)
            return NotFound("Ожидающее приглашение не найдено.");

        invitation.Status = InvitationStatus.Revoked;
        await _context.SaveChangesAsync();

        return Ok(new { Message = "Приглашение отозвано." });
    }

    /// <summary>Принимает приглашение и создаёт либо восстанавливает членство пользователя.</summary>
    [HttpPost("invitations/{invitationId:guid}/accept")]
    public async Task<IActionResult> AcceptInvitation(Guid invitationId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();

        if (currentUser.SystemRole == SystemRole.RootAdministrator)
            return Forbid();

        // Приглашение ищется по ID и одновременно по ID текущего пользователя.
        var invitation = await _context.GroupInvitations.FirstOrDefaultAsync(item =>
            item.Id == invitationId &&
            item.InvitedUserId == currentUser.Id);

        if (invitation == null) return NotFound("Приглашение не найдено.");
        if (invitation.Status != InvitationStatus.Pending)
            return BadRequest("Приглашение неактивно.");

        if (invitation.ExpiresAt <= DateTime.UtcNow)
        {
            invitation.Status = InvitationStatus.Expired;
            await _context.SaveChangesAsync();
            return BadRequest("Срок действия приглашения истёк.");
        }

        var groupIsActive = await _context.WorkGroups.AnyAsync(group =>
            group.Id == invitation.GroupId && group.IsActive);

        if (!groupIsActive)
            return BadRequest("Рабочая группа больше не принимает приглашения.");

        // Членство и состояние приглашения изменяются атомарно.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var existingMembership = await _context.GroupMemberships
                .FirstOrDefaultAsync(membership =>
                    membership.GroupId == invitation.GroupId &&
                    membership.UserId == currentUser.Id);

            if (existingMembership != null)
            {
                if (existingMembership.MembershipStatus == MembershipStatus.Active)
                {
                    await transaction.RollbackAsync();
                    return Conflict("Пользователь уже состоит в этой группе.");
                }

                // Ранее удалённое членство восстанавливается как обычный участник.
                existingMembership.MembershipStatus = MembershipStatus.Active;
                existingMembership.GroupRole = GroupRole.Member;
                existingMembership.AddedAt = DateTime.UtcNow;
                existingMembership.AddedById = invitation.InvitedByUserId;
            }
            else
            {
                _context.GroupMemberships.Add(new GroupMembership
                {
                    UserId = currentUser.Id,
                    GroupId = invitation.GroupId,
                    GroupRole = GroupRole.Member,
                    MembershipStatus = MembershipStatus.Active,
                    AddedById = invitation.InvitedByUserId
                });
            }

            invitation.Status = InvitationStatus.Accepted;

            // EF Core сохраняет членство и принятие приглашения в одной транзакции.
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            return Conflict("Не удалось принять приглашение. Возможно, членство уже было создано.");
        }

        return Ok(new { Message = "Вы успешно вступили в группу." });
    }

    /// <summary>Отклоняет входящее приглашение текущего пользователя.</summary>
    [HttpPost("invitations/{invitationId:guid}/decline")]
    public async Task<IActionResult> DeclineInvitation(Guid invitationId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        var invitation = await _context.GroupInvitations.FirstOrDefaultAsync(item =>
            item.Id == invitationId &&
            item.InvitedUserId == currentUser.Id &&
            item.Status == InvitationStatus.Pending);

        if (invitation == null)
            return NotFound("Активное приглашение не найдено.");

        invitation.Status = invitation.ExpiresAt <= DateTime.UtcNow
            ? InvitationStatus.Expired
            : InvitationStatus.Declined;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            Message = invitation.Status == InvitationStatus.Expired
                ? "Срок действия приглашения истёк."
                : "Приглашение отклонено."
        });
    }
}
