# Local Service Desk

Локальная многопользовательская система управления рабочими группами и задачами. Backend построен на ASP.NET Core Web API и Entity Framework Core, данные хранятся в PostgreSQL. Frontend — Angular 22.3.2.

## 1. Структура проекта

```text
LocalServiceDesk/
├── LocalServiceDesk.Api/
│   ├── Controllers/       HTTP endpoints и проверка доступа
│   ├── Data/              EF Core context, сущности, статусы и bootstrap
│   ├── Migrations/        миграции PostgreSQL
│   ├── Program.cs         конфигурация API, Identity и cookie-аутентификации
│   └── appsettings*.json  общие настройки без паролей
├── LocalServiceDesk.Client/
│   ├── src/app/page/      страницы приложения
│   ├── src/app/layout/    пользовательская и Root-оболочки
│   ├── src/app/shared/    сервисы, интерфейсы, pipes и компоненты
│   └── src/environments/  адрес API для окружений
└── LocalServiceDesk.IntegrationTests/
```

### Frontend

Страницы находятся в `src/app/page`, общие оболочки — в `src/app/layout`. Компонент страницы хранится отдельными файлами `.ts`, `.html` и `.css`. Маршруты собраны в `app.routes.ts`.

Сервисы находятся в `src/app/shared/services`. Каждый сервис отвечает за один раздел: `auth.service.ts`, `http.service.ts`, `groups.service.ts`, `tickets.service.ts`, `invitations.service.ts`, `root.service.ts`, `dashboard.service.ts` и `notification.service.ts`. При увеличении раздела его файлы можно вынести в отдельную подпапку.

Frontend использует Angular 22.3.2 и декоратор `@Service()` для сервисов, `signal()` и `computed()` для состояния компонентов, Reactive Forms и Validators для форм, `HttpClient` для запросов. RxJS применяется в простых цепочках `pipe()` для последовательных HTTP-запросов; сложные Subjects, `forkJoin`, `toSignal` и наборы операторов не используются.

### Backend

Основная структура backend сохранена: контроллеры принимают HTTP-запросы, сущности и контекст данных находятся в `Data`, структура PostgreSQL управляется миграциями EF Core. Основные бизнес-сценарии не переносились в новый архитектурный слой.

## 2. Требования для запуска

- .NET SDK 10.x;
- PostgreSQL 18.x или совместимая поддерживаемая версия;
- Node.js 22.22.3+, 24.15.0+ или 26.0.0+;
- npm;
- `dotnet-ef` версии 10.x.

Установка инструмента EF Core:

```powershell
dotnet tool update --global dotnet-ef --version 10.0.13
```

Если инструмент ещё не установлен:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.13
```

## 3. Создание PostgreSQL и базы с нуля

### 3.1. Создание пользователя и базы

Откройте `psql` или Query Tool в pgAdmin под пользователем `postgres` и выполните:

```sql
CREATE ROLE local_service_desk_app
    WITH LOGIN PASSWORD 'CHANGE_THIS_PASSWORD';

CREATE DATABASE local_service_desk
    OWNER local_service_desk_app;

GRANT ALL PRIVILEGES ON DATABASE local_service_desk
    TO local_service_desk_app;
```

Затем подключитесь к созданной базе и задайте права на схему:

```sql
\c local_service_desk
GRANT ALL ON SCHEMA public TO local_service_desk_app;
```

Если роль уже существует, повторно создавать её не нужно. Для изменения пароля используется:

```sql
ALTER ROLE local_service_desk_app
    WITH PASSWORD 'CHANGE_THIS_PASSWORD';
```

Пароль в примере необходимо заменить на собственный. Не добавляйте его в Git и не записывайте в `appsettings.json`.

### 3.2. Настройка строки подключения

Для локальной разработки из каталога `LocalServiceDesk.Api` задайте строку подключения через User Secrets:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=local_service_desk;Username=local_service_desk_app;Password=CHANGE_THIS_PASSWORD"
```

