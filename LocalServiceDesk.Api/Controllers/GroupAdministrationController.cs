using System.Data;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>Краткая запись участника группы для административного интерфейса.</summary>
public record GroupMemberResponse(
    Guid UserId,
    string Email,
    string FirstName,
    string LastName,
    string Role);

/// <summary>Запись локального справочника доступных для приглашения пользователей.</summary>
public record GroupDirectoryUserResponse(
    Guid UserId,
    string Email,
    string FirstName,
    string LastName);

/// <summary>
/// Выполняет операции управления составом и ролями участников одной рабочей группы.
/// </summary>
[ApiController]
[Route("api/groups/{groupId:guid}/members")]
[Authorize]
public class GroupAdministrationController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public GroupAdministrationController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    // -------------------------------------------------------------------------
    // ПРОВЕРКА COOKIE И ГРУППОВЫХ ПОЛНОМОЧИЙ
    // Текущий пользователь определяется по Identity cookie.
    // Групповой администратор проверяется по активному GroupMembership,
    // поэтому роль в одной группе не предоставляет права в другой.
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

    private Task<bool> IsCurrentUserGroupAdminAsync(Guid groupId, Guid currentUserId)
    {
        return _context.GroupMemberships.AnyAsync(membership =>
            membership.GroupId == groupId &&
            membership.UserId == currentUserId &&
            membership.GroupRole == GroupRole.Administrator &&
            membership.MembershipStatus == MembershipStatus.Active &&
            membership.Group.IsActive);
    }

    /// <summary>Возвращает активный состав группы для её администратора.</summary>
    [HttpGet]
    public async Task<IActionResult> GetMembers(Guid groupId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Список состава доступен только администратору конкретной группы.
        if (!await IsCurrentUserGroupAdminAsync(groupId, currentUser.Id))
            return Forbid();

        // В ответ включаются только активные членства, без внутренних полей Identity.
        var members = await _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.GroupId == groupId &&
                membership.MembershipStatus == MembershipStatus.Active)
            .OrderBy(membership => membership.User.LastName)
            .ThenBy(membership => membership.User.FirstName)
            .Select(membership => new GroupMemberResponse(
                membership.UserId,
                membership.User.Email!,
                membership.User.FirstName,
                membership.User.LastName,
                membership.GroupRole.ToString()))
            .ToListAsync();

        return Ok(members);
    }

    /// <summary>Возвращает локальный справочник активных аккаунтов, ещё не состоящих в группе.</summary>
    [HttpGet("/api/groups/{groupId:guid}/directory")]
    public async Task<IActionResult> GetDirectory(Guid groupId, [FromQuery] string? search)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Доступ к справочнику предоставляется только администратору целевой группы.
        if (!await IsCurrentUserGroupAdminAsync(groupId, currentUser.Id))
            return Forbid();

        var normalizedSearch = search?.Trim().ToLowerInvariant();

        // Подзапрос исключает активных участников и пользователей с действующим приглашением.
        var query = _context.Users
            .AsNoTracking()
            .Where(user =>
                user.AccountStatus == AccountStatus.Active &&
                user.SystemRole == SystemRole.None &&
                !_context.GroupMemberships.Any(membership =>
                    membership.GroupId == groupId &&
                    membership.UserId == user.Id &&
                    membership.MembershipStatus == MembershipStatus.Active) &&
                !_context.GroupInvitations.Any(invitation =>
                    invitation.GroupId == groupId &&
                    invitation.InvitedUserId == user.Id &&
                    invitation.Status == InvitationStatus.Pending &&
                    invitation.ExpiresAt > DateTime.UtcNow));

        if (!string.IsNullOrWhiteSpace(normalizedSearch))
        {
            query = query.Where(user =>
                user.Email!.ToLower().Contains(normalizedSearch) ||
                user.FirstName.ToLower().Contains(normalizedSearch) ||
                user.LastName.ToLower().Contains(normalizedSearch));
        }

        var users = await query
            .OrderBy(user => user.LastName)
            .ThenBy(user => user.FirstName)
            .Take(50)
            .Select(user => new GroupDirectoryUserResponse(
                user.Id,
                user.Email!,
                user.FirstName,
                user.LastName))
            .ToListAsync();

        return Ok(users);
    }

    /// <summary>Назначает активному участнику роль администратора группы.</summary>
    [HttpPost("{userId:guid}/promote")]
    public async Task<IActionResult> PromoteToAdmin(Guid groupId, Guid userId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        if (!await IsCurrentUserGroupAdminAsync(groupId, currentUser.Id))
            return Forbid();

        var targetMembership = await _context.GroupMemberships
            .Include(membership => membership.User)
            .FirstOrDefaultAsync(membership =>
                membership.GroupId == groupId &&
                membership.UserId == userId &&
                membership.MembershipStatus == MembershipStatus.Active);

        if (targetMembership == null) return NotFound("Участник не найден в группе.");
        if (targetMembership.User.SystemRole == SystemRole.RootAdministrator)
            return BadRequest("Root Administrator не может иметь групповую роль.");
        if (targetMembership.GroupRole == GroupRole.Administrator)
            return BadRequest("Пользователь уже является администратором.");

        // Повышение роли сохраняется в записи членства, а не в глобальных ролях Identity.
        targetMembership.GroupRole = GroupRole.Administrator;
        await _context.SaveChangesAsync();

        return Ok(new { Message = $"Пользователь {targetMembership.User.Email} назначен администратором группы." });
    }

    /// <summary>Понижает администратора до участника, сохраняя минимум одного администратора.</summary>
    [HttpPost("{userId:guid}/demote")]
    public async Task<IActionResult> DemoteToMember(Guid groupId, Guid userId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Проверка и изменение выполняются в Serializable-транзакции.
        // Это защищает правило последнего администратора от параллельных запросов.
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            var isAdmin = await IsCurrentUserGroupAdminAsync(groupId, currentUser.Id);
            if (!isAdmin)
            {
                await transaction.RollbackAsync();
                return Forbid();
            }

            var targetMembership = await _context.GroupMemberships.FirstOrDefaultAsync(membership =>
                membership.GroupId == groupId &&
                membership.UserId == userId &&
                membership.MembershipStatus == MembershipStatus.Active);

            if (targetMembership == null)
            {
                await transaction.RollbackAsync();
                return NotFound("Участник не найден в группе.");
            }

            if (targetMembership.GroupRole != GroupRole.Administrator)
            {
                await transaction.RollbackAsync();
                return BadRequest("Пользователь не является администратором.");
            }

            var adminCount = await _context.GroupMemberships.CountAsync(membership =>
                membership.GroupId == groupId &&
                membership.GroupRole == GroupRole.Administrator &&
                membership.MembershipStatus == MembershipStatus.Active);

            if (adminCount <= 1)
            {
                await transaction.RollbackAsync();
                return Conflict("Нельзя понизить последнего администратора группы.");
            }

            targetMembership.GroupRole = GroupRole.Member;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new { Message = "Пользователь понижен до участника." });
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return Conflict("Состав группы изменился одновременно с запросом. Обновите страницу и повторите попытку.");
        }
    }

    /// <summary>Удаляет обычного участника или позволяет администратору покинуть группу при наличии замены.</summary>
    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid groupId, Guid userId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Проверка прав, количества администраторов и мягкое удаление членства
        // выполняются в одной Serializable-транзакции.
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            if (!await IsCurrentUserGroupAdminAsync(groupId, currentUser.Id))
            {
                await transaction.RollbackAsync();
                return Forbid();
            }

            var targetMembership = await _context.GroupMemberships
                .Include(membership => membership.User)
                .FirstOrDefaultAsync(membership =>
                    membership.GroupId == groupId &&
                    membership.UserId == userId &&
                    membership.MembershipStatus == MembershipStatus.Active);

            if (targetMembership == null)
            {
                await transaction.RollbackAsync();
                return NotFound("Участник не найден в группе.");
            }

            if (targetMembership.User.SystemRole == SystemRole.RootAdministrator)
            {
                await transaction.RollbackAsync();
                return BadRequest("Root Administrator не может состоять в рабочей группе.");
            }

            // Другой администратор не может удалить коллегу с такой же ролью.
            // Администратор может выйти сам, если в группе останется хотя бы один администратор.
            if (targetMembership.GroupRole == GroupRole.Administrator &&
                targetMembership.UserId != currentUser.Id)
            {
                await transaction.RollbackAsync();
                return BadRequest("Нельзя удалить другого администратора группы.");
            }

            if (targetMembership.GroupRole == GroupRole.Administrator)
            {
                var adminCount = await _context.GroupMemberships.CountAsync(membership =>
                    membership.GroupId == groupId &&
                    membership.GroupRole == GroupRole.Administrator &&
                    membership.MembershipStatus == MembershipStatus.Active);

                if (adminCount <= 1)
                {
                    await transaction.RollbackAsync();
                    return Conflict("Нельзя покинуть группу, если вы последний администратор.");
                }
            }

            // Мягкое удаление сохраняет историю членства и не затрагивает задачи пользователя.
            targetMembership.MembershipStatus = MembershipStatus.Removed;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new { Message = "Участник удалён из группы." });
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return Conflict("Состав группы изменился одновременно с запросом. Обновите страницу и повторите попытку.");
        }
    }
}
