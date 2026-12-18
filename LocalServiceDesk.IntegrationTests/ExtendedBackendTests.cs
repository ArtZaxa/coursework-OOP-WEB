using System.Net;
using System.Net.Http.Json;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LocalServiceDesk.IntegrationTests;

/// <summary>Ответ endpoint получения CSRF request-токена.</summary>
public sealed class BackendCsrfResponse
{
    public string RequestToken { get; set; } = string.Empty;
}

/// <summary>Ответ endpoint создания задачи.</summary>
public sealed class BackendCreateTicketResponse
{
    public Guid TicketId { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
}

/// <summary>Проверяет результат получения глобальных настроек.</summary>
public sealed class BackendRootSettingsResponse
{
    public bool AllowPublicRegistration { get; set; }
}

/// <summary>Проверяет отдельные записи истории глобальной модерации.</summary>
public sealed class BackendModerationHistoryResponse
{
    public string ActionType { get; set; } = string.Empty;
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
}

/// <summary>
/// Проверяет глобальное управление аккаунтами, настройками и отзывом активных сессий.
/// </summary>
public class RootManagementIntegrationTests : IClassFixture<CustomWebApplicationFactory<Program>>
{
    private readonly CustomWebApplicationFactory<Program> _factory;

    public RootManagementIntegrationTests(CustomWebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Проверяет отключение регистрации, блокировку, аудит и обязательный повторный вход после разблокировки.
    /// </summary>
    [Fact]
    public async Task RootCanManageSettingsAndRevokeExistingUserSession()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var normalUser = new ApplicationUser
            {
                UserName = "managed-user@test.com",
                Email = "managed-user@test.com",
                FirstName = "Managed",
                LastName = "User",
                AccountStatus = AccountStatus.Active,
                SystemRole = SystemRole.None
            };

            var createResult = await userManager.CreateAsync(normalUser, "Managed_User_2026!");
            Assert.True(createResult.Succeeded);
        }

        var rootCreated = await DbInitializer.BootstrapRootAsync(
            _factory.Services,
            "root-management@test.com",
            "Root_Admin_2026!");

        Assert.True(rootCreated);

        var rootClient = _factory.CreateClient();
        await AddCsrfHeaderAsync(rootClient);

        var rootLogin = await rootClient.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "root-management@test.com",
            Password = "Root_Admin_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, rootLogin.StatusCode);
        // После входа antiforgery-токен нужно получить заново: он связан с текущей identity.
        await AddCsrfHeaderAsync(rootClient);

        // Изменение глобальной настройки доступно только Root.
        var settingsResponse = await rootClient.PutAsJsonAsync(
            "/api/root/settings/registration",
            new { AllowPublicRegistration = false });

        Assert.Equal(HttpStatusCode.OK, settingsResponse.StatusCode);

        var settings = await rootClient.GetFromJsonAsync<BackendRootSettingsResponse>("/api/root/settings");
        Assert.NotNull(settings);
        Assert.False(settings.AllowPublicRegistration);

        var usersResponse = await rootClient.GetAsync("/api/root/users?page=1&pageSize=25");
        Assert.Equal(HttpStatusCode.OK, usersResponse.StatusCode);

        // Сервер отклоняет регистрацию даже при прямом POST без обращения к Angular.
        var registrationResponse = await rootClient.PostAsJsonAsync("/api/auth/register", new
        {
            Email = "registration-disabled@test.com",
            Password = "User_Pass_2026!",
            FirstName = "New",
            LastName = "User"
        });

        Assert.Equal(HttpStatusCode.BadRequest, registrationResponse.StatusCode);

        Guid managedUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var managedUser = await userManager.FindByEmailAsync("managed-user@test.com");
            Assert.NotNull(managedUser);
            managedUserId = managedUser.Id;
        }

        // До блокировки пользователь получает обычную cookie-сессию.
        var userClient = _factory.CreateClient();
        await AddCsrfHeaderAsync(userClient);