Для серверного запуска можно использовать переменную окружения:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=local_service_desk;Username=local_service_desk_app;Password=CHANGE_THIS_PASSWORD"
```

Приложение подключается к PostgreSQL только через backend. Клиент Angular не получает строку подключения и не обращается к базе напрямую.

### 3.3. Создание таблиц через миграции

Из корня solution выполните:

```powershell
dotnet ef database update `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext
```

Команда применит все миграции, включая создание таблиц Identity, рабочих групп, членств, приглашений, задач, комментариев и истории.

## 4. Полное обнуление базы данных

<mark>Внимание: процедура удаляет все учётные записи, группы, задачи, комментарии, историю и другие данные выбранной базы.</mark>

Перед выполнением остановите backend и сделайте резервную копию, если данные могут понадобиться.

### Вариант A. Через EF Core

Из корня solution:

```powershell
dotnet ef database drop --force `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext
```

Затем создайте схему заново:

```powershell
dotnet ef database update `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext
```

### Вариант B. Через SQL

Подключитесь к служебной базе `postgres` под администратором PostgreSQL:

```sql
SELECT pg_terminate_backend(pid)
FROM pg_stat_activity
WHERE datname = 'local_service_desk'
  AND pid <> pg_backend_pid();

DROP DATABASE IF EXISTS local_service_desk;

CREATE DATABASE local_service_desk
    OWNER local_service_desk_app;
```

После этого снова примените миграции командой `dotnet ef database update` из пункта 3.3.

Обнуление самой базы не удаляет роль `local_service_desk_app`. Для обычного сброса проекта удалять роль не требуется.

## 5. Создание Root Administrator

Root создаётся локальной bootstrap-командой. Публичная форма регистрации не может назначить пользователю глобальную роль Root Administrator.

Из корня solution выполните:

```powershell
dotnet run `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --launch-profile http `
  -- bootstrap-root
```

Команда запросит:

1. Email;
2. пароль;
3. повтор пароля.

При вводе пароль не отображается. Проверка сложности выполняется средствами ASP.NET Core Identity: не менее 8 символов, заглавная и строчная буквы и хотя бы одна цифра. В базе хранится только хэш пароля.

### Создание нескольких Root

Для каждого нового системного администратора повторно запустите ту же команду и укажите другой свободный Email. Количество Root-учётных записей не ограничено. Уникальность Email сохраняется для всех пользователей.

Все Root имеют глобальные полномочия по управлению допуском аккаунтов, но не становятся администраторами рабочих групп автоматически и не получают членство в группах. Для обычной работы с задачами используется отдельная пользовательская учётная запись.

### Обновление существующей базы

В исходной схеме был частичный уникальный индекс `IX_ApplicationUser_RootOnly`, который разрешал только одну запись Root. Новая миграция `20261208090000_AllowMultipleRootUsers` удаляет это ограничение.

Для уже работающей базы, в которой предыдущие миграции применены, достаточно выполнить:

```powershell
dotnet ef database update `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext
```

Существующие пользователи и данные сохраняются. Пересоздавать базу для включения нескольких Root не требуется.

Откат этой миграции возвращает ограничение на единственную Root-запись. Если в базе уже создано несколько Root, сначала необходимо оставить одну такую запись, иначе создание уникального индекса завершится ошибкой.

## 6. Добавление и применение новых миграций

### 6.1. Создание миграции

После изменения сущностей или конфигурации `ApplicationDbContext` из корня solution выполните:

```powershell
dotnet ef migrations add MigrationName `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext
```

Вместо `MigrationName` укажите короткое имя изменения, например `AddTicketDueDate`.

EF Core создаст три связанных элемента:

- файл миграции с методами `Up` и `Down`;
- файл описания модели миграции `.Designer.cs`;
- обновлённый `ApplicationDbContextModelSnapshot.cs`.

Все три файла необходимо сохранить в Git вместе с изменениями сущностей.

### 6.2. Применение миграции к настроенному PostgreSQL

