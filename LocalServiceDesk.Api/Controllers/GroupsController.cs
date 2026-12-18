using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>Данные, необходимые для создания рабочей группы.</summary>
public class CreateGroupRequest
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string Description { get; set; } = string.Empty;
}

/// <summary>Данные для изменения названия и описания рабочей группы.</summary>
public class UpdateGroupRequest
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string Description { get; set; } = string.Empty;
}

/// <summary>Подробные сведения о группе и роли текущего пользователя.</summary>
public record GroupDetailsResponse(
    Guid Id,
    string Name,
    string Description,
    string Role,
    DateTime CreatedAt);

/// <summary>
/// Создаёт рабочие группы и возвращает только те группы, к которым у пользователя есть доступ.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class GroupsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public GroupsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    // -------------------------------------------------------------------------
    // ПОЛУЧЕНИЕ ПОЛЬЗОВАТЕЛЯ ИЗ COOKIE
    // Сначала Identity извлекает ID из проверенной cookie-сессии.
    // После этого запись аккаунта загружается из БД через UserManager.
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

    /// <summary>Создаёт группу и назначает создателя первым администратором.</summary>
    [HttpPost]
    public async Task<IActionResult> CreateGroup(CreateGroupRequest request)
    {
        // Получение текущего пользователя из аутентифицированной cookie-сессии.
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized("Пользователь не активен.");

        // Root отвечает за глобальное управление аккаунтами и не участвует в группах.
        if (currentUser.SystemRole == SystemRole.RootAdministrator)
            return Forbid();

        var groupName = request.Name.Trim();
        var groupDescription = request.Description?.Trim() ?? string.Empty;

        // Проверка уникальности названия выполняется до создания сущностей.
        var groupExists = await _context.WorkGroups.AnyAsync(group =>
            group.Name.ToLower() == groupName.ToLower());

        if (groupExists)
            return Conflict("Группа с таким названием уже существует. Выберите другое имя.");

        var group = new WorkGroup
        {
            Name = groupName,
            Description = groupDescription,
            CreatedById = currentUser.Id
        };

        var membership = new GroupMembership
        {
            UserId = currentUser.Id,
            GroupId = group.Id,
            GroupRole = GroupRole.Administrator,
            MembershipStatus = MembershipStatus.Active,
            AddedById = currentUser.Id
        };

        // Запись группы и первого администратора должна появиться одновременно.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            _context.WorkGroups.Add(group);
            _context.GroupMemberships.Add(membership);

            // Сохранение обеих связанных сущностей выполняется одним вызовом EF Core.
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            return Conflict("Не удалось создать группу. Возможно, название уже занято.");
        }

        return Ok(new
        {
            GroupId = group.Id,
            Message = "Группа создана. Вы назначены администратором."
        });
    }

    /// <summary>Возвращает список групп, в которых текущий пользователь состоит активно.</summary>
    [HttpGet]
    public async Task<IActionResult> GetMyGroups()
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();

        if (currentUser.SystemRole == SystemRole.RootAdministrator)
            return Ok(Array.Empty<object>());

        // Фильтр по UserId и MembershipStatus не позволяет получить чужие группы.
        var groups = await _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.UserId == currentUser.Id &&
                membership.MembershipStatus == MembershipStatus.Active &&
                membership.Group.IsActive)
            .OrderBy(membership => membership.Group.Name)
            .Select(membership => new
            {
                membership.Group.Id,
                membership.Group.Name,
                membership.Group.Description,
                Role = membership.GroupRole.ToString()
            })
            .ToListAsync();

        return Ok(groups);
    }

    /// <summary>Возвращает сведения о группе, если текущий пользователь состоит в ней.</summary>
    [HttpGet("{groupId:guid}")]
    public async Task<IActionResult> GetGroup(Guid groupId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Данные группы извлекаются только через активное членство текущего пользователя.
        var group = await _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.GroupId == groupId &&
                membership.UserId == currentUser.Id &&
                membership.MembershipStatus == MembershipStatus.Active &&
                membership.Group.IsActive)
            .Select(membership => new GroupDetailsResponse(
                membership.Group.Id,
                membership.Group.Name,
                membership.Group.Description,
                membership.GroupRole.ToString(),
                membership.Group.CreatedAt))
            .FirstOrDefaultAsync();

        if (group == null) return NotFound("Группа не найдена или доступ к ней отсутствует.");

        return Ok(group);
    }

    /// <summary>Изменяет название и описание группы; операция доступна её администраторам.</summary>
    [HttpPut("{groupId:guid}")]
    public async Task<IActionResult> UpdateGroup(Guid groupId, UpdateGroupRequest request)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Проверка групповой роли выполняется на сервере перед чтением изменяемой записи.
        var isAdmin = await _context.GroupMemberships.AnyAsync(membership =>
            membership.GroupId == groupId &&
            membership.UserId == currentUser.Id &&
            membership.GroupRole == GroupRole.Administrator &&
            membership.MembershipStatus == MembershipStatus.Active);

        if (!isAdmin) return Forbid();

        var group = await _context.WorkGroups.FirstOrDefaultAsync(item => item.Id == groupId && item.IsActive);
        if (group == null) return NotFound("Группа не найдена.");

        var name = request.Name.Trim();
        var duplicateName = await _context.WorkGroups.AnyAsync(item =>
            item.Id != groupId &&
            item.Name.ToLower() == name.ToLower());

        if (duplicateName)
            return Conflict("Группа с таким названием уже существует.");

        // Изменение данных группы сохраняется через ApplicationDbContext.
        group.Name = name;
        group.Description = request.Description?.Trim() ?? string.Empty;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict("Не удалось сохранить изменения группы.");
        }

        return Ok(new { Message = "Настройки группы сохранены." });
    }
}
