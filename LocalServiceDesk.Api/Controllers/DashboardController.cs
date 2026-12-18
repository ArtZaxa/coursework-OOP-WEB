using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalServiceDesk.Api.Controllers;

/// <summary>
/// Возвращает сводные данные по группам и задачам, к которым имеет доступ текущий пользователь.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public DashboardController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    // -------------------------------------------------------------------------
    // ПРОВЕРКА COOKIE И ПОЛУЧЕНИЕ ТЕКУЩЕГО ПОЛЬЗОВАТЕЛЯ
    // Идентификатор берётся из прошедшей проверку cookie-сессии.
    // Данные пользователя и его членств повторно читаются из PostgreSQL.
    // -------------------------------------------------------------------------

    private async Task<ApplicationUser?> GetCurrentUserAsync()
    {
        var user = await _userManager.GetUserAsync(User);

        if (user == null || user.AccountStatus != AccountStatus.Active)
        {
            return null;
        }

        return user;
    }

    /// <summary>Возвращает сводные показатели и последние события доступных групп.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary()
    {
        var currentUser = await GetCurrentUserAsync();
        if (currentUser == null) return Unauthorized();

        // Root управляет аккаунтами и не участвует в рабочих группах.
        if (currentUser.SystemRole == SystemRole.RootAdministrator)
        {
            return Ok(new
            {
                Groups = Array.Empty<object>(),
                StatusCounts = new
                {
                    Open = 0,
                    InProgress = 0,
                    Blocked = 0,
                    Review = 0,
                    Done = 0,
                    Cancelled = 0
                },
                MyTasks = Array.Empty<object>(),
                FreeTasks = Array.Empty<object>(),
                RecentActivity = Array.Empty<object>()
            });
        }

        // Сначала определяется точный список активных групп текущего пользователя.
        var groups = await _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.UserId == currentUser.Id &&
                membership.MembershipStatus == MembershipStatus.Active &&
                membership.Group.IsActive)
            .Select(membership => new
            {
                GroupId = membership.Group.Id,
                GroupName = membership.Group.Name,
                GroupDescription = membership.Group.Description,
                Role = membership.GroupRole.ToString()
            })
            .ToListAsync();

        var groupIds = groups.Select(group => group.GroupId).ToList();

        if (groupIds.Count == 0)
        {
            return Ok(new
            {
                Groups = groups,
                StatusCounts = new
                {
                    Open = 0,
                    InProgress = 0,
                    Blocked = 0,
                    Review = 0,
                    Done = 0,
                    Cancelled = 0
                },
                MyTasks = Array.Empty<object>(),
                FreeTasks = Array.Empty<object>(),
                RecentActivity = Array.Empty<object>()
            });
        }

        // Выборка задач ограничивается только идентификаторами групп,
        // в которых у текущего пользователя есть активное членство.
        var tickets = await _context.Tickets
            .AsNoTracking()
            .Where(ticket => groupIds.Contains(ticket.GroupId))
            .OrderByDescending(ticket => ticket.CreatedAt)
            .Select(ticket => new
            {
                GroupId = ticket.GroupId,
                GroupName = ticket.Group.Name,
                Ticket = new
                {
                    ticket.Id,
                    ticket.TicketNumber,
                    ticket.Title,
                    Priority = ticket.Priority.ToString(),
                    Status = ticket.Status.ToString(),
                    ticket.AssigneeId,
                    AssigneeName = ticket.Assignee == null
                        ? null
                        : ticket.Assignee.FirstName + " " + ticket.Assignee.LastName,
                    AuthorName = ticket.CreatedBy.FirstName + " " + ticket.CreatedBy.LastName,
                    ticket.CreatedAt,
                    ticket.DueAt
                }
            })
            .ToListAsync();

        // Последние события берутся из истории задач только доступных групп.
        var recentActivity = await _context.TicketHistories
            .AsNoTracking()
            .Where(history => groupIds.Contains(history.Ticket.GroupId))
            .OrderByDescending(history => history.CreatedAt)
            .Take(10)
            .Select(history => new
            {
                history.Id,
                history.TicketId,
                history.Ticket.TicketNumber,
                history.Ticket.Title,
                GroupId = history.Ticket.GroupId,
                GroupName = history.Ticket.Group.Name,
                ChangedBy = history.ChangedBy.FirstName + " " + history.ChangedBy.LastName,
                history.EventType,
                history.OldValue,
                history.NewValue,
                history.CreatedAt
            })
            .ToListAsync();

        // Сводные значения вычисляются по уже отфильтрованному набору задач.
        var statusCounts = new
        {
            Open = tickets.Count(item => item.Ticket.Status == TicketStatus.Open.ToString()),
            InProgress = tickets.Count(item => item.Ticket.Status == TicketStatus.InProgress.ToString()),
            Blocked = tickets.Count(item => item.Ticket.Status == TicketStatus.Blocked.ToString()),
            Review = tickets.Count(item => item.Ticket.Status == TicketStatus.Review.ToString()),
            Done = tickets.Count(item => item.Ticket.Status == TicketStatus.Done.ToString()),
            Cancelled = tickets.Count(item => item.Ticket.Status == TicketStatus.Cancelled.ToString())
        };

        var myTasks = tickets
            .Where(item => item.Ticket.AssigneeId == currentUser.Id)
            .ToList();

        var freeTasks = tickets
            .Where(item =>
                item.Ticket.AssigneeId == null &&
                item.Ticket.Status == TicketStatus.Open.ToString())
            .ToList();

        return Ok(new
        {
            Groups = groups,
            StatusCounts = statusCounts,
            MyTasks = myTasks,
            FreeTasks = freeTasks,
            RecentActivity = recentActivity
        });
    }

    /// <summary>Возвращает задачи, назначенные текущему пользователю, из доступных ему групп.</summary>
    [HttpGet("my-tasks")]
    public async Task<IActionResult> GetMyTasks()
    {
        var currentUser = await GetCurrentUserAsync();
        if (currentUser == null) return Unauthorized();

        if (currentUser.SystemRole == SystemRole.RootAdministrator)
            return Ok(Array.Empty<object>());

        // Список групп извлекается из активных членств, а не из данных запроса клиента.
        var groupIds = await _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.UserId == currentUser.Id &&
                membership.MembershipStatus == MembershipStatus.Active &&
                membership.Group.IsActive)
            .Select(membership => membership.GroupId)
            .ToListAsync();

        var tasks = await _context.Tickets
            .AsNoTracking()
            .Where(ticket =>
                groupIds.Contains(ticket.GroupId) &&
                ticket.AssigneeId == currentUser.Id)
            .OrderByDescending(ticket => ticket.CreatedAt)
            .Select(ticket => new
            {
                GroupId = ticket.GroupId,
                GroupName = ticket.Group.Name,
                Ticket = new
                {
                    ticket.Id,
                    ticket.TicketNumber,
                    ticket.Title,
                    Priority = ticket.Priority.ToString(),
                    Status = ticket.Status.ToString(),
                    ticket.AssigneeId,
                    AssigneeName = ticket.Assignee == null
                        ? null
                        : ticket.Assignee.FirstName + " " + ticket.Assignee.LastName,
                    AuthorName = ticket.CreatedBy.FirstName + " " + ticket.CreatedBy.LastName,
                    ticket.CreatedAt,
                    ticket.DueAt
                }
            })
            .ToListAsync();

        return Ok(tasks);
    }

    /// <summary>Возвращает последние изменения в задачах доступных групп.</summary>
    [HttpGet("recent-activity")]
    public async Task<IActionResult> GetRecentActivity([FromQuery] int count = 10)
    {
        var currentUser = await GetCurrentUserAsync();
        if (currentUser == null) return Unauthorized();

        if (currentUser.SystemRole == SystemRole.RootAdministrator)
            return Ok(Array.Empty<object>());

        count = Math.Clamp(count, 1, 50);

        // Проверка членства выполняется на сервере для каждой записи истории.
        var groupIds = await _context.GroupMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.UserId == currentUser.Id &&
                membership.MembershipStatus == MembershipStatus.Active &&
                membership.Group.IsActive)
            .Select(membership => membership.GroupId)
            .ToListAsync();

        var activity = await _context.TicketHistories
            .AsNoTracking()
            .Where(history => groupIds.Contains(history.Ticket.GroupId))
            .OrderByDescending(history => history.CreatedAt)
            .Take(count)
            .Select(history => new
            {
                history.Id,
                history.TicketId,
                history.Ticket.TicketNumber,
                history.Ticket.Title,
                GroupId = history.Ticket.GroupId,
                GroupName = history.Ticket.Group.Name,
                ChangedBy = history.ChangedBy.FirstName + " " + history.ChangedBy.LastName,
                history.EventType,
                history.OldValue,
                history.NewValue,
                history.CreatedAt
            })
            .ToListAsync();

        return Ok(activity);
    }
}
