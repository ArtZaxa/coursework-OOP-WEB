using System.Net;
using System.Text;
using LocalServiceDesk.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// -----------------------------------------------------------------------------
// 1. ПОДКЛЮЧЕНИЕ ИНФРАСТРУКТУРЫ
// Здесь настраивается PostgreSQL и постоянное хранилище ключей cookie-сессий.
// -----------------------------------------------------------------------------

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    var migrationsHistorySchema = builder.Configuration["Database:MigrationsHistorySchema"];

    options.UseNpgsql(connectionString, postgresOptions =>
    {
        // В обычной работе история миграций остаётся в public.
        // Интеграционные тесты передают собственную схему, чтобы EF Core не обращался
        // к общей public.__EFMigrationsHistory и не смешивал миграции тестовых классов.
        if (!string.IsNullOrWhiteSpace(migrationsHistorySchema))
        {
            postgresOptions.MigrationsHistoryTable("__EFMigrationsHistory", migrationsHistorySchema);
        }
    });
});

// Reverse proxy используется только как источник исходного IP и схемы запроса.
// В Docker в конфигурации указывается адрес внутреннего Nginx.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    var knownProxy = builder.Configuration["ReverseProxy:KnownProxy"];
    if (IPAddress.TryParse(knownProxy, out var proxyAddress))
    {
        options.KnownProxies.Add(proxyAddress);
    }
});

// Ключи Data Protection сохраняются между перезапусками API.
// Без постоянного хранилища ранее выданные cookie могут перестать расшифровываться.
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    Directory.CreateDirectory(dataProtectionKeysPath);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
        .SetApplicationName("LocalServiceDesk");
}
else
{
    builder.Services.AddDataProtection().SetApplicationName("LocalServiceDesk");
}

// -----------------------------------------------------------------------------
// 2. ASP.NET CORE IDENTITY
// Identity отвечает за хранение пользователей, хэширование паролей,
// проверку пароля, блокировку после неудачных попыток и выдачу cookie.
// -----------------------------------------------------------------------------

builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = true;

    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
})
.AddRoles<IdentityRole<Guid>>()
.AddSignInManager()
.AddEntityFrameworkStores<ApplicationDbContext>();

// -----------------------------------------------------------------------------
// 3. COOKIE-АУТЕНТИФИКАЦИЯ И ПРОВЕРКА АКТИВНОСТИ АККАУНТА
// Браузер автоматически передаёт HttpOnly cookie при каждом запросе.
// OnValidatePrincipal дополнительно проверяет пользователя в PostgreSQL,
// поэтому глобальная блокировка действует и для уже открытой сессии.
// -----------------------------------------------------------------------------

// Проект развёртывается по HTTP, поэтому cookie не получает флаг Secure.
// HTTP не шифрует пароль и cookie-сессию при передаче по сети.
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies(options =>
    {
        // ApplicationCookie создаётся AddIdentityCookies; явная проверка
        // сохраняет обязательную настройку и исключает обращение к null.
        var applicationCookie = options.ApplicationCookie
            ?? throw new InvalidOperationException("Identity application cookie was not registered.");

        applicationCookie.Configure(cookie =>
        {
            cookie.Cookie.Name = "LocalServiceDesk.Auth";
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SameSite = SameSiteMode.Lax;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.None;

            cookie.ExpireTimeSpan = TimeSpan.FromHours(8);
            cookie.SlidingExpiration = true;

            // API отвечает HTTP-кодами, а не перенаправляет запрос на HTML-страницу входа.
            cookie.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };

            cookie.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };

            // Проверка выполняется на каждом запросе, для которого требуется аутентификация.
            // Сначала из защищённой cookie извлекается идентификатор пользователя,
            // затем актуальная запись загружается через UserManager из PostgreSQL.
            cookie.Events.OnValidatePrincipal = async context =>
            {
                var services = context.HttpContext.RequestServices;
                var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
                var identityOptions = services.GetRequiredService<IOptions<IdentityOptions>>().Value;

                var userId = context.Principal?
                    .FindFirst(identityOptions.ClaimsIdentity.UserIdClaimType)?.Value;

                var cookieStamp = context.Principal?
                    .FindFirst(identityOptions.ClaimsIdentity.SecurityStampClaimType)?.Value;

                ApplicationUser? currentUser = null;

                if (Guid.TryParse(userId, out var parsedUserId))
                {
                    currentUser = await userManager.FindByIdAsync(parsedUserId.ToString());
                }

                var currentStamp = currentUser == null
                    ? null
                    : await userManager.GetSecurityStampAsync(currentUser);

                // При удалённом аккаунте, неактивном статусе или смене SecurityStamp
                // текущая cookie отклоняется и удаляется из браузера.
                var isSessionValid =
                    currentUser != null &&
                    currentUser.AccountStatus == AccountStatus.Active &&
                    !string.IsNullOrWhiteSpace(cookieStamp) &&
                    string.Equals(cookieStamp, currentStamp, StringComparison.Ordinal);

                if (!isSessionValid)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                }
            };
        });
    });

// -----------------------------------------------------------------------------
// 4. ЗАЩИТА ОТ CSRF
// Для изменяющих запросов браузер должен передать request-токен в заголовке
// X-XSRF-TOKEN. Сам токен выдаётся отдельным GET /api/auth/csrf.
// -----------------------------------------------------------------------------

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "XSRF-TOKEN";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.None;
});

