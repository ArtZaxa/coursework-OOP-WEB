using System.ComponentModel.DataAnnotations;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>
/// Причина, которая при необходимости сохраняется вместе с решением Root.
/// Атрибут валидации размещён непосредственно на свойстве класса.
/// </summary>
public class ModerationRequest
{
    [StringLength(1000)]
    public string? Reason { get; set; }
}

/// <summary>Краткие сведения об аккаунте в глобальном справочнике.</summary>
public record RootUserResponse(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string AccountStatus,
    string SystemRole,
    DateTime CreatedAt,
    DateTime? LastLoginAt);

/// <summary>Глобальные настройки регистрации.</summary>
public record RootSettingsResponse(bool AllowPublicRegistration, DateTime UpdatedAt);

/// <summary>Данные для изменения настройки публичной регистрации.</summary>
public class UpdateRegistrationSettingsRequest
{
    public bool AllowPublicRegistration { get; set; }
}

/// <summary>Одна запись истории глобальной модерации аккаунта.</summary>
public record ModerationHistoryResponse(
    Guid Id,
    Guid TargetUserId,
    string TargetEmail,
    Guid ActorUserId,
    string ActorEmail,
    string ActionType,
    string PreviousStatus,
    string NewStatus,
    string? Reason,
    DateTime CreatedAt);