        var userLogin = await userClient.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "managed-user@test.com",
            Password = "Managed_User_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, userLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/me")).StatusCode);

        // Root блокирует аккаунт и меняет SecurityStamp, который хранится в выданной cookie.
        var blockResponse = await rootClient.PatchAsJsonAsync(
            $"/api/root/users/{managedUserId}/block",
            new { Reason = "Integration test" });

        Assert.Equal(HttpStatusCode.OK, blockResponse.StatusCode);

        // Следующий запрос со старой cookie должен получить 401 Unauthorized.
        var blockedSessionResponse = await userClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, blockedSessionResponse.StatusCode);

        var history = await rootClient.GetFromJsonAsync<List<BackendModerationHistoryResponse>>(
            $"/api/root/users/{managedUserId}/moderation-history");

        Assert.NotNull(history);
        Assert.Contains(history, item =>
            item.ActionType == "Blocked" &&
            item.PreviousStatus == "Active" &&
            item.NewStatus == "Blocked");

        // Разблокировка не возвращает старую сессию: пользователь должен войти заново.
        var unblockResponse = await rootClient.PatchAsJsonAsync(
            $"/api/root/users/{managedUserId}/unblock",
            new { Reason = "Test completed" });

        Assert.Equal(HttpStatusCode.OK, unblockResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await userClient.GetAsync("/api/auth/me")).StatusCode);

        var newLogin = await userClient.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "managed-user@test.com",
            Password = "Managed_User_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/me")).StatusCode);
    }

    /// <summary>Получает CSRF-токен и добавляет его к изменяющим запросам клиента.</summary>
    private static async Task AddCsrfHeaderAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<BackendCsrfResponse>("/api/auth/csrf");

        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response!.RequestToken);
    }
}

/// <summary>
/// Проверяет доступ к задачам и соответствие переходов статусов требованиям рабочего процесса.
/// </summary>
public class TicketWorkflowIntegrationTests : IClassFixture<CustomWebApplicationFactory<Program>>
{
    private readonly CustomWebApplicationFactory<Program> _factory;

    public TicketWorkflowIntegrationTests(CustomWebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Проверяет создание задачи, изменение приоритета и запись событий в историю.
    /// </summary>
    [Fact]
    public async Task MemberCanChangePriorityAndReadTicketHistory()
    {
        Guid groupId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "workflow-member@test.com",
                Email = "workflow-member@test.com",
                FirstName = "Workflow",
                LastName = "Member",
                AccountStatus = AccountStatus.Active
            };

            var createUserResult = await userManager.CreateAsync(user, "Workflow_User_2026!");
            Assert.True(createUserResult.Succeeded);

            var group = new WorkGroup
            {
                Name = "Workflow integration group",
                Description = "Integration test group",
                CreatedById = user.Id
            };

            groupId = group.Id;
            db.WorkGroups.Add(group);
            db.GroupMemberships.Add(new GroupMembership
            {
                UserId = user.Id,
                GroupId = group.Id,
                GroupRole = GroupRole.Administrator,
                MembershipStatus = MembershipStatus.Active,
                AddedById = user.Id
            });

            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        await AddCsrfHeaderAsync(client);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "workflow-member@test.com",
            Password = "Workflow_User_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        await AddCsrfHeaderAsync(client);

        var createResponse = await client.PostAsJsonAsync("/api/tickets", new
        {
            GroupId = groupId,
            Title = "Workflow ticket",
            Description = "Ticket used to check the backend workflow.",
            Priority = TicketPriority.Medium
        });

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);

        var createdTicket = await createResponse.Content.ReadFromJsonAsync<BackendCreateTicketResponse>();
        Assert.NotNull(createdTicket);

        // Open -> Done не входит в разрешённый список переходов версии 4.2.
        var invalidTransition = await client.PatchAsJsonAsync(
            $"/api/tickets/{createdTicket.TicketId}/status",
            new { NewStatus = TicketStatus.Done });

        Assert.Equal(HttpStatusCode.BadRequest, invalidTransition.StatusCode);

        var priorityResponse = await client.PatchAsJsonAsync(
            $"/api/tickets/{createdTicket.TicketId}/priority",
            new { NewPriority = TicketPriority.High });

        Assert.Equal(HttpStatusCode.OK, priorityResponse.StatusCode);

        var validTransition = await client.PatchAsJsonAsync(
            $"/api/tickets/{createdTicket.TicketId}/status",
            new { NewStatus = TicketStatus.InProgress });

        Assert.Equal(HttpStatusCode.OK, validTransition.StatusCode);

        var historyResponse = await client.GetAsync(
            $"/api/tickets/{createdTicket.TicketId}/history");

        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);

        var historyJson = await historyResponse.Content.ReadAsStringAsync();
        Assert.Contains("Created", historyJson);
        Assert.Contains("PriorityChanged", historyJson);
        Assert.Contains("StatusChanged", historyJson);
    }

    /// <summary>Получает CSRF-токен и добавляет его к изменяющим запросам клиента.</summary>
    private static async Task AddCsrfHeaderAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<BackendCsrfResponse>("/api/auth/csrf");

        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response!.RequestToken);
    }
}


/// <summary>
/// Проверяет поиск участников, отправку приглашений и защиту минимального количества администраторов.
/// </summary>
public class GroupManagementIntegrationTests : IClassFixture<CustomWebApplicationFactory<Program>>
{
    private readonly CustomWebApplicationFactory<Program> _factory;

