using System.ComponentModel.DataAnnotations;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>Данные профиля, возвращаемые после успешной авторизации.</summary>
public record UserProfileResponse(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string AccountStatus,
    string SystemRole,
    List<UserGroupDto> Groups);

/// <summary>Сведения о рабочей группе и роли пользователя в ней.</summary>
public record UserGroupDto(Guid GroupId, string GroupName, string Role);

/// <summary>
/// Поля для создания обычной учётной записи.
/// DTO использует обычные свойства, чтобы ASP.NET Core 10 корректно применял DataAnnotations.
/// </summary>
public class RegisterRequest
{
    [Required]
    [EmailAddress]
    [StringLength(254)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MinLength(8)]
    [MaxLength(128)]
    public string Password { get; set; } = string.Empty;

    [Required]
    [StringLength(80, MinimumLength = 2)]
    [RegularExpression(@"^[\p{L}\p{M}][\p{L}\p{M}\s'-]*$")]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(80, MinimumLength = 2)]
    [RegularExpression(@"^[\p{L}\p{M}][\p{L}\p{M}\s'-]*$")]
    public string LastName { get; set; } = string.Empty;
}

/// <summary>
/// Данные для входа в существующую учётную запись.
/// Свойства используются вместо позиционного record для совместимости с MVC validation в ASP.NET Core 10.
/// </summary>
public class LoginRequest
{
    [Required]
    [EmailAddress]
    [StringLength(254)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MinLength(8)]
    [MaxLength(128)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Обрабатывает регистрацию, вход, выход и получение профиля текущего пользователя.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext _context;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext context)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _context = context;
    }

    /// <summary>Возвращает состояние публичной регистрации для формы создания аккаунта.</summary>
    [HttpGet("registration-status")]
    public async Task<IActionResult> GetRegistrationStatus()
    {
        // Настройка читается из единственной системной записи PostgreSQL.
        var settings = await _context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);

        return Ok(new
        {
            AllowPublicRegistration = settings?.AllowPublicRegistration ?? false
        });
    }

    /// <summary>Создаёт обычную учётную запись со статусом ожидания глобальной проверки.</summary>
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        // Повторная проверка настройки на backend обязательна:
        // отключение формы Angular не защищает прямой HTTP-запрос.
        var settings = await _context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);

        if (settings == null || !settings.AllowPublicRegistration)
        {
            return BadRequest(new
            {
                Message = "Публичная регистрация в данный момент отключена администратором."
            });
        }

        var email = request.Email.Trim().ToLowerInvariant();

        // Все значения системного статуса и роли назначаются сервером.
        // Клиент не может создать Active, Blocked или RootAdministrator аккаунт.
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            AccountStatus = AccountStatus.PendingVerification,
            SystemRole = SystemRole.None
        };

        // Identity проверяет уникальность Email и сохраняет только хэш пароля.
        var result = await _userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                Message = "Не удалось создать учётную запись.",
                Errors = result.Errors.Select(error => error.Description)
            });
        }

        return Ok(new
        {
            Message = "Регистрация успешна. Ожидайте одобрения администратора."
        });
    }

    /// <summary>Проверяет пароль и создаёт защищённую cookie-сессию для активного пользователя.</summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        // Поиск аккаунта выполняется по Email в локальном хранилище Identity.
        var user = await _userManager.FindByEmailAsync(request.Email.Trim());

        if (user == null)
        {
            return Unauthorized("Неверный логин или пароль.");
        }

        // Проверка глобального статуса выполняется до выдачи cookie.
        // Временная Identity-блокировка после неверных паролей проверяется отдельно.
        if (user.AccountStatus == AccountStatus.PendingVerification)
            return Unauthorized("Учётная запись ожидает проверки Root Administrator.");

        if (user.AccountStatus == AccountStatus.Rejected)
            return Unauthorized("В регистрации отказано.");

        if (user.AccountStatus == AccountStatus.Blocked)
            return Unauthorized("Учётная запись заблокирована.");

        var result = await _signInManager.PasswordSignInAsync(
            user,
            request.Password,
            isPersistent: true,
            lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            return Unauthorized("Слишком много неудачных попыток. Повторите вход позднее.");
        }

        if (!result.Succeeded)
        {
            return Unauthorized("Неверный логин или пароль.");
        }

        // Дата последнего успешного входа сохраняется после проверки пароля.
        user.LastLoginAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        return Ok(new { Message = "Вход выполнен." });
    }

    /// <summary>Возвращает профиль пользователя, определённого по текущей cookie-сессии.</summary>
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        // Проверка cookie выполняется middleware до входа в метод.
        // UserManager извлекает ID пользователя из claims и загружает запись из БД.
        var user = await _userManager.GetUserAsync(User);

        if (user == null || user.AccountStatus != AccountStatus.Active)
            return Unauthorized();

        // Root не имеет членства в рабочих группах и получает пустой список Groups.
        var userGroups = new List<UserGroupDto>();

        if (user.SystemRole != SystemRole.RootAdministrator)
        {
            userGroups = await _context.GroupMemberships
                .AsNoTracking()
                .Where(membership =>
                    membership.UserId == user.Id &&
                    membership.MembershipStatus == MembershipStatus.Active &&
                    membership.Group.IsActive)
                .Select(membership => new UserGroupDto(
                    membership.Group.Id,
                    membership.Group.Name,
                    membership.GroupRole.ToString()))
                .ToListAsync();
        }

        var response = new UserProfileResponse(
            user.Id,
            user.Email!,
            user.FirstName,
            user.LastName,
            user.AccountStatus.ToString(),
            user.SystemRole.ToString(),
            userGroups);

        return Ok(response);
    }

    /// <summary>Завершает текущую cookie-сессию.</summary>
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        // Identity удаляет авторизационную cookie из ответа браузеру.
        await _signInManager.SignOutAsync();

        return Ok(new { Message = "Вы вышли из системы." });
    }
}
