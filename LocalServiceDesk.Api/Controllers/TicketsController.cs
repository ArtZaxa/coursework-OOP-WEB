using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>
/// Данные, необходимые для создания задачи в рабочей группе.
/// Обычные свойства обеспечивают совместимую с ASP.NET Core 10 проверку DataAnnotations.
/// </summary>
public class CreateTicketRequest
{
    public Guid GroupId { get; set; }

    [Required]
    [StringLength(160, MinimumLength = 3)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(4000, MinimumLength = 1)]
    public string Description { get; set; } = string.Empty;

    [EnumDataType(typeof(TicketPriority))]
    public TicketPriority Priority { get; set; }

    public DateTime? DueAt { get; set; }
}

/// <summary>Новое состояние задачи.</summary>
public class ChangeStatusRequest
{
    [EnumDataType(typeof(TicketStatus))]
    public TicketStatus NewStatus { get; set; }
}

/// <summary>Новый приоритет задачи.</summary>
public class ChangePriorityRequest
{
    [EnumDataType(typeof(TicketPriority))]
    public TicketPriority NewPriority { get; set; }
}

/// <summary>Текст нового комментария к задаче.</summary>
public class AddCommentRequest
{
    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public string Text { get; set; } = string.Empty;
}

/// <summary>Краткая информация о задаче для доски и списков.</summary>
public record TicketSummaryResponse(
    Guid Id,
    string TicketNumber,
    string Title,
    string Priority,
    string Status,
    Guid? AssigneeId,
    string? AssigneeName,
    string AuthorName,
    DateTime CreatedAt,
    DateTime? DueAt);