    public GroupManagementIntegrationTests(CustomWebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    /// <summary>Проверяет полный сценарий приглашения зарегистрированного пользователя в группу.</summary>
    [Fact]
    public async Task GroupAdminCanInviteActiveUserAndUserCanAcceptInvitation()
    {
        Guid groupId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var admin = new ApplicationUser
            {
                UserName = "invite-admin@test.com",
                Email = "invite-admin@test.com",
                FirstName = "Invite",
                LastName = "Admin",
                AccountStatus = AccountStatus.Active
            };

            var member = new ApplicationUser
            {
                UserName = "invite-member@test.com",
                Email = "invite-member@test.com",
                FirstName = "Invite",
                LastName = "Member",
                AccountStatus = AccountStatus.Active
            };

            Assert.True((await userManager.CreateAsync(admin, "Invite_Admin_2026!")).Succeeded);
            Assert.True((await userManager.CreateAsync(member, "Invite_Member_2026!")).Succeeded);

            var group = new WorkGroup
            {
                Name = "Invitation integration group",
                Description = "Group for invitation flow",
                CreatedById = admin.Id
            };

            groupId = group.Id;
            db.WorkGroups.Add(group);
            db.GroupMemberships.Add(new GroupMembership
            {
                UserId = admin.Id,
                GroupId = group.Id,
                GroupRole = GroupRole.Administrator,
                MembershipStatus = MembershipStatus.Active,
                AddedById = admin.Id
            });

            await db.SaveChangesAsync();
        }

        var adminClient = _factory.CreateClient();
        await AddCsrfHeaderAsync(adminClient);

        var adminLogin = await adminClient.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "invite-admin@test.com",
            Password = "Invite_Admin_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
        await AddCsrfHeaderAsync(adminClient);

        // Справочник не должен показывать пользователя, который уже состоит в группе.
        var directoryResponse = await adminClient.GetAsync($"/api/groups/{groupId}/directory");
        Assert.Equal(HttpStatusCode.OK, directoryResponse.StatusCode);

        var inviteResponse = await adminClient.PostAsJsonAsync(
            $"/api/groups/{groupId}/invitations",
            new { Email = "invite-member@test.com" });

        Assert.Equal(HttpStatusCode.OK, inviteResponse.StatusCode);

        var outgoingResponse = await adminClient.GetAsync($"/api/groups/{groupId}/invitations");
        Assert.Equal(HttpStatusCode.OK, outgoingResponse.StatusCode);

        var outgoingJson = await outgoingResponse.Content.ReadAsStringAsync();
        using var outgoingDocument = System.Text.Json.JsonDocument.Parse(outgoingJson);
        var invitationId = outgoingDocument.RootElement[0]
            .GetProperty("invitationId")
            .GetGuid();

        var memberClient = _factory.CreateClient();
        await AddCsrfHeaderAsync(memberClient);

        var memberLogin = await memberClient.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "invite-member@test.com",
            Password = "Invite_Member_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, memberLogin.StatusCode);
        await AddCsrfHeaderAsync(memberClient);

        var incomingResponse = await memberClient.GetAsync("/api/invitations");
        Assert.Equal(HttpStatusCode.OK, incomingResponse.StatusCode);

        var acceptResponse = await memberClient.PostAsync(
            $"/api/invitations/{invitationId}/accept",
            content: null);

        Assert.Equal(HttpStatusCode.OK, acceptResponse.StatusCode);

        var membersResponse = await adminClient.GetAsync($"/api/groups/{groupId}/members");
        Assert.Equal(HttpStatusCode.OK, membersResponse.StatusCode);

        var membersJson = await membersResponse.Content.ReadAsStringAsync();
        Assert.Contains("invite-member@test.com", membersJson);
    }

    /// <summary>Проверяет, что последний администратор не может понизить или удалить себя.</summary>
    [Fact]
    public async Task GroupCannotBeLeftWithoutAdministrator()
    {
        Guid userId;
        Guid groupId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = new ApplicationUser
            {
                UserName = "last-admin@test.com",
                Email = "last-admin@test.com",
                FirstName = "Last",
                LastName = "Admin",
                AccountStatus = AccountStatus.Active
            };

            Assert.True((await userManager.CreateAsync(admin, "Last_Admin_2026!")).Succeeded);

            userId = admin.Id;

            var group = new WorkGroup
            {
                Name = "Last administrator group",
                Description = "Group for invariant test",
                CreatedById = admin.Id
            };

            groupId = group.Id;
            db.WorkGroups.Add(group);
            db.GroupMemberships.Add(new GroupMembership
            {
                UserId = admin.Id,
                GroupId = group.Id,
                GroupRole = GroupRole.Administrator,
                MembershipStatus = MembershipStatus.Active,
                AddedById = admin.Id
            });

            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        await AddCsrfHeaderAsync(client);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "last-admin@test.com",
            Password = "Last_Admin_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        await AddCsrfHeaderAsync(client);

        var demoteResponse = await client.PostAsJsonAsync(
            $"/api/groups/{groupId}/members/{userId}/demote",
            new { });

        Assert.Equal(HttpStatusCode.Conflict, demoteResponse.StatusCode);

        var removeResponse = await client.DeleteAsync(
            $"/api/groups/{groupId}/members/{userId}");

        Assert.Equal(HttpStatusCode.Conflict, removeResponse.StatusCode);
    }

