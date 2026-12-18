using System.Net;
using System.Net.Http.Json;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LocalServiceDesk.IntegrationTests;

/// <summary>Ответ API с CSRF-токеном, используемый тестовыми запросами.</summary>
public sealed class CsrfTokenResponse
{
    public string RequestToken { get; set; } = string.Empty;
}

/// <summary>Краткая информация об ожидающей проверки учётной записи.</summary>
public sealed class PendingDto
{
    public Guid Id { get; set; }
}

/// <summary>Результат создания задачи в тестовом сценарии.</summary>
public sealed class CreateTicketResponse
{
    public Guid TicketId { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
}

/// <summary>
/// Проверяет глобальные операции управления учётными записями.
/// </summary>
public class AdminFlowTests : IClassFixture<CustomWebApplicationFactory<Program>>
{
    private readonly CustomWebApplicationFactory<Program> _factory;

    public AdminFlowTests(CustomWebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Проверяет создание нескольких Root и прохождение заявки обычного пользователя.
    /// </summary>
    [Fact]
    public async Task RootCanApproveUserAndMultipleRootsCanBeCreated()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        }

        var firstRootCreated = await DbInitializer.BootstrapRootAsync(
            _factory.Services,
            "root-one@test.com",
            "Root_Admin_2026!");
        var secondRootCreated = await DbInitializer.BootstrapRootAsync(
            _factory.Services,
            "root-two@test.com",
            "Root_Admin_2026!");

        Assert.True(firstRootCreated);
        Assert.True(secondRootCreated);

        var client = _factory.CreateClient();
        await AddCsrfHeaderAsync(client);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "root-one@test.com",
            Password = "Root_Admin_2026!"
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        await AddCsrfHeaderAsync(client);

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = "new-user@test.com",
            Password = "User_Pass_2026!",
            FirstName = "Alex",
            LastName = "User"
        });
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var pending = await client.GetFromJsonAsync<List<PendingDto>>("/api/root/registrations");
        var userToApprove = Assert.Single(pending!);

        var approveResponse = await client.PostAsync(
            $"/api/root/registrations/{userToApprove.Id}/approve",
            content: null);

        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);
    }

    /// <summary>Получает тестовый request-токен и добавляет его в заголовки изменяющих запросов.</summary>
    private static async Task AddCsrfHeaderAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response!.RequestToken);
    }

}

/// <summary>
/// Проверяет создание задачи участником рабочей группы.
/// </summary>
public class TicketFlowTests : IClassFixture<CustomWebApplicationFactory<Program>>
{
    private readonly CustomWebApplicationFactory<Program> _factory;

    public TicketFlowTests(CustomWebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Проверяет, что участник активной группы может создать задачу.
    /// </summary>
    [Fact]
    public async Task UserCanCreateTicket()
    {
        Guid groupId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var user = new ApplicationUser
            {
                UserName = "worker@test.com",
                Email = "worker@test.com",
                AccountStatus = AccountStatus.Active
            };
            var createUserResult = await userManager.CreateAsync(user, "Worker_2026!");
            Assert.True(createUserResult.Succeeded);

            var group = new WorkGroup
            {
                Id = Guid.NewGuid(),
                Name = "Test group",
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
        var csrfResponse = await client.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        Assert.False(string.IsNullOrWhiteSpace(csrfResponse?.RequestToken));
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", csrfResponse!.RequestToken);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "worker@test.com",
            Password = "Worker_2026!"
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        await AddCsrfHeaderAsync(client);

        var createResponse = await client.PostAsJsonAsync("/api/tickets", new
        {
            GroupId = groupId,
            Title = "Test task",
            Description = "Test description",
            Priority = TicketPriority.Medium
        });

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var ticket = await createResponse.Content.ReadFromJsonAsync<CreateTicketResponse>();
        Assert.NotNull(ticket);
        Assert.NotEqual(Guid.Empty, ticket.TicketId);
    }

    /// <summary>
    /// Получает новый CSRF-токен для текущей cookie-сессии и обновляет заголовок клиента.
    /// После входа токен, выданный анонимному пользователю, больше не подходит.
    /// </summary>
    private static async Task AddCsrfHeaderAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        Assert.False(string.IsNullOrWhiteSpace(response?.RequestToken));

        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", response!.RequestToken);
    }

}