/// <summary>
/// Обрабатывает задачи, назначения, статусы, приоритеты, комментарии и историю изменений.
/// </summary>
[ApiController]
[Route("api/tickets")]
[Authorize]
public class TicketsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public TicketsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    // -------------------------------------------------------------------------
    // ПРОВЕРКА COOKIE И ПОЛУЧЕНИЕ ТЕКУЩЕГО ПОЛЬЗОВАТЕЛЯ
    // UserManager получает ID из проверенной Identity cookie и загружает
    // актуальную запись пользователя. Root не участвует в работе с задачами.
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

    // -------------------------------------------------------------------------
    // ПРОВЕРКА ДОСТУПА К ГРУППЕ
    // GroupId из URL или тела запроса не доверенный.
    // Перед чтением и изменением задачи проверяется активное членство в группе.
    // -------------------------------------------------------------------------

    private Task<bool> IsGroupMemberAsync(Guid groupId, Guid userId)
    {
        return _context.GroupMemberships.AnyAsync(membership =>
            membership.GroupId == groupId &&
            membership.UserId == userId &&
            membership.MembershipStatus == MembershipStatus.Active &&
            membership.Group.IsActive);
    }

    /// <summary>Возвращает задачи всех доступных групп с необязательными фильтрами.</summary>
    [HttpGet]
    public async Task<IActionResult> GetTickets(
        [FromQuery] Guid? groupId,
        [FromQuery] TicketStatus? status,
        [FromQuery] TicketPriority? priority,
        [FromQuery] bool? assignedToMe)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Сначала формируется список разрешённых групп из активных членств.
        var groupIds = _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.UserId == currentUser.Id &&
                membership.MembershipStatus == MembershipStatus.Active &&
                membership.Group.IsActive)
            .Select(membership => membership.GroupId);

        if (groupId.HasValue)
        {
            // Проверка доступа выполняется асинхронным запросом, а не синхронным
            // IQueryable.Contains, чтобы не блокировать поток ASP.NET Core.
            var hasGroupAccess = await _context.GroupMemberships
                .AsNoTracking()
                .AnyAsync(membership =>
                    membership.GroupId == groupId.Value &&
                    membership.UserId == currentUser.Id &&
                    membership.MembershipStatus == MembershipStatus.Active &&
                    membership.Group.IsActive);

            if (!hasGroupAccess) return Forbid();
        }

        // Все фильтры применяются к запросу EF Core до загрузки строк из PostgreSQL.
        var query = _context.Tickets
            .AsNoTracking()
            .Where(ticket => groupIds.Contains(ticket.GroupId));

        if (groupId.HasValue)
            query = query.Where(ticket => ticket.GroupId == groupId.Value);

        if (status.HasValue)
            query = query.Where(ticket => ticket.Status == status.Value);

        if (priority.HasValue)
            query = query.Where(ticket => ticket.Priority == priority.Value);

        if (assignedToMe == true)
            query = query.Where(ticket => ticket.AssigneeId == currentUser.Id);
        else if (assignedToMe == false)
            query = query.Where(ticket => ticket.AssigneeId == null);

        var tickets = await query
            .OrderByDescending(ticket => ticket.CreatedAt)
            .Select(ticket => new
            {
                ticket.GroupId,
                GroupName = ticket.Group.Name,
                Ticket = new TicketSummaryResponse(
                    ticket.Id,
                    ticket.TicketNumber,
                    ticket.Title,
                    ticket.Priority.ToString(),
                    ticket.Status.ToString(),
                    ticket.AssigneeId,
                    ticket.Assignee == null
                        ? null
                        : ticket.Assignee.FirstName + " " + ticket.Assignee.LastName,
                    ticket.CreatedBy.FirstName + " " + ticket.CreatedBy.LastName,
                    ticket.CreatedAt,
                    ticket.DueAt)
            })
            .ToListAsync();

        return Ok(tickets);
    }

    /// <summary>Создаёт задачу и фиксирует событие создания в истории.</summary>
    [HttpPost]
    public async Task<IActionResult> CreateTicket(CreateTicketRequest request)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // GroupId из тела запроса не считается доверенным значением.
        if (request.GroupId == Guid.Empty)
            return BadRequest("Не указана рабочая группа.");

        // Проверяется членство в группе, переданной клиентом.
        if (!await IsGroupMemberAsync(request.GroupId, currentUser.Id))
            return Forbid();

        var ticket = new Ticket
        {
            TicketNumber = "T-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)),
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            GroupId = request.GroupId,
            CreatedById = currentUser.Id,
            Priority = request.Priority,
            Status = TicketStatus.Open,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            DueAt = request.DueAt
        };

        // Создание задачи и первая запись истории выполняются одним сохранением.
        _context.Tickets.Add(ticket);
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket.Id,
            ChangedById = currentUser.Id,
            EventType = "Created",
            NewValue = TicketStatus.Open.ToString()
        });

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict("Не удалось создать задачу. Повторите запрос.");
        }

        return Ok(new { TicketId = ticket.Id, TicketNumber = ticket.TicketNumber });
    }

    /// <summary>Возвращает задачи одной группы для отображения Kanban-доски.</summary>
    [HttpGet("group/{groupId:guid}")]
    public async Task<IActionResult> GetGroupTickets(Guid groupId)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        if (!await IsGroupMemberAsync(groupId, currentUser.Id))
            return Forbid();

        // В выборку включаются только поля, необходимые для карточки задачи.
        var tickets = await _context.Tickets
            .AsNoTracking()
            .Where(ticket => ticket.GroupId == groupId)
            .OrderByDescending(ticket => ticket.CreatedAt)
            .Select(ticket => new TicketSummaryResponse(
                ticket.Id,
                ticket.TicketNumber,
                ticket.Title,
                ticket.Priority.ToString(),
                ticket.Status.ToString(),
                ticket.AssigneeId,
                ticket.Assignee == null
                    ? null
                    : ticket.Assignee.FirstName + " " + ticket.Assignee.LastName,
                ticket.CreatedBy.FirstName + " " + ticket.CreatedBy.LastName,
                ticket.CreatedAt,
                ticket.DueAt))
            .ToListAsync();

        return Ok(tickets);
    }

    /// <summary>Назначает свободную открытую задачу текущему пользователю.</summary>
    [HttpPatch("{id:guid}/claim")]
    public async Task<IActionResult> ClaimTicket(Guid id)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // До обновления определяется группа задачи и проверяется членство текущего пользователя.
        var ticket = await _context.Tickets.FirstOrDefaultAsync(item => item.Id == id);
        if (ticket == null) return NotFound("Задача не найдена.");
        if (!await IsGroupMemberAsync(ticket.GroupId, currentUser.Id)) return Forbid();

        // Условное обновление выполняется непосредственно в PostgreSQL.
        // Только один запрос сможет назначить исполнителя, пока AssigneeId равен NULL.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var rowsAffected = await _context.Tickets
                .Where(item =>
                    item.Id == id &&
                    item.AssigneeId == null &&
                    item.Status == TicketStatus.Open)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.AssigneeId, currentUser.Id)
                    .SetProperty(item => item.Status, TicketStatus.InProgress)
                    .SetProperty(item => item.UpdatedAt, DateTime.UtcNow));

            if (rowsAffected == 0)
            {
                await transaction.RollbackAsync();
                return Conflict("Задача уже назначена или больше не находится в статусе Open.");
            }

            // История создаётся только после успешного атомарного назначения.
            _context.TicketHistories.Add(new TicketHistory
            {
                TicketId = id,
                ChangedById = currentUser.Id,
                EventType = "Claimed",
                OldValue = TicketStatus.Open.ToString(),
                NewValue = TicketStatus.InProgress.ToString()
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            return Conflict("Не удалось назначить задачу. Обновите страницу и повторите попытку.");
        }

        return Ok(new { Message = "Задача взята в работу." });
    }

    /// <summary>Изменяет статус задачи в соответствии с допустимыми переходами.</summary>
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> ChangeStatus(Guid id, ChangeStatusRequest request)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        var ticket = await _context.Tickets.FirstOrDefaultAsync(item => item.Id == id);
        if (ticket == null) return NotFound("Задача не найдена.");
        if (!await IsGroupMemberAsync(ticket.GroupId, currentUser.Id)) return Forbid();

        // Переход проверяется на сервере независимо от списка доступных кнопок в Angular.
        if (!IsValidTransition(ticket.Status, request.NewStatus))
        {
            return BadRequest(
                $"Недопустимый переход статуса: {ticket.Status} -> {request.NewStatus}");
        }

        var oldStatus = ticket.Status;
        ticket.Status = request.NewStatus;
        ticket.UpdatedAt = DateTime.UtcNow;
        ticket.CompletedAt = request.NewStatus == TicketStatus.Done
            ? DateTime.UtcNow
            : null;

        // Изменение статуса и событие истории сохраняются вместе.
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = id,
            ChangedById = currentUser.Id,
            EventType = "StatusChanged",
            OldValue = oldStatus.ToString(),
            NewValue = request.NewStatus.ToString()
        });

        await _context.SaveChangesAsync();

        return Ok(new { Message = "Статус изменён." });
    }

    /// <summary>Изменяет приоритет задачи и записывает старое и новое значение в историю.</summary>
    [HttpPatch("{id:guid}/priority")]
    public async Task<IActionResult> ChangePriority(Guid id, ChangePriorityRequest request)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        var ticket = await _context.Tickets.FirstOrDefaultAsync(item => item.Id == id);
        if (ticket == null) return NotFound("Задача не найдена.");
        if (!await IsGroupMemberAsync(ticket.GroupId, currentUser.Id)) return Forbid();

        if (ticket.Priority == request.NewPriority)
            return Ok(new { Message = "Приоритет не изменился." });

        var oldPriority = ticket.Priority;
        ticket.Priority = request.NewPriority;
        ticket.UpdatedAt = DateTime.UtcNow;

        // Событие PriorityChanged позволяет отобразить изменение в истории карточки.
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = id,
            ChangedById = currentUser.Id,
            EventType = "PriorityChanged",
            OldValue = oldPriority.ToString(),
            NewValue = request.NewPriority.ToString()
        });

        await _context.SaveChangesAsync();

        return Ok(new { Message = "Приоритет изменён." });
    }

    /// <summary>Возвращает подробную карточку задачи, комментарии и историю изменений.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetTicketDetails(Guid id)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        // Связанные сущности загружаются для формирования полной карточки задачи.
        var ticket = await _context.Tickets
            .AsNoTracking()
            .Include(item => item.CreatedBy)
            .Include(item => item.Assignee)
            .Include(item => item.Group)
            .Include(item => item.Comments).ThenInclude(comment => comment.Author)
            .Include(item => item.History).ThenInclude(history => history.ChangedBy)
            .FirstOrDefaultAsync(item => item.Id == id);

        if (ticket == null) return NotFound("Задача не найдена.");
        if (!await IsGroupMemberAsync(ticket.GroupId, currentUser.Id))
            return Forbid();

        var result = new
        {
            ticket.Id,
            ticket.TicketNumber,
            ticket.Title,
            ticket.Description,
            ticket.GroupId,
            GroupName = ticket.Group.Name,
            Status = ticket.Status.ToString(),
            Priority = ticket.Priority.ToString(),
            CreatedBy = ticket.CreatedBy.FirstName + " " + ticket.CreatedBy.LastName,
            Assignee = ticket.Assignee != null
                ? ticket.Assignee.FirstName + " " + ticket.Assignee.LastName
                : "Свободна",
            ticket.AssigneeId,
            ticket.CreatedAt,
            ticket.UpdatedAt,
            ticket.DueAt,
            ticket.CompletedAt,
            Comments = ticket.Comments
                .OrderBy(comment => comment.CreatedAt)
                .Select(comment => new
                {
                    comment.Id,
                    AuthorName = comment.Author.FirstName + " " + comment.Author.LastName,
                    comment.Text,
                    comment.CreatedAt
                }),
            History = ticket.History
                .OrderBy(history => history.CreatedAt)
                .Select(history => new
                {
                    history.Id,
                    ChangedBy = history.ChangedBy.FirstName + " " + history.ChangedBy.LastName,
                    history.EventType,
                    history.OldValue,
                    history.NewValue,
                    history.CreatedAt
                })
        };

        return Ok(result);
    }

    /// <summary>Возвращает историю изменений задачи отдельным списком.</summary>
    [HttpGet("{id:guid}/history")]
    public async Task<IActionResult> GetTicketHistory(Guid id)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        var ticket = await _context.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id);

        if (ticket == null) return NotFound("Задача не найдена.");
        if (!await IsGroupMemberAsync(ticket.GroupId, currentUser.Id)) return Forbid();

        // В историю не попадают события задач из других групп.
        var history = await _context.TicketHistories
            .AsNoTracking()
            .Where(item => item.TicketId == id)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                item.Id,
                ChangedBy = item.ChangedBy.FirstName + " " + item.ChangedBy.LastName,
                item.EventType,
                item.OldValue,
                item.NewValue,
                item.CreatedAt
            })
            .ToListAsync();

        return Ok(history);
    }

    /// <summary>Добавляет комментарий и соответствующую запись в историю задачи.</summary>
    [HttpPost("{id:guid}/comments")]
    public async Task<IActionResult> AddComment(Guid id, AddCommentRequest request)
    {
        var currentUser = await GetActiveUserAsync();
        if (currentUser == null) return Unauthorized();
        if (currentUser.SystemRole == SystemRole.RootAdministrator) return Forbid();

        var ticket = await _context.Tickets.FirstOrDefaultAsync(item => item.Id == id);
        if (ticket == null) return NotFound("Задача не найдена.");
        if (!await IsGroupMemberAsync(ticket.GroupId, currentUser.Id)) return Forbid();

        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest("Текст комментария не может быть пустым.");

        var commentText = request.Text.Trim();
        var comment = new TicketComment
        {
            TicketId = id,
            AuthorId = currentUser.Id,
            Text = commentText,
            CreatedAt = DateTime.UtcNow
        };

        var history = new TicketHistory
        {
            TicketId = id,
            ChangedById = currentUser.Id,
            EventType = "CommentAdded",
            NewValue = commentText,
            CreatedAt = DateTime.UtcNow
        };

        // Комментарий, событие истории и дата обновления задачи сохраняются вместе.
        _context.TicketComments.Add(comment);
        _context.TicketHistories.Add(history);
        ticket.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return Ok(new { Message = "Комментарий добавлен." });
    }

    // -------------------------------------------------------------------------
    // ПРАВИЛА РАБОЧЕГО ПРОЦЕССА
    // Разрешённые переходы хранятся на backend и применяются при каждом запросе.
    // Изменить статус напрямую через произвольное значение клиент не может.
    // -------------------------------------------------------------------------

    private static bool IsValidTransition(TicketStatus current, TicketStatus next)
    {
        return current switch
        {
            TicketStatus.Open => next is TicketStatus.InProgress or TicketStatus.Cancelled,
            TicketStatus.InProgress => next is TicketStatus.Blocked or TicketStatus.Review or TicketStatus.Done,
            TicketStatus.Blocked => next is TicketStatus.InProgress,
            TicketStatus.Review => next is TicketStatus.InProgress or TicketStatus.Done,
            _ => false
        };
    }
}