В текущей версии backend добавлена миграция `20261216120000_AddAccountModerationAndTicketDueDate`. Она создаёт таблицу `AccountModerationHistories` для аудита решений Root и добавляет необязательное поле `DueAt` в `Tickets`. Существующие задачи сохраняются, для них `DueAt` будет равен `NULL`.

Перед обновлением действующей базы рекомендуется сделать резервную копию. Затем выполните:

```powershell
dotnet ef migrations list `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext


dotnet ef database update `
  --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --startup-project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj `
  --context ApplicationDbContext
```

EF Core сравнивает применённые миграции с таблицей `__EFMigrationsHistory` и выполняет только отсутствующие миграции. Повторный запуск `database update` не пересоздаёт уже существующие таблицы.

Если PostgreSQL был заполнен вручную и таблица `__EFMigrationsHistory` отсутствует либо не соответствует фактической схеме, автоматическое применение начальных миграций может завершиться ошибкой. В такой ситуации сначала нужно сопоставить существующую схему с миграциями и выполнить отдельную процедуру baseline; нельзя просто удалять таблицу истории или отмечать миграции применёнными без проверки.

## 7. Запуск приложения

### Backend

Из корня solution:

```powershell
dotnet run --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj --launch-profile http
```

API будет доступен по адресу `http://localhost:5287`.

### Frontend

В отдельном терминале:

```powershell
cd .\LocalServiceDesk.Client
npm install
npm start
```

Angular будет доступен по адресу `http://localhost:4200`. Файл `proxy.conf.json` перенаправляет `/api/**` на backend.

## 8. Авторизация и защита запросов

- Backend использует ASP.NET Core Identity cookie-аутентификацию. Это cookie-сессия Identity, а не JWT, который хранится в `localStorage`.
- Cookie `LocalServiceDesk.Auth` имеет флаги `HttpOnly` и `SameSite=Lax`. В текущем HTTP-развёртывании `Secure` отключён, поэтому не передавайте реальные учётные данные через недоверенные сети.
- Angular не читает cookie авторизации и не хранит секрет сессии в `localStorage` или `sessionStorage`.
- Перед изменяющими запросами frontend получает CSRF request-токен через `GET /api/auth/csrf` и отправляет его в заголовке `X-XSRF-TOKEN`.
- Backend проверяет CSRF-токен через `AutoValidateAntiforgeryTokenAttribute` для изменяющих запросов.
- Все проверки глобальных и групповых полномочий выполняются на backend. Доступ к API и полномочия проверяются backend; интерфейс использует простую проверку профиля в layout.

## 9. Проверки

Интеграционные тесты находятся в `LocalServiceDesk.IntegrationTests` и выполняются на настоящем PostgreSQL, а не на EF Core InMemory. Для них предусмотрены отдельный контейнер, база `local_service_desk_test` и пользователь `local_service_desk_test_app`. Основная база приложения в тестах не используется.

Рекомендуемый запуск через Docker:

```bash
docker compose --profile test build test-db test-runner
docker compose --profile test run --rm test-runner
```

Test Runner дождётся готовности `test-db`, применит миграции в собственной схеме для каждого тестового класса и запустит xUnit. После завершения теста схема этого класса удаляется. Сам контейнер и volume тестовой PostgreSQL остаются для следующего запуска.

Если тесты запускаются непосредственно из Linux, сначала поднимите test database:

```bash
docker compose up -d test-db
set -a
source .env
set +a
ConnectionStrings__TestConnection="Host=127.0.0.1;Port=${TEST_POSTGRES_PORT};Database=${TEST_POSTGRES_DB};Username=${TEST_DB_USER};Password=${TEST_DB_PASSWORD}" \
  dotnet test ./LocalServiceDesk.IntegrationTests/LocalServiceDesk.IntegrationTests.csproj
```

В этом случае переменная подключения должна указывать именно на test database. Если она не задана, фабрика завершит тесты с понятной ошибкой, а не переключится на основную БД.

Frontend:

```powershell
cd .\LocalServiceDesk.Client
npm run build
```

