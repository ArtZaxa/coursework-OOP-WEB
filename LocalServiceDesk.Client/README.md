# Local Service Desk — frontend

Frontend приложения Local Service Desk на Angular 22.3.2. Структура оставлена простой: страницы находятся в `page`, общие оболочки — в `layout`, сервисы и повторно используемые элементы — в `shared`.

## Требования

- Node.js `22.22.3+`, `24.15.0+` или `26.0.0+`;
- npm;
- запущенный ASP.NET Core Web API из соседнего проекта `LocalServiceDesk.Api`.

Angular 22 использует TypeScript `6.0.x` и RxJS `7.x`. Версии библиотек указаны в `package.json`.

## Запуск

1. Запустить backend:

   ```powershell
   dotnet run --project .\LocalServiceDesk.Api\LocalServiceDesk.Api.csproj --launch-profile http
   ```

   API должен быть доступен по адресу `http://localhost:5287`.

2. Установить frontend-зависимости:

   ```powershell
   cd .\LocalServiceDesk.Client
   npm install
   ```

3. Запустить приложение:

   ```powershell
   npm start
   ```

4. Открыть `http://localhost:4200`.

`proxy.conf.json` перенаправляет `/api/**` на backend. Адрес API хранится в `src/environments/environment.ts` и `environment.development.ts`.

## Структура

```text
src/
├── app/
│   ├── page/                 Страницы приложения
│   │   ├── auth/             Вход и регистрация
│   │   ├── dashboard/        Главная панель
│   │   ├── groups/           Рабочие группы
│   │   ├── tickets/          Задачи
│   │   ├── invitations/      Приглашения
│   │   └── root/             Раздел Root Administrator
│   ├── layout/               Общие оболочки страниц
│   ├── shared/
│   │   ├── components/       Повторно используемые компоненты
│   │   ├── guards/           Проверка доступа к маршрутам
│   │   ├── interfaces/       Интерфейсы данных
│   │   ├── pipes/            Форматирование значений
│   │   ├── services/         Сервисы для работы с API
│   │   └── utils/            Вспомогательные функции
│   ├── app.routes.ts         Все маршруты
│   └── app.config.ts         Подключение Router и HttpClient
└── environments/             Адрес API для окружений
```

Каждая страница и layout имеют отдельные файлы `.ts`, `.html` и `.css`. Все маршруты описаны в `app.routes.ts` обычным массивом `Routes`.

## Сервисы

- `auth.service.ts` — регистрация, вход, выход и профиль пользователя;
- `http.service.ts` — общие HTTP-запросы и CSRF-токен;
- `groups.service.ts` — группы, участники и приглашения в группы;
- `tickets.service.ts` — задачи, статусы и комментарии;
- `invitations.service.ts` — входящие приглашения;
- `root.service.ts` — проверка регистраций;
- `dashboard.service.ts` — загрузка данных для главной панели;
- `notification.service.ts` — сообщения об успешных и ошибочных действиях.

Сервисы помечаются декоратором `@Service()` из `@angular/core`. Зависимости подключаются через `inject()`, без конструктора. HTTP-запросы выполняются через `HttpClient`. Компоненты получают результаты через `subscribe()` и сохраняют состояние в `signal()`. RxJS используется только для простых цепочек `pipe()` с `switchMap()` при последовательных запросах. `Subject`, `BehaviorSubject`, `forkJoin`, `toSignal` и сложные цепочки операторов не используются.

## Angular-функции в проекте

- `signal()` и `computed()` — состояние и вычисляемые значения внутри компонентов;
- `input()` и `output()` — передача данных и событий между родительским и дочерним компонентами;
- `FormGroup`, `FormControl`, `ReactiveFormsModule` — формы;
- `Validators` и небольшие собственные валидаторы — проверка введённых данных;
- `HttpClient` — HTTP-запросы к ASP.NET API;
- `@if` и `@for` — отображение условий и списков в HTML;
- `RouterLink`, `RouterOutlet` и `Routes` — переходы между страницами;
- `CanActivateChildFn` — проверка доступа ко всем вложенным маршрутам рабочей области.

Для standalone-компонентов зависимости шаблонов указываются в `imports` самого компонента. NgModule не используются.

## Авторизация и CSRF

- ASP.NET Core Identity хранит сессию в HttpOnly cookie.
- Angular не читает cookie авторизации и не сохраняет токен в `localStorage` или `sessionStorage`.
- Все запросы выполняются с `withCredentials: true`.
- Перед POST, PATCH и DELETE сервис запрашивает CSRF request-токен у `/api/auth/csrf` и передаёт его в заголовке `X-XSRF-TOKEN`.
- `userGuard` и `rootGuard` из `shared/guards/auth.guard.ts` проверяют сессию через GET `/api/auth/me`, сохраняют профиль активного пользователя и проверяют его системную роль до открытия маршрута. При отказе возвращают `UrlTree` с адресом входа или подходящей рабочей области.
- На frontend guard отвечает только за навигацию. Проверка прав на данные и операции выполняется на backend.

## Валидация

Вход проверяет обязательность email и пароля, формат email и длину пароля. Регистрация дополнительно проверяет имя, фамилию, email, длину пароля, наличие заглавной и строчной букв и цифры, а также совпадение подтверждения пароля. Backend повторно проверяет данные независимо от frontend.

## Сборка

```powershell
npm run build
```

Отдельные библиотеки для тестирования, линтинга и форматирования frontend-кода не подключены. Для проверки компиляции используется Angular CLI.
