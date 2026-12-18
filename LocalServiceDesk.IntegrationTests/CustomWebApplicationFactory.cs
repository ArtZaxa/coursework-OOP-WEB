using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LocalServiceDesk.IntegrationTests;

/// <summary>
/// Запускает API поверх отдельной PostgreSQL test database.
/// Для каждого тестового класса создаётся собственная схема PostgreSQL,
/// поэтому параллельные тестовые классы не изменяют данные друг друга.
/// </summary>
public class CustomWebApplicationFactory<TProgram> : WebApplicationFactory<TProgram> where TProgram : class
{
    private readonly string _baseConnectionString;
    private readonly string _schemaConnectionString;
    private readonly string _schemaName = $"it_{Guid.NewGuid():N}";
    private int _schemaCleanupStarted;

    public CustomWebApplicationFactory()
    {
        // Отдельная строка подключения обязательна. Если она не задана,
        // тесты завершаются с понятной ошибкой вместо случайного подключения к основной БД.
        var configuredTestConnection = Environment.GetEnvironmentVariable("ConnectionStrings__TestConnection");
        if (string.IsNullOrWhiteSpace(configuredTestConnection))
        {
            throw new InvalidOperationException(
                "Не задана переменная ConnectionStrings__TestConnection. " +
                "Укажите отдельную PostgreSQL test database; основная БД приложения для тестов не используется.");
        }

        _baseConnectionString = configuredTestConnection;

        // Test database принадлежит выделенному тестовому пользователю.
        // Он может создавать и удалять схемы внутри test database, но не имеет доступа к основной БД.
        var bootstrapConnectionString = new NpgsqlConnectionStringBuilder(_baseConnectionString)
        {
            SearchPath = "public"
        }.ConnectionString;

        // Создаём уникальную схему до запуска WebApplicationFactory.
        // Далее EF Core применит миграции именно в эту схему через SearchPath.
        using (var connection = new NpgsqlConnection(bootstrapConnectionString))
        {
            connection.Open();

            using var command = new NpgsqlCommand(
                $"CREATE SCHEMA \"{_schemaName}\" AUTHORIZATION CURRENT_USER;",
                connection);
            command.ExecuteNonQuery();
        }

        _schemaConnectionString = new NpgsqlConnectionStringBuilder(_baseConnectionString)
        {
            SearchPath = $"{_schemaName},public"
        }.ConnectionString;
    }

    /// <summary>
    /// Направляет тестовый API в изолированную схему PostgreSQL и включает миграции.
    /// InMemory provider не используется: тесты работают с тем же PostgreSQL provider,
    /// что и приложение, включая реальные ограничения, индексы и транзакции.
    /// </summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            // Значения добавляются последним провайдером конфигурации и перекрывают
            // DefaultConnection из appsettings.json только внутри тестового host.
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _schemaConnectionString,
                ["Database:ApplyMigrationsOnStartup"] = "true",
                ["Database:MigrationsHistorySchema"] = _schemaName
            });
        });

        // Program.cs применяет миграции до обработки тестовых HTTP-запросов.
    }

    /// <summary>
    /// Удаляет только схему текущей фабрики после остановки тестового host.
    /// WebApplicationFactory вызывает Dispose(bool) и при синхронном, и при асинхронном
    /// освобождении ресурсов. Сама test database и схемы других классов не затрагиваются.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            DropTestSchema();
        }
    }

    /// <summary>Удаляет изолированную схему синхронно при обычном Dispose.</summary>
    private void DropTestSchema()
    {
        if (Interlocked.Exchange(ref _schemaCleanupStarted, 1) != 0)
        {
            return;
        }

        var connectionString = new NpgsqlConnectionStringBuilder(_baseConnectionString)
        {
            SearchPath = "public"
        }.ConnectionString;

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        using var command = new NpgsqlCommand(
            $"DROP SCHEMA IF EXISTS \"{_schemaName}\" CASCADE;",
            connection);
        command.ExecuteNonQuery();
    }
}