Для frontend не подключены отдельные библиотеки для тестирования и проверки стиля кода. Сборка выполняется средствами Angular CLI.

## 10. Backend API и реализованные сценарии

Backend сохраняет исходный стиль ASP.NET Core: контроллеры находятся в `Controllers`, сущности и `ApplicationDbContext` — в `Data`, изменения PostgreSQL оформляются миграциями EF Core. Дополнительные библиотеки для CQRS, маппинга или репозиториев не используются.

### 10.1. Авторизация

| Метод | Endpoint | Назначение |
|---|---|---|
| GET | `/api/auth/csrf` | Получение CSRF request-токена |
| GET | `/api/auth/registration-status` | Состояние публичной регистрации |
| POST | `/api/auth/register` | Создание заявки со статусом PendingVerification |
| POST | `/api/auth/login` | Вход и выдача HttpOnly cookie |
| POST | `/api/auth/logout` | Завершение cookie-сессии |
| GET | `/api/auth/me` | Профиль текущего пользователя |

Авторизация выполняется через ASP.NET Core Identity cookie. Идентификатор пользователя берётся из проверенной cookie, а актуальная запись аккаунта загружается через `UserManager`. При каждом защищённом запросе backend проверяет статус аккаунта и `SecurityStamp`. После блокировки или отзыва сессии старые cookie перестают приниматься.

### 10.2. Рабочие группы и приглашения

| Метод | Endpoint | Назначение |
|---|---|---|
| GET | `/api/groups` | Активные группы текущего пользователя |
| POST | `/api/groups` | Создание группы с первым администратором |
| GET | `/api/groups/{groupId}` | Получение сведений о группе |
| PUT | `/api/groups/{groupId}` | Изменение названия и описания |
| GET | `/api/groups/{groupId}/members` | Состав группы для администратора |
| GET | `/api/groups/{groupId}/directory` | Локальный справочник доступных пользователей |
| POST | `/api/groups/{groupId}/members/{userId}/promote` | Повышение до администратора |
| POST | `/api/groups/{groupId}/members/{userId}/demote` | Понижение до участника |
| DELETE | `/api/groups/{groupId}/members/{userId}` | Мягкое удаление членства |
| POST | `/api/groups/{groupId}/invitations` | Отправка приглашения |
| GET | `/api/groups/{groupId}/invitations` | Исходящие приглашения группы |
| DELETE | `/api/groups/{groupId}/invitations/{invitationId}` | Отзыв приглашения |
| GET | `/api/invitations` | Входящие приглашения пользователя |
| POST | `/api/invitations/{invitationId}/accept` | Принятие приглашения |
| POST | `/api/invitations/{invitationId}/decline` | Отклонение приглашения |

Проверка роли администратора выполняется на backend для каждой административной операции. Операции, способные оставить группу без администратора, выполняются в транзакции с уровнем изоляции Serializable.

### 10.3. Задачи и Dashboard

| Метод | Endpoint | Назначение |
|---|---|---|
| GET | `/api/tickets` | Список задач с фильтрами |
| GET | `/api/tickets/group/{groupId}` | Задачи группы для Kanban-доски |
| POST | `/api/tickets` | Создание задачи |
| GET | `/api/tickets/{id}` | Карточка задачи, комментарии и история |
| PATCH | `/api/tickets/{id}/claim` | Назначение свободной задачи себе |
| PATCH | `/api/tickets/{id}/status` | Изменение статуса |
| PATCH | `/api/tickets/{id}/priority` | Изменение приоритета |
| POST | `/api/tickets/{id}/comments` | Добавление комментария |
| GET | `/api/tickets/{id}/history` | История задачи |
| GET | `/api/dashboard/summary` | Сводка по доступным группам |
| GET | `/api/dashboard/my-tasks` | Задачи текущего пользователя |
| GET | `/api/dashboard/recent-activity` | Последние изменения в доступных группах |

Все выборки задач сначала ограничиваются активными членствами текущего пользователя. Root не получает доступ к рабочим задачам только за счёт своей глобальной роли.