/// <summary>
/// Выполняет глобальные операции над пользовательскими аккаунтами и настройками системы.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RootController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public RootController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    // -------------------------------------------------------------------------
    // ПРОВЕРКА COOKIE И ПОЛУЧЕНИЕ ТЕКУЩЕГО ROOT
    // Идентификатор пользователя берётся из проверенной ASP.NET Identity cookie.
    // После этого UserManager загружает актуальную запись пользователя из БД.
    // -------------------------------------------------------------------------

    private async Task<ApplicationUser?> GetRootUserAsync()
    {
        var currentUser = await _userManager.GetUserAsync(User);

        if (currentUser == null ||
            currentUser.AccountStatus != AccountStatus.Active ||
            currentUser.SystemRole != SystemRole.RootAdministrator)
        {
            return null;
        }

        return currentUser;
    }

    // -------------------------------------------------------------------------
    // ОБЩИЙ БЛОК ИЗМЕНЕНИЯ СТАТУСА И ЗАПИСИ АУДИТА
    // Смена статуса, обновление SecurityStamp и сохранение истории выполняются
    // в одной транзакции, чтобы состояние аккаунта и журнал не расходились.
    // -------------------------------------------------------------------------

    private async Task<string?> ApplyStatusChangeAsync(
        ApplicationUser actor,
        ApplicationUser target,
        AccountStatus newStatus,
        AccountModerationAction action,
        string? reason,
        bool invalidateSessions)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var previousStatus = target.AccountStatus;
            target.AccountStatus = newStatus;

            // Identity сохраняет новое состояние аккаунта и обновляет служебные поля пользователя.
            var updateResult = await _userManager.UpdateAsync(target);
            if (!updateResult.Succeeded)
            {
                await transaction.RollbackAsync();
                return string.Join("; ", updateResult.Errors.Select(error => error.Description));
            }

            // При блокировке и разблокировке меняется SecurityStamp.
            // Уже выданная cookie содержит старое значение и перестаёт проходить проверку.
            if (invalidateSessions)
            {
                var stampResult = await _userManager.UpdateSecurityStampAsync(target);
                if (!stampResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    return string.Join("; ", stampResult.Errors.Select(error => error.Description));
                }
            }

            // Аудит фиксирует автора решения, целевой аккаунт, переход статуса и причину.
            _context.AccountModerationHistories.Add(new AccountModerationHistory
            {
                TargetUserId = target.Id,
                ActorUserId = actor.Id,
                ActionType = action,
                PreviousStatus = previousStatus,
                NewStatus = newStatus,
                Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return null;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            return "Не удалось сохранить изменение аккаунта. Обновите страницу и повторите попытку.";
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>Возвращает очередь регистраций, ожидающих решения Root.</summary>
    [HttpGet("registrations")]
    public async Task<IActionResult> GetPendingRegistrations()
    {
        // Проверка полномочий выполняется на сервере независимо от Angular Guard.
        if (await GetRootUserAsync() == null) return Forbid();

        // Запрос к БД возвращает только заявки в состоянии PendingVerification.
        var pendingUsers = await _context.Users
            .AsNoTracking()
            .Where(user => user.AccountStatus == AccountStatus.PendingVerification)
            .OrderBy(user => user.CreatedAt)
            .Select(user => new
            {
                user.Id,
                user.Email,
                user.FirstName,
                user.LastName,
                user.CreatedAt
            })
            .ToListAsync();

        return Ok(pendingUsers);
    }

    /// <summary>Подтверждает регистрацию и переводит аккаунт в Active.</summary>
    [HttpPost("registrations/{userId:guid}/approve")]
    public async Task<IActionResult> Approve(
        Guid userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModerationRequest? request)
    {
        // Проверка токена и системной роли текущего пользователя.
        var rootUser = await GetRootUserAsync();
        if (rootUser == null) return Forbid();

        // Целевая запись загружается из БД, а не принимается от клиента.
        var targetUser = await _userManager.FindByIdAsync(userId.ToString());
        if (targetUser == null || targetUser.AccountStatus != AccountStatus.PendingVerification)
            return BadRequest("Пользователь не найден или не ожидает проверки.");

        var error = await ApplyStatusChangeAsync(
            rootUser,
            targetUser,
            AccountStatus.Active,
            AccountModerationAction.Approved,
            request?.Reason,
            invalidateSessions: false);

        if (error != null) return BadRequest(error);

        return Ok(new { Message = "Пользователь одобрен." });
    }

    /// <summary>Отклоняет регистрацию, ожидающую глобальной проверки.</summary>
    [HttpPost("registrations/{userId:guid}/reject")]
    public async Task<IActionResult> Reject(
        Guid userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModerationRequest? request)
    {
        // Проверка токена и системной роли текущего пользователя.
        var rootUser = await GetRootUserAsync();
        if (rootUser == null) return Forbid();

        // Получение целевого аккаунта и проверка допустимого исходного статуса.
        var targetUser = await _userManager.FindByIdAsync(userId.ToString());
        if (targetUser == null || targetUser.AccountStatus != AccountStatus.PendingVerification)
            return BadRequest("Пользователь не найден или не ожидает проверки.");

        var error = await ApplyStatusChangeAsync(
            rootUser,
            targetUser,
            AccountStatus.Rejected,
            AccountModerationAction.Rejected,
            request?.Reason,
            invalidateSessions: false);

        if (error != null) return BadRequest(error);

        return Ok(new { Message = "В регистрации отказано." });
    }

    /// <summary>Возвращает отклонённую заявку в очередь повторного рассмотрения.</summary>
    [HttpPost("registrations/{userId:guid}/reopen")]
    public async Task<IActionResult> Reopen(
        Guid userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModerationRequest? request)
    {
        // Только Root может повторно открыть ранее отклонённую заявку.
        var rootUser = await GetRootUserAsync();
        if (rootUser == null) return Forbid();

        var targetUser = await _userManager.FindByIdAsync(userId.ToString());
        if (targetUser == null || targetUser.AccountStatus != AccountStatus.Rejected)
            return BadRequest("Можно повторно открыть только отклонённую заявку.");

        var error = await ApplyStatusChangeAsync(
            rootUser,
            targetUser,
            AccountStatus.PendingVerification,
            AccountModerationAction.Reopened,
            request?.Reason,
            invalidateSessions: false);

        if (error != null) return BadRequest(error);

        return Ok(new { Message = "Заявка возвращена на повторное рассмотрение." });
    }

    /// <summary>Глобально блокирует активный аккаунт и отзывает его ранее выданные cookie.</summary>
    [HttpPatch("users/{userId:guid}/block")]
    public async Task<IActionResult> Block(
        Guid userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModerationRequest? request)
    {
        // Получение текущего Root из аутентифицированной cookie.
        var rootUser = await GetRootUserAsync();
        if (rootUser == null) return Forbid();

        // Нельзя блокировать собственную системную учётную запись.
        if (rootUser.Id == userId)
            return BadRequest("Нельзя заблокировать собственную учётную запись Root.");

        // Root-аккаунты защищены от глобальной блокировки обычным административным действием.
        var targetUser = await _userManager.FindByIdAsync(userId.ToString());
        if (targetUser == null) return NotFound("Пользователь не найден.");
        if (targetUser.SystemRole == SystemRole.RootAdministrator)
            return BadRequest("Нельзя заблокировать другую учётную запись Root.");
        if (targetUser.AccountStatus != AccountStatus.Active)
            return BadRequest("Заблокировать можно только активный аккаунт.");

        var error = await ApplyStatusChangeAsync(
            rootUser,
            targetUser,
            AccountStatus.Blocked,
            AccountModerationAction.Blocked,
            request?.Reason,
            invalidateSessions: true);

        if (error != null) return BadRequest(error);

        return Ok(new { Message = "Аккаунт заблокирован. Активные сессии отозваны." });
    }

    /// <summary>Снимает глобальную блокировку и возвращает аккаунт в состояние Active.</summary>
    [HttpPatch("users/{userId:guid}/unblock")]
    public async Task<IActionResult> Unblock(
        Guid userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModerationRequest? request)
    {
        // Проверка системной роли выполняется до обращения к целевому аккаунту.
        var rootUser = await GetRootUserAsync();
        if (rootUser == null) return Forbid();

        var targetUser = await _userManager.FindByIdAsync(userId.ToString());
        if (targetUser == null) return NotFound("Пользователь не найден.");
        if (targetUser.SystemRole == SystemRole.RootAdministrator)
            return BadRequest("Операция не применяется к учётным записям Root.");
        if (targetUser.AccountStatus != AccountStatus.Blocked)
            return BadRequest("Разблокировать можно только заблокированный аккаунт.");

        var error = await ApplyStatusChangeAsync(
            rootUser,
            targetUser,
            AccountStatus.Active,
            AccountModerationAction.Unblocked,
            request?.Reason,
            invalidateSessions: true);

        if (error != null) return BadRequest(error);

        return Ok(new { Message = "Аккаунт разблокирован. Для входа требуется новая авторизация." });
    }

    /// <summary>Возвращает справочник всех локальных аккаунтов с поиском и постраничной выдачей.</summary>
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(
        [FromQuery] string? search,
        [FromQuery] AccountStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        // Глобальный справочник доступен только Root.
        if (await GetRootUserAsync() == null) return Forbid();

        page = Math.Clamp(page, 1, 1_000_000);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Формирование запроса выполняется на стороне PostgreSQL.
        var query = _context.Users.AsNoTracking();

        if (status.HasValue)
        {
            query = query.Where(user => user.AccountStatus == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var value = search.Trim().ToLowerInvariant();
            query = query.Where(user =>
                user.Email!.ToLower().Contains(value) ||
                user.FirstName.ToLower().Contains(value) ||
                user.LastName.ToLower().Contains(value));
        }

        var totalCount = await query.CountAsync();

        var users = await query
            .OrderByDescending(user => user.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(user => new RootUserResponse(
                user.Id,
                user.Email!,
                user.FirstName,
                user.LastName,
                user.AccountStatus.ToString(),
                user.SystemRole.ToString(),
                user.CreatedAt,
                user.LastLoginAt))
            .ToListAsync();

        return Ok(new
        {
            Items = users,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        });
    }

    /// <summary>Возвращает текущую настройку публичной регистрации.</summary>
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        if (await GetRootUserAsync() == null) return Forbid();

        var settings = await _context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);

        if (settings == null)
            return StatusCode(StatusCodes.Status500InternalServerError, "Настройки системы не найдены.");

        return Ok(new RootSettingsResponse(settings.AllowPublicRegistration, settings.UpdatedAt));
    }

    /// <summary>Включает или отключает публичную регистрацию новых пользователей.</summary>
    [HttpPut("settings/registration")]
    public async Task<IActionResult> UpdateRegistrationSettings(UpdateRegistrationSettingsRequest request)
    {
        // Только Root может менять глобальные настройки экземпляра.
        var rootUser = await GetRootUserAsync();
        if (rootUser == null) return Forbid();

        // Получение и изменение настроек выполняется в БД.
        var settings = await _context.SystemSettings.FirstOrDefaultAsync(item => item.Id == 1);
        if (settings == null)
            return StatusCode(StatusCodes.Status500InternalServerError, "Настройки системы не найдены.");

        settings.AllowPublicRegistration = request.AllowPublicRegistration;
        settings.UpdatedAt = DateTime.UtcNow;
        settings.UpdatedById = rootUser.Id;

        await _context.SaveChangesAsync();

        return Ok(new RootSettingsResponse(settings.AllowPublicRegistration, settings.UpdatedAt));
    }

    /// <summary>Возвращает историю глобальных решений по указанному аккаунту.</summary>
    [HttpGet("users/{userId:guid}/moderation-history")]
    public async Task<IActionResult> GetModerationHistory(Guid userId)
    {
        if (await GetRootUserAsync() == null) return Forbid();

        var targetExists = await _context.Users.AnyAsync(user => user.Id == userId);
        if (!targetExists) return NotFound("Пользователь не найден.");

        // История загружается только для выбранного аккаунта и сортируется от новых записей к старым.
        var history = await _context.AccountModerationHistories
            .AsNoTracking()
            .Where(item => item.TargetUserId == userId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new ModerationHistoryResponse(
                item.Id,
                item.TargetUserId,
                item.TargetUser.Email!,
                item.ActorUserId,
                item.ActorUser.Email!,
                item.ActionType.ToString(),
                item.PreviousStatus.ToString(),
                item.NewStatus.ToString(),
                item.Reason,
                item.CreatedAt))
            .ToListAsync();

        return Ok(history);
    }
}