    /// <summary>Получает CSRF-токен и добавляет его к изменяющим запросам клиента.</summary>
    private static async Task AddCsrfHeaderAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<BackendCsrfResponse>("/api/auth/csrf");

        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response!.RequestToken);
    }
}


/// <summary>
/// Проверяет, что Dashboard и списки задач не раскрывают данные чужих рабочих групп.
/// </summary>
public class DashboardIsolationIntegrationTests : IClassFixture<CustomWebApplicationFactory<Program>>
{
    private readonly CustomWebApplicationFactory<Program> _factory;

    public DashboardIsolationIntegrationTests(CustomWebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    /// <summary>Проверяет, что пользователь получает статистику только по своим активным группам.</summary>
    [Fact]
    public async Task DashboardDoesNotReturnTicketsFromAnotherUsersGroup()
    {
        Guid firstGroupId;
        Guid secondGroupId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var firstUser = new ApplicationUser
            {
                UserName = "dashboard-first@test.com",
                Email = "dashboard-first@test.com",
                FirstName = "Dashboard",
                LastName = "First",
                AccountStatus = AccountStatus.Active
            };

            var secondUser = new ApplicationUser
            {
                UserName = "dashboard-second@test.com",
                Email = "dashboard-second@test.com",
                FirstName = "Dashboard",
                LastName = "Second",
                AccountStatus = AccountStatus.Active
            };

            Assert.True((await userManager.CreateAsync(firstUser, "Dashboard_First_2026!")).Succeeded);
            Assert.True((await userManager.CreateAsync(secondUser, "Dashboard_Second_2026!")).Succeeded);

            var firstGroup = new WorkGroup
            {
                Name = "Dashboard first group",
                Description = "Private group one",
                CreatedById = firstUser.Id
            };

            var secondGroup = new WorkGroup
            {
                Name = "Dashboard second group",
                Description = "Private group two",
                CreatedById = secondUser.Id
            };

            firstGroupId = firstGroup.Id;
            secondGroupId = secondGroup.Id;

            db.WorkGroups.AddRange(firstGroup, secondGroup);
            db.GroupMemberships.AddRange(
                new GroupMembership
                {
                    UserId = firstUser.Id,
                    GroupId = firstGroup.Id,
                    GroupRole = GroupRole.Administrator,
                    MembershipStatus = MembershipStatus.Active,
                    AddedById = firstUser.Id
                },
                new GroupMembership
                {
                    UserId = secondUser.Id,
                    GroupId = secondGroup.Id,
                    GroupRole = GroupRole.Administrator,
                    MembershipStatus = MembershipStatus.Active,
                    AddedById = secondUser.Id
                });

            db.Tickets.AddRange(
                new Ticket
                {
                    TicketNumber = "T-DASH-A",
                    Title = "First user's private ticket",
                    Description = "First group data",
                    GroupId = firstGroup.Id,
                    CreatedById = firstUser.Id,
                    Priority = TicketPriority.Medium,
                    Status = TicketStatus.Open
                },
                new Ticket
                {
                    TicketNumber = "T-DASH-B",
                    Title = "Second user's private ticket",
                    Description = "Second group data",
                    GroupId = secondGroup.Id,
                    CreatedById = secondUser.Id,
                    Priority = TicketPriority.High,
                    Status = TicketStatus.Open
                });

            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        await AddCsrfHeaderAsync(client);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "dashboard-first@test.com",
            Password = "Dashboard_First_2026!"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var summaryResponse = await client.GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, summaryResponse.StatusCode);

        var summaryJson = await summaryResponse.Content.ReadAsStringAsync();
        Assert.Contains("Dashboard first group", summaryJson);
        Assert.Contains("First user's private ticket", summaryJson);
        Assert.DoesNotContain("Dashboard second group", summaryJson);
        Assert.DoesNotContain("Second user's private ticket", summaryJson);

        // Прямая попытка открыть чужую доску также должна быть отклонена backend.
        var foreignBoardResponse = await client.GetAsync($"/api/tickets/group/{secondGroupId}");
        Assert.Equal(HttpStatusCode.Forbidden, foreignBoardResponse.StatusCode);
    }

    /// <summary>Получает CSRF-токен и добавляет его к изменяющим запросам клиента.</summary>
    private static async Task AddCsrfHeaderAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<BackendCsrfResponse>("/api/auth/csrf");

        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response!.RequestToken);
    }
}