### 10.4. Root API

| Метод | Endpoint | Назначение |
|---|---|---|
| GET | `/api/root/registrations` | Очередь ожидающих проверки |
| POST | `/api/root/registrations/{userId}/approve` | Одобрение регистрации |
| POST | `/api/root/registrations/{userId}/reject` | Отклонение регистрации |
| POST | `/api/root/registrations/{userId}/reopen` | Возврат отклонённой заявки на проверку |
| GET | `/api/root/users` | Справочник аккаунтов с поиском и пагинацией |
| PATCH | `/api/root/users/{userId}/block` | Глобальная блокировка |
| PATCH | `/api/root/users/{userId}/unblock` | Глобальная разблокировка |
| GET | `/api/root/settings` | Получение глобальных настроек |
| PUT | `/api/root/settings/registration` | Изменение публичной регистрации |
| GET | `/api/root/users/{userId}/moderation-history` | История решений по аккаунту |

Каждое решение Root записывается в `AccountModerationHistories`: целевой аккаунт, Root, действие, предыдущий и новый статус, причина и дата. Несколько Root-аккаунтов поддерживаются; публичная регистрация не позволяет назначить системную роль.

### 10.5. HTTP-авторизация и CSRF

Авторизационная cookie имеет флаг `HttpOnly`. Для изменяющих запросов используется request-токен CSRF в заголовке `X-XSRF-TOKEN`. Флаг `Secure` отключён для выбранного HTTP-развёртывания. Это не шифрует сетевой трафик: на публичном сервере пароль и cookie могут быть перехвачены. HTTP-режим следует использовать только для тестирования в доверенной сети или через защищённый VPN/туннель.

## 11. Запуск через Docker Compose

Для проекта подготовлены два способа развёртывания на одной Docker-конфигурации:

- **LAN** — проверка с другого устройства в той же локальной сети по HTTP;
- **Remote** — удалённый сервер со статическим публичным IP по HTTP.

В Docker Compose предусмотрены отдельные контейнеры основной PostgreSQL, тестовой PostgreSQL, pgAdmin 4, API, Nginx и запуска интеграционных тестов.

```text
Пользователь приложения
        |
        v
Nginx (Angular + proxy /api) ---> ASP.NET Core API ---> main PostgreSQL

Linux browser ---> pgAdmin 4 ---> main PostgreSQL
                         |
                         +------> test PostgreSQL

Test Runner --------------------> только test PostgreSQL
```

API применяет EF Core migrations к основной БД при запуске. Test Runner использует отдельную PostgreSQL с собственной ролью и схемами, а сетевое подключение к основной БД для него не настроено. pgAdmin и оба PostgreSQL-порта привязаны к `127.0.0.1`: они доступны локально на Linux, но не открываются напрямую в LAN или Интернет. Данные обеих БД, pgAdmin и ключи ASP.NET Data Protection хранятся в отдельных Docker volumes.

### 11.1. Требования

- Docker Engine или Docker Desktop;
- Docker Compose v2 (`docker compose`);
- для удалённого HTTP-сценария TLS-сертификат не требуется.

### 11.2. Подготовка секретов

В корне проекта создайте `.env`:

**Windows PowerShell:**

```powershell
Copy-Item .env.example .env

function New-Secret {
    $bytes = New-Object byte[] 32
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $generator.GetBytes($bytes)
    $generator.Dispose()
    return [System.BitConverter]::ToString($bytes).Replace('-', '').ToLower()
}

$content = Get-Content .env -Raw
$placeholders = @(
    'REPLACE_WITH_MAIN_POSTGRES_ADMIN_PASSWORD',
    'REPLACE_WITH_MAIN_APP_PASSWORD',
    'REPLACE_WITH_TEST_POSTGRES_ADMIN_PASSWORD',
    'REPLACE_WITH_TEST_APP_PASSWORD',
    'REPLACE_WITH_PGADMIN_PASSWORD'
)
foreach ($placeholder in $placeholders) {
    $content = $content.Replace($placeholder, (New-Secret))
}
Set-Content .env -Value $content -Encoding ASCII -NoNewline
```