// -----------------------------------------------------------------------------
// 5. MVC, АВТОРИЗАЦИЯ И OPENAPI
// Автоматическая проверка DataAnnotations выполняется до входа в методы
// контроллеров. Изменяющие HTTP-методы дополнительно проходят CSRF-фильтр.
// -----------------------------------------------------------------------------

builder.Services.AddAuthorization();
// AddControllersWithViews регистрирует MVC ViewFeatures-сервисы, в которых
// находится AutoValidateAntiforgeryTokenAuthorizationFilter. Само приложение
// не использует Razor Views, но эти сервисы нужны глобальному CSRF-фильтру.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});
builder.Services.AddOpenApi();

// -----------------------------------------------------------------------------
// 6. ЛОКАЛЬНАЯ КОМАНДА СОЗДАНИЯ ROOT
// Команда выполняется отдельно от HTTP-сервера и создаёт системную учётную
// запись через ASP.NET Core Identity. Повторный запуск с новым Email разрешён.
// -----------------------------------------------------------------------------

if (args.Contains("bootstrap-root", StringComparer.OrdinalIgnoreCase))
{
    await using var bootstrapApp = builder.Build();

    // При запуске bootstrap-команды база также приводится к актуальной схеме.
    // Это позволяет создать первого Root на полностью пустой PostgreSQL без
    // предварительного ручного запуска обычного HTTP-сервера.
    if (bootstrapApp.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
    {
        await using var bootstrapMigrationScope = bootstrapApp.Services.CreateAsyncScope();
        var bootstrapDb = bootstrapMigrationScope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        await bootstrapDb.Database.MigrateAsync();
    }

    Console.WriteLine("Создание Root Administrator");
    Console.Write("Email: ");
    var email = Console.ReadLine();

    Console.Write("Пароль: ");
    var password = ReadPassword();
    Console.WriteLine();

    Console.Write("Повторите пароль: ");
    var passwordConfirmation = ReadPassword();
    Console.WriteLine();

    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
    {
        Console.WriteLine("Email и пароль должны быть заполнены.");
        Environment.ExitCode = 1;
        return;
    }

    if (!string.Equals(password, passwordConfirmation, StringComparison.Ordinal))
    {
        Console.WriteLine("Введённые пароли не совпадают.");
        Environment.ExitCode = 1;
        return;
    }

    var created = await DbInitializer.BootstrapRootAsync(bootstrapApp.Services, email, password);
    if (!created)
    {
        Environment.ExitCode = 1;
    }

    return;
}

var app = builder.Build();

// -----------------------------------------------------------------------------
// 7. ПОДГОТОВКА БАЗЫ ДАННЫХ
// В контейнерном режиме EF Core применяет все отсутствующие миграции до того,
// как API начнёт принимать пользовательские запросы.
// -----------------------------------------------------------------------------

if (builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var migrationScope = app.Services.CreateAsyncScope();
    var db = migrationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// -----------------------------------------------------------------------------
// 8. HTTP PIPELINE
// Порядок важен: forwarded headers обрабатываются до аутентификации,
// затем проверяется cookie, права доступа и CSRF для изменяющих запросов.
// -----------------------------------------------------------------------------

app.UseForwardedHeaders();

// Явная маршрутизация задаёт понятный порядок обработки endpoint metadata,
// а затем выполняются проверка cookie, прав доступа и CSRF-токена.
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// -----------------------------------------------------------------------------
// 9. СЛУЖЕБНЫЕ ENDPOINTS
// CSRF endpoint доступен без входа, а health endpoint используется Docker
// для проверки подключения backend к PostgreSQL.
// -----------------------------------------------------------------------------

app.MapGet("/api/auth/csrf", (IAntiforgery antiforgery, HttpContext context) =>
{
    var tokens = antiforgery.GetAndStoreTokens(context);
    return Results.Ok(new { requestToken = tokens.RequestToken });
});

app.MapControllers();

app.MapGet("/api/health/db", async (ApplicationDbContext db) =>
{
    var canConnect = await db.Database.CanConnectAsync();
    return canConnect ? Results.Ok("DB OK") : Results.Problem("DB FAIL");
});

app.Run();

// -----------------------------------------------------------------------------
// 10. ВСПОМОГАТЕЛЬНЫЙ ВВОД ПАРОЛЯ
// В интерактивной консоли символы скрываются. При перенаправленном вводе
// используется обычное чтение строки, что позволяет запускать команду из Docker.
// -----------------------------------------------------------------------------

static string ReadPassword()
{
    if (Console.IsInputRedirected)
    {
        return Console.ReadLine() ?? string.Empty;
    }

    var password = new StringBuilder();

    while (true)
    {
        var key = Console.ReadKey(intercept: true);

        if (key.Key == ConsoleKey.Enter)
        {
            break;
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (password.Length > 0)
            {
                password.Length--;
                Console.Write("\b \b");
            }

            continue;
        }

        if (!char.IsControl(key.KeyChar))
        {
            password.Append(key.KeyChar);
            Console.Write('*');
        }
    }

    return password.ToString();
}

/// <summary>Точка входа API, доступная тестовой фабрике через WebApplicationFactory.</summary>
public partial class Program { }