**Linux:**

```bash
cp .env.example .env
for key in \
  POSTGRES_ADMIN_PASSWORD APP_DB_PASSWORD \
  TEST_POSTGRES_ADMIN_PASSWORD TEST_DB_PASSWORD \
  PGADMIN_DEFAULT_PASSWORD; do
  value="$(openssl rand -hex 32)"
  sed -i "s|^${key}=.*|${key}=${value}|" .env
done
chmod 600 .env
```

В `.env` используются отдельные роли и пароли:

- `postgres` — административная роль основной PostgreSQL, используется только при первоначальной инициализации;
- `local_service_desk_app` — ограниченная роль приложения для основной базы `local_service_desk`;
- отдельный `postgres` внутри контейнера тестовой PostgreSQL — административная роль только тестового экземпляра;
- `local_service_desk_test_app` — роль тестов и владелец тестовой базы `local_service_desk_test`;
- `PGADMIN_DEFAULT_EMAIL` и `PGADMIN_DEFAULT_PASSWORD` — учётные данные входа в веб-интерфейс pgAdmin.

Порты по умолчанию: `5050` — pgAdmin, `5433` — основная PostgreSQL, `5434` — тестовая PostgreSQL. Все три порта привязаны к `127.0.0.1` и не доступны напрямую с других устройств.

Не публикуйте `.env` и пароли. Не заменяйте пароли PostgreSQL после первого запуска без отдельного изменения паролей ролей: init-скрипт выполняется только при создании пустого Docker volume.

### 11.3. Вариант A — проверка на ноутбуке в локальной сети

Этот режим предназначен для тестирования в одной доверенной домашней или учебной сети. Трафик идёт по HTTP, поэтому не используйте его для доступа через Интернет или недоверенную Wi-Fi-сеть.

Из корня проекта выполните:

```powershell
docker compose -f compose.yaml -f compose.lan.yaml up -d --build
```

При первом запуске Docker:

1. скачает базовые образы;
2. создаст основную PostgreSQL и отдельную роль приложения;
3. создаст отдельную тестовую PostgreSQL и пользователя для интеграционных тестов;
4. запустит pgAdmin 4 и зарегистрирует в нём оба подключения;
5. дождётся готовности основной БД, соберёт и запустит ASP.NET Core API;
6. автоматически применит все EF Core migrations;
7. соберёт Angular и запустит Nginx.

Проверьте состояние контейнеров:

```powershell
docker compose -f compose.yaml -f compose.lan.yaml ps
```

Посмотреть логи:

```powershell
docker compose -f compose.yaml -f compose.lan.yaml logs -f api
```

Создайте первого Root Administrator после успешного запуска API:

```powershell
docker compose -f compose.yaml -f compose.lan.yaml run --rm api bootstrap-root
```

Команда запросит Email, пароль и подтверждение пароля. Для каждого следующего Root запустите её повторно с другим свободным Email.

#### Подключение к PostgreSQL через pgAdmin 4

После запуска откройте на Linux:

```text
http://localhost:5050
```

Войдите под `PGADMIN_DEFAULT_EMAIL` и `PGADMIN_DEFAULT_PASSWORD` из `.env`. При первой инициализации volume `pgadmin_data` два сервера PostgreSQL импортируются автоматически из `deploy/pgadmin/servers.json`:

- `Local Service Desk — main` — основная база, пользователь `local_service_desk_app`; пароль для подключения — `APP_DB_PASSWORD` из `.env`;
- `Local Service Desk — tests` — тестовая база, пользователь `local_service_desk_test_app`; пароль — `TEST_DB_PASSWORD` из `.env`.

При первом подключении pgAdmin попросит пароль соответствующей роли PostgreSQL. Внутри Docker-сети используются имена `db` и `test-db`, поэтому менять Host/Port в преднастроенных серверах не нужно. Пароли в JSON не записываются. Если изменить имена баз или пользователей в `.env`, обновите соответствующие значения в `deploy/pgadmin/servers.json`. После первого запуска pgAdmin сохраняет импортированные подключения в своём volume.

Если используется pgAdmin, установленный непосредственно в Linux, а не контейнерный, добавьте серверы с такими параметрами:

| Поле | Основная БД | Тестовая БД |
|---|---|---|
| Host | `127.0.0.1` | `127.0.0.1` |
| Port | `5433` | `5434` |
| Maintenance database | `local_service_desk` | `local_service_desk_test` |
| Username | `local_service_desk_app` | `local_service_desk_test_app` |

#### Подключение с ноутбука

1. На основном ПК выполните `ipconfig`.
2. Найдите IPv4-адрес сетевого адаптера, через который ПК подключён к роутеру, например `192.168.1.25`.
3. На ноутбуке, подключённом к той же локальной сети, откройте `http://192.168.1.25:8080`.
4. Если страница не открывается, проверьте профиль сети Windows и разрешите входящие TCP-подключения к порту `8080` в брандмауэре.

Правило брандмауэра Windows (PowerShell от имени администратора):

```powershell
New-NetFirewallRule `
  -DisplayName "Local Service Desk LAN" `
  -Direction Inbound `
  -Protocol TCP `
  -LocalPort 8080 `
  -Action Allow
```

Если на роутере включена изоляция клиентов Wi-Fi (AP/client isolation) или ноутбук находится в гостевой сети, устройства могут не видеть друг друга. В таком случае подключите их к одной обычной локальной сети.

В проекте используется `CookieSecurePolicy.None`, поскольку приложение развёртывается по HTTP. Cookie остаётся `HttpOnly`, а изменяющие запросы продолжают проходить CSRF-проверку, но сама cookie не шифруется при передаче по сети.

### 11.4. Вариант B — удалённый сервер со статическим IP (HTTP)

На сервере должны быть установлены Docker Engine и Compose v2. Скопируйте на сервер весь проект и создайте `.env` по пункту 11.2.

Для удалённого HTTP-режима TLS-сертификат не требуется. Конфигурация Nginx принимает запросы на порту `80` и проксирует `/api` во внутренний контейнер ASP.NET Core.

Откройте входящий TCP-порт `80` в firewall сервера. Например, для UFW:

```bash
sudo ufw allow OpenSSH
sudo ufw allow 80/tcp
sudo ufw enable
```

Если сервер находится за NAT, настройте перенаправление TCP-порта `80` на сервер в роутере. Не открывайте наружу `5432` (PostgreSQL) и `8080` (API).

Запустите из корня проекта:

```bash
docker compose -f compose.yaml -f compose.remote.yaml up -d --build
```

Создайте Root Administrator:

```bash
docker compose -f compose.yaml -f compose.remote.yaml run --rm api bootstrap-root
```

После запуска приложение доступно по адресу:

```text
http://<STATIC_PUBLIC_IP>
```

В этой конфигурации используются обычные HTTP и cookie без флага `Secure`. `HttpOnly` и CSRF-защита остаются включёнными. Однако HTTP не шифрует трафик: не используйте такую конфигурацию для передачи реальных паролей и сессий через недоверенные сети или публичный Интернет. Для удалённого тестирования предпочтительно ограничить доступ firewall по IP или использовать VPN/SSH-туннель.

pgAdmin и PostgreSQL опубликованы только на loopback-интерфейсе сервера. Чтобы открыть pgAdmin на своём Linux-компьютере, не публикуя порт в Интернет, создайте SSH-туннель:

```bash
ssh -L 5050:127.0.0.1:5050 USER@STATIC_PUBLIC_IP
```

После этого откройте `http://localhost:5050` в локальном браузере.

### 11.5. Управление контейнерами

Команды для локальной сети:

```powershell
# Остановить контейнеры, сохранив БД и ключи

docker compose -f compose.yaml -f compose.lan.yaml down

# Запустить снова

docker compose -f compose.yaml -f compose.lan.yaml up -d

# Пересобрать frontend и backend после изменения исходников

docker compose -f compose.yaml -f compose.lan.yaml up -d --build

# Посмотреть логи всех сервисов

docker compose -f compose.yaml -f compose.lan.yaml logs -f
```

Для удалённого варианта замените `compose.lan.yaml` на `compose.remote.yaml`.

Обычная команда `down` не удаляет данные. Полный сброс приложения, включая БД и ключи cookie, выполняется только командой:

```powershell
docker compose -f compose.yaml -f compose.lan.yaml down -v
```

Для удалённого варианта используйте `compose.remote.yaml`. Ключ `-v` удаляет все Docker volumes: основную и тестовую базы, сохранённые серверы и настройки pgAdmin, а также ключи Data Protection. Все реальные пользователи, группы и задачи будут потеряны. После такого сброса приложение создаст схему заново, и Root нужно будет создать повторно.

### 11.6. Резервная копия PostgreSQL

Создать резервную копию базы:

```bash
docker compose -f compose.yaml -f compose.remote.yaml exec -T db \
  pg_dump -U postgres -d local_service_desk -Fc > local-service-desk.dump
```

Восстановление выполняется в уже созданную базу после остановки API:

```bash
docker compose -f compose.yaml -f compose.remote.yaml stop api
cat local-service-desk.dump | docker compose -f compose.yaml -f compose.remote.yaml exec -T db \
  pg_restore -U postgres -d local_service_desk --clean --if-exists

docker compose -f compose.yaml -f compose.remote.yaml start api
```

Перед восстановлением убедитесь, что резервная копия соответствует версии схемы приложения. Файл дампа также содержит данные и должен храниться в защищённом месте.

### 11.7. Миграции при Docker-развёртывании

При запуске контейнера API параметр `Database__ApplyMigrationsOnStartup=true` заставляет EF Core выполнить `Database.MigrateAsync()` до начала обработки запросов. Поэтому при штатном обновлении приложения новые миграции применяются автоматически:

```bash
docker compose -f compose.yaml -f compose.remote.yaml up -d --build
```

Создание новой миграции по-прежнему выполняется в среде разработки командой `dotnet ef migrations add ...` из раздела 6. После добавления файлов миграции в проект пересоберите API-контейнер. Для production перед обновлением схемы рекомендуется сделать резервную копию БД.

### 11.8. Сетевые и эксплуатационные замечания

- Frontend и API работают на одном origin через Nginx, поэтому отдельная настройка CORS не требуется.
- Основная PostgreSQL и тестовая PostgreSQL опубликованы на хосте только через `127.0.0.1:5433` и `127.0.0.1:5434`. pgAdmin доступен через `127.0.0.1:5050`; ни один из этих портов не открывается напрямую в LAN или Интернет.
- Test Runner подключён только к `test-network`; у него нет сетевого доступа к основной PostgreSQL. Для каждой тестовой фабрики создаётся отдельная схема PostgreSQL, которая удаляется после завершения тестов.
- Пароли находятся в `.env`, который исключён из Git. Используйте разные случайные пароли для всех административных и прикладных ролей двух экземпляров PostgreSQL и для входа в pgAdmin.
- Основная БД, тестовая БД, данные pgAdmin и ключи ASP.NET Data Protection хранятся в отдельных именованных Docker volumes. Не удаляйте их при обычном обновлении.
- LAN- и Remote-варианты используют HTTP по требованию текущей конфигурации. Публичный HTTP не защищает пароли и cookie-сессии; для реальной эксплуатации ограничьте доступ VPN или сетевыми правилами.
- В Compose используется подсеть `172.30.0.0/24`, а Nginx имеет фиксированный адрес `172.30.0.10`, которому backend доверяет при обработке forwarded-заголовков. Если эта подсеть уже используется в инфраструктуре, поменяйте её в `compose.yaml` и одновременно измените `ReverseProxy__KnownProxy` и адрес Nginx.
