# Middle C# — Events & Bookings API

Учебный проект: REST API для управления событиями и бронированиями на ASP.NET Core (.NET 10). Второй спринт добавил фильтрацию и пагинацию событий, глобальную обработку ошибок и юнит-тесты. Третий спринт добавил бронирования с фоновой обработкой заявок. Четвёртый спринт добавил ограничение мест на событии, защиту от овербукинга и параллельную обработку броней. Пятый спринт заменил хранение данных в памяти на PostgreSQL через Entity Framework Core. Шестой спринт перевёл схему базы данных на миграции EF Core, выделил репозитории и добавил интеграционные тесты с PostgreSQL в Testcontainers. Седьмой спринт разбил решение на четыре слоя по принципам чистой архитектуры: Domain, Application, Infrastructure и Presentation. Восьмой спринт добавил пользователей, роли, JWT-аутентификацию, владельцев броней и доменные правила отмены и лимита активных броней; первый администратор создаётся сидингом из конфигурации или регистрацией с явной ролью `Admin` (учебное упрощение), пароли хранятся PBKDF2-хешем.

## Требования

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) или Docker Engine с Compose
- Git

## Запуск

```bash
git clone https://github.com/code-begemot/middle-csharp.git
cd middle-csharp
docker compose up -d
dotnet run --project src/MiddleCsharp.Presentation
```

Для локального запуска секрет JWT уже задан в `appsettings.Development.json`; оба профиля в `launchSettings.json` работают в окружении `Development`, поэтому `dotnet run` не требует дополнительной настройки. В продакшене задайте собственный секрет через переменную окружения `Jwt__Secret` или хранилище секретов: приложение проверяет его при старте и без него не запускается. Пароль администратора (`AdminSeed:Password`) опционален — без него API запускается, но первый администратор не создаётся; подробности в разделе «Настройка».

Перед запуском приложения PostgreSQL должен быть готов принимать подключения. `docker compose up -d` поднимает контейнер `middle-csharp-postgres` с healthcheck; проверить состояние можно командой:

```bash
docker compose ps
```

Строка подключения по умолчанию находится в `src/MiddleCsharp.Presentation/appsettings.json`:

```json
"ConnectionStrings": {
  "DefaultConnection": "Host=localhost;Port=5432;Database=eventapi;Username=postgres;Password=postgres"
}
```

Для другого окружения строку можно переопределить переменной окружения `ConnectionStrings__DefaultConnection` или через user secrets. Локальные логин и пароль `postgres/postgres` предназначены только для учебного запуска.

Контейнер PostgreSQL создаёт базу `eventapi`, а при первом запуске приложение применяет к ней миграции EF Core. Схема управляется миграциями, а не `EnsureCreated()`. Если база была создана в пятом спринте через `EnsureCreated()`, её нужно один раз пересоздать — иначе `Migrate()` не найдёт историю миграций:

```bash
docker compose down -v
docker compose up -d
```

Проверить применённые миграции можно по таблице `__EFMigrationsHistory`:

```bash
docker compose exec postgres psql -U postgres -d eventapi -c 'TABLE "__EFMigrationsHistory";'
```

Команды для работы с миграциями:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/MiddleCsharp.Infrastructure
dotnet ef database update --project src/MiddleCsharp.Infrastructure
```

`dotnet tool restore` нужен один раз после клонирования: версия `dotnet-ef` зафиксирована в `.config/dotnet-tools.json`. Миграции и `IDesignTimeDbContextFactory<AppDbContext>` лежат в `MiddleCsharp.Infrastructure`, поэтому `--startup-project` не нужен: инструменты создают контекст через фабрику. Строку подключения фабрика берёт из переменной `ConnectionStrings__DefaultConnection`, иначе использует локальную по умолчанию. Обычно `dotnet ef database update` вручную не требуется — приложение применяет миграции при старте.

По умолчанию запускается http-профиль, приложение слушает:

- API: `http://localhost:5027`
- Swagger UI: `http://localhost:5027/swagger`

Опционально можно запустить https-профиль:

```bash
dotnet run --project src/MiddleCsharp.Presentation --launch-profile https
```

Тогда приложение также слушает `https://localhost:7054`. При первом запуске https-профиля может понадобиться доверить dev-сертификат:

```bash
dotnet dev-certs https --trust
```

Точные адреса всегда печатаются в консоли при запуске (`Now listening on: ...`).

Редирект на https управляется настройкой `HttpsRedirection:Enabled` (по умолчанию `true`). В http-профиле она выключена переменной окружения `HttpsRedirection__Enabled=false`: https-адреса нет, поэтому middleware не подключается и в лог не попадает предупреждение `Failed to determine the https port for redirect`. В https-профиле редирект включён и перенаправляет `http://localhost:5027` на `https://localhost:7054`.

## Сборка и тесты

```bash
dotnet build          # собирает решение целиком (API + тесты)
dotnet test           # запускает юнит- и интеграционные тесты
```

Юнит-тесты используют EF Core InMemory и не требуют Docker. Интеграционные тесты поднимают PostgreSQL в Testcontainers, поэтому для команды `dotnet test` Docker должен быть запущен. Только быстрые тесты можно запустить отдельно:

```bash
dotnet test tests/MiddleCsharp.Tests/MiddleCsharp.Tests.csproj
dotnet test tests/MiddleCsharp.Presentation.Tests/MiddleCsharp.Presentation.Tests.csproj
```

## Слои приложения

Решение разбито на четыре сборки; зависимости направлены только «внутрь» и проверяются компилятором через `ProjectReference`:

| Слой | Назначение | Зависит от |
|---|---|---|
| `MiddleCsharp.Domain` | доменные сущности `Event`/`Booking`/`User`, перечисления `BookingStatus`/`UserRole`, `EventConstraints`, `UserConstraints`, доменные исключения | ни от чего |
| `MiddleCsharp.Application` | use cases (`EventService`, `BookingService`, `UserService`), команды (`CreateEventCommand`, `UpdateEventCommand`), порты (`IEventRepository`, `IBookingRepository`, `IUserRepository`, `IUnitOfWork`, `ISeatReservationLock`, `IPasswordHasher`, `ITokenGenerator`), DTO, настройки, фоновая обработка | только `Domain` |
| `MiddleCsharp.Infrastructure` | адаптеры портов: `AppDbContext`, конфигурации Fluent API, репозитории, `UnitOfWork`, `Pbkdf2PasswordHasher`, `JwtTokenGenerator`, миграции, design-time фабрика | `Application`, `Domain` |
| `MiddleCsharp.Presentation` | контроллеры, HTTP-маппинг (`GetEventsQuery`), JWT-аутентификация и claims, middleware ошибок, фильтр Problem Details, composition root | `Application`, `Domain`, `Infrastructure` |

Правила направления зависимостей:

- `Application` не ссылается на `Infrastructure`: бизнес-логика знает только интерфейсы портов. Обратная ссылка дала бы цикл проектов, поэтому нарушение ловится на сборке.
- `Domain` не содержит ни одного пакета и не импортирует ASP.NET Core, EF Core, логирование и JSON-атрибуты. Проверяется пустым списком `PackageReference` в `MiddleCsharp.Domain.csproj`.
- Порты объявлены в `MiddleCsharp.Application/Abstractions/Persistence`, реализации — в `MiddleCsharp.Infrastructure/Persistence`. Лок резервирования мест — порт `ISeatReservationLock` в `Application/Concurrency`, реализация регистрируется в DI как singleton.
- `IEventService` не выпускает доменный агрегат: чтение возвращает `EventResponse` и `PaginatedResult<EventResponse>`, запись принимает `CreateEventCommand`/`UpdateEventCommand`. Presentation не видит `Domain.Entities` и не может обойти правила сущности.
- `Presentation` ссылается на `Domain` явно: middleware маппит доменные исключения (`EventNotFoundException`, `NoAvailableSeatsException` и другие). Это единственная причина, по которой слой знает домен; на `Domain.Entities` Presentation не завязан.
- Регистрация зависимостей — в `Program.cs`: `AddApplicationServices(builder.Configuration)` и `AddInfrastructureServices(builder.Configuration)`, миграции применяет `await app.Services.MigrateDatabaseAsync()`. Presentation не создаёт `AppDbContext` и не знает его тип.
- `BookingStatus` сериализуется строкой через глобальный `JsonStringEnumConverter`, настроенный в Presentation, а не атрибутом на доменном перечислении.

## API

Ресурсы: `/events`, `/bookings` и `/auth`.

| Метод | Путь | Описание | Доступ | Успех | Ошибки |
|---|---|---|---|---|---|
| POST | `/auth/register` | Зарегистрировать пользователя | без токена | `204 No Content` | `400`, `500` |
| POST | `/auth/login` | Получить JWT по логину и паролю | без токена | `200 OK` | `400`, `500` |
| GET | `/events` | Список событий с фильтрацией и пагинацией | без токена | `200 OK` | `400`, `500` |
| GET | `/events/{id}` | Событие по id | без токена | `200 OK` | `404`, `500` |
| POST | `/events` | Создать событие | `Admin` | `201 Created` | `400`, `401`, `403`, `413`, `500` |
| PUT | `/events/{id}` | Обновить событие целиком | `Admin` | `204 No Content` | `400`, `401`, `403`, `404`, `413`, `500` |
| DELETE | `/events/{id}` | Удалить событие | `Admin` | `204 No Content` | `401`, `403`, `404`, `500` |
| POST | `/events/{id}/book` | Создать бронь на событие | аутентификация | `202 Accepted` | `400`, `401`, `404`, `409`, `500` |
| GET | `/bookings/{id}` | Текущий статус брони | владелец или `Admin` | `200 OK` | `401`, `403`, `404`, `500` |
| DELETE | `/bookings/{id}` | Отменить бронь | владелец или `Admin` | `204 No Content` | `401`, `403`, `404`, `409`, `500` |

Для неподдерживаемого HTTP-метода (например, `PATCH /events`) возвращается `405 Method Not Allowed`.

## Аутентификация, роли и JWT

В системе две роли:

| Роль | Возможности |
|---|---|
| `User` | бронировать события, смотреть и отменять только свои брони |
| `Admin` | всё, что может `User`, плюс создание, редактирование и удаление событий и отмена любых броней |

Роль в теле регистрации необязательна: без поля `role` создаётся `User`, со значением `Admin` — администратор. Возможность передать `Admin` через регистрацию оставлена для удобства тестирования; в реальном проекте такое самоповышение должно быть запрещено. Первый администратор также может создаваться при старте из конфигурации `AdminSeed` (см. раздел «Настройка»); логин существующего пользователя сидинг не повышает и не перезаписывает.

### Регистрация `POST /auth/register`

```bash
curl -X POST http://localhost:5027/auth/register \
  -H "Content-Type: application/json" \
  -d '{
    "login": "alice",
    "password": "secret123"
  }'
```

Успех — `204 No Content`. Поле `role` необязательно: без него создаётся `User`, значение `Admin` создаёт администратора (учебное упрощение для тестирования). Логин должен быть от 3 до 50 символов, уникален и приводится к нижнему регистру с обрезкой пробелов, поэтому `Alice`, `alicE` и `ALICE` — один и тот же логин; вход регистр не различает. Пароль — от 6 до 100 символов. В базе хранится только хеш PBKDF2-HMAC-SHA256 (100 000 итераций, соль на пользователя), открытый текст не сохраняется.

### Вход `POST /auth/login`

```bash
curl -X POST http://localhost:5027/auth/login \
  -H "Content-Type: application/json" \
  -d '{
    "login": "alice",
    "password": "secret123"
  }'
```

Ответ:

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "tokenType": "Bearer",
  "expiresAt": "2026-11-29T12:00:00Z"
}
```

Неверный пароль и неизвестный логин возвращают `400` с одинаковым сообщением `Invalid login or password.` — это не даёт определить, существует ли пользователь. Код `400` выбран по контракту задания; с точки зрения HTTP семантики возможен и `401`, но клиенты и автотесты ожидают `400`. Хеш проверяется и для неизвестного логина, поэтому время ответа тоже не выдаёт, зарегистрирован ли пользователь.

### Использование токена

Защищённые эндпоинты ожидают заголовок:

```http
Authorization: Bearer <accessToken>
```

Без токена возвращается `401`, с токеном без нужной роли — `403`. Оба ответа приходят в формате Problem Details.

### JWT в Swagger

1. Выполните `POST /auth/login` в Swagger UI: администратор — логин `admin` и пароль, заданный в `AdminSeed:Password`; обычный пользователь — предварительно зарегистрированный через `POST /auth/register`.
2. Скопируйте `accessToken` из ответа.
3. Нажмите кнопку **Authorize** вверху страницы.
4. Вставьте токен без префикса `Bearer` и подтвердите.
5. Swagger будет добавлять `Authorization: Bearer ...` к защищённым запросам; анонимные операции (`GET /events`, `/auth/*`) не помечены замком.

### Настройка

Параметры токена находятся в `src/MiddleCsharp.Presentation/appsettings.json`:

```json
"Jwt": {
  "Issuer": "MiddleCsharp",
  "Audience": "MiddleCsharp.Client",
  "LifetimeMinutes": 60
}
```

Секрет для локального запуска лежит в `src/MiddleCsharp.Presentation/appsettings.Development.json`:

```json
"Jwt": {
  "Secret": "local-development-only-jwt-secret-change-in-production"
}
```

Это учебное значение: оно нужно, чтобы проект запускался после чистого клона без дополнительной настройки. В продакшене обязательно задайте собственный секрет длиной не меньше 32 символов через переменную окружения или хранилище секретов; файл `appsettings.Development.json` для продакшена не используется.

Для переопределения секрета локально можно использовать user-secrets или переменную окружения:

```bash
dotnet user-secrets set "Jwt:Secret" "<случайная строка не короче 32 символов>" \
  --project src/MiddleCsharp.Presentation
# или: export Jwt__Secret=... / $env:Jwt__Secret="..."
```

Логин администратора задан в `appsettings.json`; чтобы включить сидинг, задайте пароль:

```json
"AdminSeed": {
  "Login": "admin"
}
```

```bash
dotnet user-secrets set "AdminSeed:Password" "<пароль не короче 12 символов>" \
  --project src/MiddleCsharp.Presentation
```

Пароль сидинга — не короче 12 символов. Без `AdminSeed:Password` приложение запускается, но администратор не создаётся: сидинг выключен, в лог пишется предупреждение. Если администратор уже существует, или логин занят обычным пользователем, сидинг ничего не делает и также пишет предупреждение в лог. Чтобы выдать роль вручную:

```sql
UPDATE users SET role = 'Admin' WHERE login = 'admin';
```

Хеширование паролей: PBKDF2-HMAC-SHA256, 100 000 итераций, 16-байтная соль на пользователя, формат `pbkdf2-sha256$iterations$salt$key`. Параметры можно поднять без миграции: число итераций хранится в самом хеше.

## Модель `Event`

| Поле | Тип | Обязательность | Описание |
|---|---|---|---|
| `Id` | `Guid` | да | Уникальный идентификатор, генерируется на сервере |
| `Title` | `string` | да | Название события |
| `Description` | `string?` | нет | Описание |
| `StartAt` | `DateTime` | да | Начало события |
| `EndAt` | `DateTime` | да | Окончание события, строго позже `StartAt` |
| `TotalSeats` | `int` | да | Общее количество мест на событии, строго больше 0 |
| `AvailableSeats` | `int` | да | Текущее количество свободных мест |

При создании события `AvailableSeats` равно `TotalSeats`. Каждая успешная бронь уменьшает `AvailableSeats` на 1; если мест нет, возвращается `409 Conflict`. Место возвращается в пул, если бронь отклонена из-за ошибки обработки. Через `PUT /events/{id}` ёмкость не меняется: `TotalSeats` и `AvailableSeats` сохраняются из текущего состояния события.

`StartAt`/`EndAt` события — это UTC-моменты. В PostgreSQL они хранятся как `timestamp without time zone` (UTC-значение), а в JSON отдаются без `Z`, чтобы не менять контракт. На входе значение с `Z` или смещением (`+03:00`) приводится к UTC, значение без смещения считается UTC. Клиент должен присылать UTC: локальное время без смещения будет понято как UTC. `CreatedAt`/`ProcessedAt` броней — тоже UTC-моменты, они хранятся как `timestamp with time zone` и возвращаются с `Z`.

## Фильтрация и пагинация `GET /events`

Все параметры опциональные и комбинируются по логическому **И**. События упорядочены по `startAt`, затем по `id`, поэтому страницы стабильны.

| Параметр | Тип | По умолчанию | Описание |
|---|---|---|---|
| `title` | string | — | Частичное совпадение с названием, регистронезависимо |
| `from` | DateTime | — | События, которые начинаются не раньше указанной даты (`startAt >= from`) |
| `to` | DateTime | — | События, которые заканчиваются не позже указанной даты (`endAt <= to`) |
| `page` | int | `1` | Номер страницы, начиная с 1 |
| `pageSize` | int | `10` | Количество элементов на странице, от 1 до 100 |

Некорректные `page`/`pageSize` (например, `0` или больше 100) дают `400 Bad Request`.

Пример запроса: события со словом «meet» в названии, вторая страница по 5 элементов:

```bash
curl "http://localhost:5027/events?title=meet&from=2025-01-01T00:00:00&page=2&pageSize=5"
```

### Формат ответа

`GET /events` возвращает `PaginatedResult<EventResponse>`:

```json
{
  "totalCount": 12,
  "page": 2,
  "pageSize": 5,
  "totalPages": 3,
  "items": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "title": "Meeting",
      "description": "Sprint planning",
      "startAt": "2025-01-10T10:00:00",
      "endAt": "2025-01-10T11:00:00",
      "totalSeats": 10,
      "availableSeats": 9
    }
  ]
}
```

- `totalCount` — общее количество событий после фильтрации;
- `page` — номер текущей страницы;
- `pageSize` — размер страницы;
- `totalPages` — общее количество страниц (`0`, если ничего не найдено); вычисляется в `PaginatedResult<T>` из `totalCount` и `pageSize`, адаптер эти два поля только заполняет;
- `items` — события текущей страницы.

Если запрошена страница за пределами диапазона, возвращается `200` с пустым `items` и реальными `totalCount`/`totalPages`.

## Бронирования

Бронь создаётся по паттерну «быстрый ответ + отложенная обработка»: `POST /events/{id}/book` сразу возвращает `202 Accepted` с телом брони и заголовком `Location`, а подтверждение выполняет фоновый сервис.

### Модель `Booking`

| Поле | Тип | Обязательность | Описание |
|---|---|---|---|
| `Id` | `Guid` | да | Уникальный идентификатор брони, генерируется на сервере |
| `EventId` | `Guid` | да | Идентификатор события, к которому относится бронь |
| `UserId` | `Guid` | да | Идентификатор пользователя-владельца брони |
| `Status` | `BookingStatus` | да | Текущий статус брони |
| `CreatedAt` | `DateTime` | да | Время создания брони (UTC) |
| `ProcessedAt` | `DateTime?` | нет | Время обработки брони фоновым сервисом: подтверждение или отклонение (`Confirmed`/`Rejected`) |
| `CancelledAt` | `DateTime?` | нет | Время отмены брони владельцем или администратором |

Брони хранятся в таблице `bookings` и связаны с событием внешним ключом `event_id` (свойство `EventId`), а с пользователем — внешним ключом `user_id` (свойство `UserId`). Ключ события использует `ON DELETE CASCADE`: при удалении события его брони удаляются. Ключ пользователя использует `ON DELETE RESTRICT`: пользователя с историей броней удалить нельзя, чтобы не потерять данные. После `DELETE /events/{id}` запрос `GET /bookings/{id}` для такой брони возвращает `404`.

### Статусы `BookingStatus`

| Статус | Значение |
|---|---|
| `Pending` | Бронь создана и ожидает обработки |
| `Confirmed` | Бронь подтверждена фоновым сервисом |
| `Rejected` | Бронь отклонена при ошибке обработки; зарезервированное место возвращено в событие |
| `Cancelled` | Бронь отменена владельцем или администратором; зарезервированное место возвращено в событие |

В JSON статус передаётся строкой: `"status": "Pending"`.

### Создание брони `POST /events/{id}/book`

Эндпоинт требует аутентификации: без заголовка `Authorization` возвращается `401`. Тело запроса не требуется. Владелец брони берётся из claim `sub` JWT-токена.

Правила:

- событие с указанным `id` не найдено — `404`;
- событие уже началось (`StartAt <= текущий UTC-момент`) — `400`;
- у пользователя уже 10 активных броней (`Pending` + `Confirmed`) — `409`;
- свободных мест не осталось — `409`.

При ошибке новая бронь не создаётся и место не резервируется. Значение лимита настраивается в `Booking:MaxActiveBookingsPerUser` и по умолчанию равно 10.

```bash
curl -i -X POST http://localhost:5027/events/3fa85f64-5717-4562-b3fc-2c963f66afa6/book \
  -H "Authorization: Bearer $TOKEN"
```

Ответ:

```http
HTTP/1.1 202 Accepted
Content-Type: application/json; charset=utf-8
Location: http://localhost:5027/bookings/c1c9b2d4-1f3a-4b6e-9c2a-7d1e5f0a8b11

{
  "id": "c1c9b2d4-1f3a-4b6e-9c2a-7d1e5f0a8b11",
  "eventId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "userId": "9b2f0d4c-9a1e-4f6b-8f3d-1c2e3a4b5c6d",
  "status": "Pending",
  "createdAt": "2025-01-10T10:00:00Z",
  "processedAt": null,
  "cancelledAt": null
}
```

`Location` указывает на `GET /bookings/{id}` — ресурс с текущим состоянием брони.

Если места закончились:

```http
HTTP/1.1 409 Conflict
Content-Type: application/problem+json; charset=utf-8

{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "No available seats for this event",
  "instance": "/events/3fa85f64-5717-4562-b3fc-2c963f66afa6/book",
  "traceId": "0HNQ35B05HMII:00000003"
}
```

При превышении лимита активных броней `detail` содержит само значение:

```json
"detail": "User '9b2f0d4c-9a1e-4f6b-8f3d-1c2e3a4b5c6d' has reached the limit of 10 active bookings."
```

### Получение брони `GET /bookings/{id}`

```bash
curl http://localhost:5027/bookings/c1c9b2d4-1f3a-4b6e-9c2a-7d1e5f0a8b11 \
  -H "Authorization: Bearer $TOKEN"
```

Возвращает `200 OK` с текущим состоянием брони. Пока бронь не обработана — `"status": "Pending"` и `"processedAt": null`; после обработки — `"status": "Confirmed"` и заполненный `processedAt`. У отменённой брони заполняется `cancelledAt`, а `processedAt` остаётся пустым для `Pending` и сохраняет время подтверждения для `Confirmed`. Читать бронь может только её владелец или `Admin`; остальным возвращается `403`. Для несуществующей брони — `404`, без токена — `401`.

### Отмена брони `DELETE /bookings/{id}`

```bash
curl -i -X DELETE http://localhost:5027/bookings/c1c9b2d4-1f3a-4b6e-9c2a-7d1e5f0a8b11 \
  -H "Authorization: Bearer $TOKEN"
```

- владелец отменяет свою бронь, `Admin` — любую;
- успешная отмена — `204 No Content`, статус становится `Cancelled`, `cancelledAt` заполняется временем отмены, `processedAt` не меняется, зарезервированное место возвращается в событие;
- чужую бронь без прав администратора отменить нельзя — `403`;
- повторная отмена уже отменённой брони — `409`;
- отменить бронь в статусе `Rejected` нельзя — `409`;
- неизвестная бронь — `404`, без токена — `401`.

Отмена выполняется под тем же семафором, что и создание брони и подтверждение фоновым сервисом. Поэтому подтверждение не может перезаписать уже отменённую бронь в рамках одного экземпляра приложения.

### Фоновая обработка

`BookingProcessingService` — реализация `BackgroundService`, зарегистрированная через `AddHostedService`. `BackgroundService` — синглтон, а `AppDbContext` — scoped, поэтому сервис получает `IServiceScopeFactory` и не зависит от scoped-сервисов напрямую. Сервис:

- раз в секунду опрашивает базу на наличие броней в статусе `Pending` (`BookingProcessing:PollingInterval`, по умолчанию 1 секунда);
- в коротком scope получает `IBookingRepository`, извлекает id `Pending`-броней и закрывает scope;
- обрабатывает брони **параллельно**: для каждой запускается отдельная задача, результаты собираются через `Task.WhenAll`;
- для каждой брони выдерживает искусственную задержку 2 секунды (`BookingProcessing:ProcessingDelay`) — имитация обращения к внешней системе. Задержка выполняется параллельно для всей пачки;
- после задержки создаёт **отдельный scope** на каждую бронь, получает из него scoped `BookingProcessor` с собственным `DbContext` и переводит бронь в `Confirmed` с заполнением `ProcessedAt`;
- если событие удалено, его брони удаляются каскадно; если к моменту обработки бронь уже исчезла, она пропускается;
- если при обработке произошла непредвиденная ошибка, бронь переводится в `Rejected`, а зарезервированное место возвращается в событие;
- логирует старт пачки с количеством и id броней, подтверждение, отказ и ошибки через `ILogger`; сбой одной брони не останавливает остальные;
- корректно завершается по `CancellationToken` при остановке приложения: незавершённые брони остаются `Pending`.

Настройки можно переопределить в `appsettings.json`:

```json
"BookingProcessing": {
  "PollingInterval": "00:00:01",
  "ProcessingDelay": "00:00:02"
}
```

Некорректные значения (`PollingInterval` ≤ 0 или `ProcessingDelay` < 0) останавливают запуск приложения с ошибкой валидации настроек.

### Синхронизация и защита от овербукинга

`BookingService` — scoped-сервис, но все его экземпляры в процессе используют один общий `SemaphoreSlim(1, 1)` из singleton-реализации `ISeatReservationLock` (`SeatReservationLock`). Внутри критической секции:

1. через `IEventRepository.GetByIdForUpdateAsync` загружается событие;
2. проверяются свободные места и вызывается `TryReserveSeats`;
3. создаётся бронь и добавляется через `IBookingRepository.AddAsync`;
4. один `IUnitOfWork.SaveChangesAsync` сохраняет и новую бронь, и уменьшенный `AvailableSeats` в одной транзакции.

Если мест нет, `TryReserveSeats` возвращает `false`, и сервис выбрасывает `NoAvailableSeatsException`, которую `ExceptionHandlingMiddleware` превращает в `409 Conflict`. Чтение брони (`GET /bookings/{id}`) не блокируется. Если `SaveChangesAsync` завершился ошибкой, изменения очищаются через `IUnitOfWork.ClearChanges`, и место не остаётся занятым.

Тот же семафор используется при возврате места в `BookingProcessor`, если бронь отклонена из-за ошибки обработки. Это защищает пару «прочитать свободные места → изменить их» от lost update в рамках одного процесса.

Почему семафор, а не `lock`: внутри критической секции теперь есть `await` (запросы EF Core и `SaveChangesAsync`), а `lock` нельзя удерживать через `await`. `SemaphoreSlim.WaitAsync` умеет асинхронно ждать.

Ограничение: семафор синхронизирует только один экземпляр приложения. Для нескольких экземпляров нужна блокировка на уровне PostgreSQL или optimistic concurrency; это остаётся вне рамок учебного проекта.

Сценарий овербукинга: событие на 3 места, 5 одновременных запросов на бронь. Ровно 3 запроса получают `202 Accepted`, остальные 2 — `409 Conflict`; `AvailableSeats` в итоге равно 0, а количество броней не превышает `TotalSeats`.

Пример для bash (Git Bash / WSL; `ADMIN_TOKEN` и `USER_TOKEN` получите через `POST /auth/login`):

```bash
ADMIN_TOKEN=...  # токен пользователя с ролью Admin
USER_TOKEN=...   # токен пользователя с ролью User
EVENT_ID=3fa85f64-5717-4562-b3fc-2c963f66afa6  # подставьте id из ответа POST /events

for i in 1 2 3 4 5; do
  curl -s -o /dev/null -w "%{http_code}\n" \
    -H "Authorization: Bearer $USER_TOKEN" \
    -X POST "http://localhost:5027/events/$EVENT_ID/book" &
done
wait

curl -s "http://localhost:5027/events/$EVENT_ID"
```

Событие на 3 места создаётся администратором с `Authorization: Bearer $ADMIN_TOKEN`. Ожидаемо: три ответа `202`, два — `409` (порядок вывода может отличаться), в событии `"availableSeats": 0`. Лимит в 10 активных броней при пяти запросах не срабатывает.

### Сценарий целиком

1. `POST /auth/register` — зарегистрировать обычного пользователя; администратор уже создан сидингом `AdminSeed` (или поднимите роль SQL-запросом из раздела «Настройка»).
2. `POST /auth/login` — получить токены администратора и пользователя.
3. `POST /events` с токеном администратора — создать событие с `totalSeats`, запомнить `id`.
4. `POST /events/{id}/book` с токеном пользователя — получить `202 Accepted`, тело брони и `Location`.
5. Сразу выполнить `GET /bookings/{bookingId}` — статус `Pending`, `processedAt` пустой.
6. Подождать 2–3 секунды и повторить запрос — статус `Confirmed`, `processedAt` заполнен.
7. `DELETE /bookings/{bookingId}` — отменить бронь, получить `204`, место вернулось в событие.
8. Повторить `DELETE` — получить `409`.
9. Попробовать `POST /events` без токена — `401`, с токеном обычного пользователя — `403`.
10. Если удалить событие, его брони удалятся каскадно; последующий `GET /bookings/{id}` вернёт `404`.
11. Если мест не осталось, очередной `POST /events/{id}/book` вернёт `409 Conflict`.

## Формат ошибок

Все ошибки отдаются в формате [Problem Details (RFC 7807)](https://www.rfc-editor.org/rfc/rfc9457) с `Content-Type: application/problem+json`. Исключения контроллеров и сервисов перехватывает глобальный middleware `ExceptionHandlingMiddleware`, ответы без тела (401 и 403 от аутентификации и авторизации, 404 для неизвестного маршрута, 405 для неподдерживаемого метода, 413 для слишком большого тела) дополняются через `AddProblemDetails()` и `UseStatusCodePages()`, а `415`, который формирует MVC, приводится к тому же формату фильтром `ProblemDetailsContentTypeFilter`.

| Код | Когда | Пример `title` |
|---|---|---|
| `400 Bad Request` | невалидная модель, query-параметры, фильтр `from > to`, регистрация с занятым логином, неверный пароль или неизвестный логин, событие уже началось | `One or more validation errors occurred.` / `Validation failed` |
| `401 Unauthorized` | защищённый эндпоинт вызван без токена или с невалидным токеном | `Unauthorized` |
| `403 Forbidden` | роли или владельца брони недостаточно для операции | `Forbidden` |
| `404 Not Found` | событие или бронь с указанным id не найдены, либо маршрут не совпал | `Resource not found` / `Not Found` |
| `405 Method Not Allowed` | неподдерживаемый HTTP-метод | `Method Not Allowed` |
| `409 Conflict` | нет свободных мест, превышен лимит активных броней, бронь уже отменена или не может быть отменена | `Conflict` |
| `413 Payload Too Large` | тело запроса превышает лимит Kestrel | `Payload too large` |
| `415 Unsupported Media Type` | неподдерживаемый `Content-Type` тела запроса | `Unsupported Media Type` |
| `500 Internal Server Error` | непредвиденная ошибка | `Internal server error` |

Пример ошибки `404`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "Event with id '3fa85f64-5717-4562-b3fc-2c963f66afa6' was not found.",
  "instance": "/events/3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "traceId": "0HNQ35B05HMII:00000001"
}
```

Пример ошибки `400` при нарушении правил валидации:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "page": ["Page must be greater than 0."]
  },
  "traceId": "00-8419b2f66b25496df4f5c6d7017247ba-30744435e6f12a1f-00"
}
```

Пример ошибки `500`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.6.1",
  "title": "Internal server error",
  "status": 500,
  "detail": "An unexpected error occurred while processing the request.",
  "instance": "/events",
  "traceId": "0HNQ35B05HMII:00000002"
}
```

При `500` подробности исключения наружу не отдаются — в ответе только общее сообщение, а полное исключение пишется в лог с уровнем `Error`. Ошибки `400`/`401`/`403`/`404`/`409` логируются как предупреждения.

## DTO

API принимает и возвращает DTO, а не доменную модель напрямую:

- **`CreateEventRequest`** — тело `POST /events`. Поля: `title`, `description`, `startAt`, `endAt`, `totalSeats`. Поле `id` не принимается — генерируется на сервере.
- **`UpdateEventRequest`** — тело `PUT /events/{id}`. Поля: `title`, `description`, `startAt`, `endAt`. Ёмкость события (`totalSeats`/`availableSeats`) через `PUT` не меняется.
- **`EventResponse`** — ответ `GET /events/{id}` и `POST /events`. Поля: `id`, `title`, `description`, `startAt`, `endAt`, `totalSeats`, `availableSeats`.
- **`PaginatedResult<T>`** — обёртка для `GET /events`.
- **`GetEventsQuery`** — query-параметры `GET /events` (`title`, `from`, `to`, `page`, `pageSize`).
- **`BookingInfo`** — ответ `POST /events/{id}/book` и `GET /bookings/{id}`. Поля: `id`, `eventId`, `userId`, `status`, `createdAt`, `processedAt`, `cancelledAt`.
- **`RegisterRequest`** — тело `POST /auth/register`. Поля: `login`, `password`, необязательное `role` (`User` по умолчанию, `Admin` — для тестирования).
- **`LoginRequest`** — тело `POST /auth/login`. Поля: `login`, `password`.
- **`LoginResponse`** — ответ `POST /auth/login`. Поля: `accessToken`, `tokenType` (`Bearer`), `expiresAt`.

### Правила валидации

- `Title` — обязательное поле, не длиннее 200 символов;
- `Description` — необязательное поле, не длиннее 2000 символов;
- `StartAt` — обязательное поле;
- `EndAt` — обязательное поле, должно быть **позже** `StartAt`;
- `TotalSeats` — обязательное поле при создании, целое число больше 0;
- `page` ≥ 1, `1 ≤ pageSize ≤ 100`;
- если заданы оба фильтра `from` и `to`, то `from ≤ to`;
- `login` при регистрации — от 3 до 50 символов, уникален без учёта регистра (значение нормализуется);
- `password` — от 6 до 100 символов;
- пароль сидинга администратора (`AdminSeed:Password`) — не короче 12 символов.

Правила проверяются на двух уровнях: атрибутами DTO (дают `400` до вызова сервиса) и в `EventService` (защищают бизнес-логику при прямом вызове и в тестах). Проверка `from > to` выполняется в сервисе, поэтому такой запрос доходит до `ExceptionHandlingMiddleware` и возвращает `400`.

При `PUT /events/{id}` тело сначала валидируется, а затем проверяется существование события. Поэтому невалидное тело вместе с несуществующим `id` даёт `400`, а не `404`.

### Пример запроса на создание события

```bash
curl -X POST http://localhost:5027/events \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -d '{
    "title": "Meeting",
    "description": "Sprint planning",
    "startAt": "2025-01-10T10:00:00Z",
    "endAt": "2025-01-10T11:00:00Z",
    "totalSeats": 10
  }'
```

## База данных

Данные хранятся в PostgreSQL; доступ идёт через Entity Framework Core. In-memory хранилища и `ConcurrentDictionary` больше не используются. После разбиения на слои `AppDbContext`, конфигурации и миграции живут в `MiddleCsharp.Infrastructure`.

- `AppDbContext` содержит `DbSet<Event> Events`, `DbSet<Booking> Bookings` и `DbSet<User> Users`; конфигурации подключаются через `ApplyConfigurationsFromAssembly`.
- Маппинг описан в `src/MiddleCsharp.Infrastructure/Persistence/Configurations` через `IEntityTypeConfiguration<T>` (Fluent API): таблицы `events`/`bookings`/`users`, колонки в snake_case (`id`, `title`, `start_at`, `event_id`, `user_id`, `processed_at`, `cancelled_at`, `password_hash` и т. д.), первичные ключи с `ValueGeneratedNever()`, обязательность и максимальные длины строк (`password_hash` — 256 символов под PBKDF2), `Status` и `Role` как строки, внешний ключ `bookings.event_id → events.id` с `ON DELETE CASCADE` и `bookings.user_id → users.id` с `ON DELETE RESTRICT`, уникальный индекс `users.login`, индексы по `events.start_at`, `bookings.status, created_at` и `bookings.user_id, status`.
- `AppDbContext` — scoped. `EventService`, `BookingService` и `UserService` тоже scoped, но работают с данными только через репозитории.
- Схема управляется миграциями EF Core. При старте приложение выполняет `Database.MigrateAsync()` через `MigrateDatabaseAsync()` из Infrastructure; файлы миграций лежат в `src/MiddleCsharp.Infrastructure/Migrations`. `EnsureCreated()` больше не используется. Проверка `EF.IsDesignTime` внутри `MigrateDatabaseAsync()` не даёт инструментам `dotnet ef` подключаться к базе при генерации миграций, а нереляционные провайдеры (EF InMemory в юнит-тестах) миграции пропускают. Для `dotnet ef` в Infrastructure объявлен `IDesignTimeDbContextFactory<AppDbContext>` (`AppDbContextFactory`), поэтому команда работает без `--startup-project`.
- История миграций: `InitialCreate` создаёт таблицы `events` и `bookings`; `AddUsersAndBookingOwners` добавляет таблицу `users`, колонку `bookings.user_id`, уникальный индекс логина, внешний ключ и индекс для подсчёта активных броней; `WidenPasswordHash` расширяет `users.password_hash` до 256 символов под PBKDF2; `NormalizeUserLogins` приводит существующие логины к нижнему регистру; `AddBookingCancelledAt` добавляет `bookings.cancelled_at`; `RestrictUserBookingDeletion` меняет внешний ключ `bookings.user_id → users.id` на `ON DELETE RESTRICT`. Повторный запуск применяет только новые миграции; история хранится в `__EFMigrationsHistory`.
- Если в базе уже были брони из седьмого спринта, миграция создаёт служебного пользователя `legacy` и привязывает старые брони к нему. Пароль у этого пользователя unusable, войти под ним нельзя.
- Пользователи, зарегистрированные до перехода на PBKDF2, хранят SHA-256-хеш и войти уже не смогут: пароля в открытом виде нет. Такую базу проще пересоздать (`docker compose down -v`) или удалить старых пользователей; на чистой базе миграции применяются без дополнительных действий.
- Данные сохраняются после перезапуска приложения. Контейнер и volume можно остановить через `docker compose down` (данные сохранятся) или удалить через `docker compose down -v`.
- Старую базу, созданную в пятом спринте через `EnsureCreated()`, нужно один раз пересоздать: у неё нет истории миграций.
- Базу, созданную до переименования колонок в snake_case, тоже нужно пересоздать через `docker compose down -v`: в ней останутся прежние имена `EventId`, `StartAt` и другие.

## Репозитории и Unit of Work

Работа с `AppDbContext` инкапсулирована в слое `MiddleCsharp.Infrastructure/Persistence`: интерфейсы портов объявлены в `MiddleCsharp.Application/Abstractions/Persistence`, реализации — в `Persistence/Repositories` и `Persistence/UnitOfWork`.

- `IEventRepository` / `EventRepository` — чтение события, чтение для изменения, постраничный список с фильтрами, добавление и удаление; адаптер заполняет `TotalCount`, `Page`, `PageSize` и `Items`, а `TotalPages` вычисляет `PaginatedResult<T>`;
- `IBookingRepository` / `BookingRepository` — чтение брони, чтение для подтверждения без события, загрузка с событием для отказа и отмены, подсчёт активных броней пользователя, список `Pending`-id, добавление;
- `IUserRepository` / `UserRepository` — поиск по нормализованному логину, проверка наличия администратора для сидинга и добавление пользователя;
- `IUnitOfWork` / `UnitOfWork` — единая точка сохранения изменений и очистки трекера.

Репозитории и `IUnitOfWork` зарегистрированы как `Scoped` и используют общий scoped `AppDbContext`. В `BookingService` это позволяет одним `SaveChangesAsync` атомарно сохранить новую бронь и уменьшенный `AvailableSeats`; отмена брони и возврат места сохраняются так же одной операцией. В `BookingProcessingService` репозиторий получается из отдельного scope через `IServiceScopeFactory`; `BookingProcessor` не обращается к `AppDbContext` напрямую. При подтверждении процессор читает бронь без `Include(Event)`, а при отказе и отмене — вместе с событием, чтобы вернуть место. Сервисы по-прежнему отвечают за бизнес-правила и валидацию, а репозитории — только за доступ к данным.

Проверить таблицы можно так:

```bash
docker compose exec postgres psql -U postgres -d eventapi -c "\dt"
docker compose exec postgres psql -U postgres -d eventapi -c "select id, title, available_seats from events;"
docker compose exec postgres psql -U postgres -d eventapi -c "select id, login, role from users;"
docker compose exec postgres psql -U postgres -d eventapi -c "update users set role = 'Admin' where login = 'admin';"
docker compose exec postgres psql -U postgres -d eventapi -c "select id, event_id, user_id, status from bookings;"
```

## Соответствие заданию пятого спринта

| Требование | Реализация в проекте |
|---|---|
| PostgreSQL вместо памяти | `docker-compose.yml`, `UseNpgsql`; с шестого спринта схема — через миграции |
| EF Core | пакеты `Microsoft.EntityFrameworkCore` и `Npgsql.EntityFrameworkCore.PostgreSQL` |
| `AppDbContext` и `DbSet` | `MiddleCsharp.Infrastructure/Persistence/AppDbContext.cs` |
| Fluent API | `MiddleCsharp.Infrastructure/Persistence/Configurations/EventConfiguration.cs`, `BookingConfiguration.cs` |
| Приватные конструкторы и навигации | `Event`/`Booking` с приватными конструкторами без параметров, `Event.Bookings`, `Booking.Event` |
| Сервисы работают через слой данных | В пятом спринте — напрямую с `AppDbContext`; с шестого — через репозитории и `IUnitOfWork` |
| Scoped-регистрации | `AddDbContext`, scoped `IEventService`/`IBookingService`/`BookingProcessor` |
| Фоновая обработка со scopes | `BookingProcessingService` + `IServiceScopeFactory`: отдельный scope на выборку id и на каждую бронь |
| Тесты | EF Core InMemory, уникальная база на тест, scope на конкурентный запрос |

`BookingProcessor` в проекте — scoped-обработчик одной брони; пачку и scopes координирует `BookingProcessingService`. В задании фоновый сервис назван `BookingBackgroundService` — эта роль у `BookingProcessingService`.

## Соответствие заданию шестого спринта

| Требование | Реализация в проекте |
|---|---|
| C# / .NET 8+, ASP.NET Core Web API | `net10.0`, ASP.NET Core Web API |
| Сборка и запуск | `dotnet build`, `dotnet run --project src/MiddleCsharp.Presentation` |
| Тесты | `dotnet test`: актуальное количество и состав — в разделе «Тесты» |
| Swagger | Swagger UI и `swagger.json` доступны в Development |
| EF Core + PostgreSQL | `Microsoft.EntityFrameworkCore`, `Npgsql.EntityFrameworkCore.PostgreSQL`, `docker-compose.yml` |
| Схема через миграции | `src/MiddleCsharp.Infrastructure/Migrations`, `Database.MigrateAsync()` при старте; `EnsureCreated()` удалён |
| Начальная миграция | `InitialCreate`: таблицы `events`/`bookings`, snake_case-колонки, FK с `ON DELETE CASCADE`, индексы |
| Репозитории Event и Booking | порты — `MiddleCsharp.Application/Abstractions/Persistence` (`IEventRepository`, `IBookingRepository`), реализации — `MiddleCsharp.Infrastructure/Persistence/Repositories` (`EventRepository`, `BookingRepository`) |
| Сервисы не работают с `AppDbContext` | `EventService`, `BookingService`, `BookingProcessor` используют репозитории и `IUnitOfWork` |
| Scoped-регистрации | `AddDbContext`, репозитории, `IUnitOfWork`, сервисы и `BookingProcessor` — scoped |
| Фоновая обработка со scopes | `BookingProcessingService` получает `IBookingRepository` из scope через `IServiceScopeFactory` |
| Интеграционные тесты на реальной PostgreSQL | `tests/MiddleCsharp.IntegrationTests`, Testcontainers, образ `postgres:17-alpine` |
| Изоляция тестов | один контейнер на коллекцию, перед каждым тестом `EnsureDeleted()` + `Migrate()` |
| Нет захардкоженного порта | connection string берётся из `PostgreSqlContainer` |

## Соответствие заданию седьмого спринта

| Требование | Реализация в проекте |
|---|---|
| Четыре отдельных проекта | `MiddleCsharp.Domain`, `MiddleCsharp.Application`, `MiddleCsharp.Infrastructure`, `MiddleCsharp.Presentation` в `middle-csharp.sln` |
| Направление зависимостей | `Application → Domain`, `Infrastructure → Application + Domain`, `Presentation → Application + Domain + Infrastructure` через `<ProjectReference>` |
| `Application` не зависит от `Infrastructure` | у проекта один `ProjectReference` — на `Domain`; реализации портов подключаются через DI из Presentation |
| Доменные сущности и исключения в Domain | `Domain/Entities`, `Domain/Enums`, `Domain/Exceptions`; в `MiddleCsharp.Domain.csproj` нет `PackageReference` |
| Бизнес-логика в Application | `Application/Services` (`EventService`, `BookingService`, `UserService`), `Application/Processing` (`BookingProcessor`, `BookingProcessingService`) |
| Порты в Application | `Application/Abstractions/Persistence`: `IEventRepository`, `IBookingRepository`, `IUserRepository`, `IUnitOfWork`; `Application/Abstractions/Security`: `IPasswordHasher`, `ITokenGenerator`; `Application/Concurrency`: `ISeatReservationLock` |
| Адаптеры в Infrastructure | `Infrastructure/Persistence`: `AppDbContext`, конфигурации Fluent API, репозитории, `UnitOfWork`, миграции, `AppDbContextFactory` для `dotnet ef`; `Infrastructure/Security`: `Pbkdf2PasswordHasher`, `JwtTokenGenerator` |
| Composition root в Presentation | `Program.cs`: `AddApplicationServices`, `AddInfrastructureServices`, MVC, Problem Details, Swagger; проверяется smoke-тестами на `WebApplicationFactory` |
| Тонкие контроллеры | `EventsController`/`BookingsController` только читают запрос, вызывают сервис и возвращают DTO; правила — в Application и Domain |
| Presentation не видит доменный агрегат | `IEventService` отдаёт `EventResponse`/`PaginatedResult<EventResponse>` и принимает `CreateEventCommand`/`UpdateEventCommand`; `Domain.Entities` остаётся внутри Application |
| Обработчик исключений в Presentation | `Presentation/Middleware/ExceptionHandlingMiddleware` маппит доменные исключения в `400`/`404`/`409`/`500`; ссылка на `Domain` объявлена явно |
| Тесты по слоям | `MiddleCsharp.Tests` → Domain + Application + Infrastructure; `MiddleCsharp.Presentation.Tests` → Presentation + Infrastructure + Domain (composition root); `MiddleCsharp.IntegrationTests` → Domain + Application + Infrastructure |
| README | этот раздел, «Слои приложения» и обновлённая «Структура проекта» |

## Соответствие заданию восьмого спринта

| Требование | Реализация в проекте |
|---|---|
| Сущность `User` с логином, хешем пароля и ролью | `src/MiddleCsharp.Domain/Entities/User.cs`, `Enums/UserRole.cs`; `UserConstraints`; приватные сеттеры и фабрика `User.Create` |
| `Booking` связан с `User` через `UserId` | `Booking.UserId` + навигация `User`; EF-маппинг `user_id`, миграция `AddUsersAndBookingOwners` |
| Доменные правила | `BookingService`: событие уже началось → `400`, лимит активных броней → `409`, проверка владельца при чтении и отмене → `403`; `Booking.Cancel` защищает от повторной отмены и отмены `Rejected` |
| Лимит активных броней | `Booking:MaxActiveBookingsPerUser` (по умолчанию 10); считаются `Pending` + `Confirmed`; сообщение об ошибке содержит значение лимита |
| Отмена брони | `DELETE /bookings/{id}`; владелец или `Admin`; место возвращается в событие; повторная отмена → `409` |
| Регистрация | `POST /auth/register` → `204`, роль `User` по умолчанию; необязательное поле `role` позволяет создать `Admin` для тестирования; пароль хранится PBKDF2-хешем |
| Вход и JWT | `POST /auth/login` → `200` с `accessToken`, неверные учётные данные → `400`; `JwtTokenGenerator` в Infrastructure, `ITokenGenerator` в Application; для локального запуска секрет лежит в `appsettings.Development.json`, в продакшене задаётся через `Jwt__Secret` или хранилище секретов |
| Администратор | сидинг из конфигурации `AdminSeed` при старте: создаётся один раз, только если администраторов ещё нет; пароль задаётся через `AdminSeed:Password` |
| JWT-аутентификация | `Microsoft.AspNetCore.Authentication.JwtBearer` в Presentation, `UseAuthentication()`/`UseAuthorization()`, claims `sub`/`name`/`role` |
| Защита эндпоинтов | создание, изменение и удаление событий — `[Authorize(Roles = "Admin")]`; бронирование, чтение и отмена брони — `[Authorize]`; без токена `401`, без роли `403` |
| Swagger | кнопка **Authorize** с Bearer-схемой; требование токена проставляется только защищённым операциям |
| Тесты | 180 юнит-тестов, 47 тестов Presentation и 53 интеграционных (280 всего); покрыты новые правила, нормализация дат события в UTC, авторизация, PBKDF2, сидинг администратора, уникальность логина без учёта регистра и гонка регистрации |

## Тесты

Проекты на xUnit; каждый ссылается только на свои слои:

- `tests/MiddleCsharp.Tests` — юнит-тесты домена, Application и InMemory-персистентности (`Domain` + `Application` + `Infrastructure`);
- `tests/MiddleCsharp.Presentation.Tests` — middleware, фильтр `ProblemDetailsContentTypeFilter`, политика https-редиректа и HTTP-сценарии composition root с JWT на `WebApplicationFactory` (`Presentation` + `Infrastructure` + `Domain`);
- `tests/MiddleCsharp.IntegrationTests` — репозитории, миграции и данные на реальной PostgreSQL через Testcontainers (`Domain` + `Application` + `Infrastructure`).

Юнит-тестами покрыто:

- CRUD через сервисы и репозитории: создание, чтение списка и по id, обновление, удаление; проверка, что чтение не оставляет сущности в трекере;
- неуспешные сценарии: неизвестный id для `GET`/`PUT`/`DELETE`, пустой `Title`, отсутствующие даты, `EndAt <= StartAt`, слишком длинные `Title`/`Description`;
- валидация DTO: обязательность дат и `TotalSeats`, `EndAt <= StartAt`, `StringLength`, валидный запрос;
- конвертер дат события: `Z`, смещение (`+03:00`) и значение без смещения дают один и тот же UTC-момент, `EndAt > StartAt` проверяется между разными форматами, невалидная дата не проходит разбор;
- фильтрация: по названию (регистр, часть строки, отсутствие совпадений, пустая строка), `from`, `to`, диапазон дат, комбинированные фильтры, ошибка при `from > to`;
- пагинация: первая/средняя/последняя страница, страница за пределами, очень большой номер страницы, `pageSize` больше количества и больше допустимого максимума, порядок по `startAt`, невалидные `page`/`pageSize`, пустая база, вычисление `TotalPages` в DTO (включая нулевой `totalCount` и `pageSize`);
- middleware: `400`/`403`/`404`/`409`/`413`/`500`, `Content-Type: application/problem+json`, `status`/`title`/`detail`, отсутствие внутренних деталей в ответе `500`, отсутствие ответа при отмене запроса клиентом;
- фильтр `ProblemDetailsContentTypeFilter`: `415` от MVC отдаётся с `application/problem+json`, обычные `ObjectResult` не меняются;
- политика https-редиректа: настройка `HttpsRedirection:Enabled`, значение по умолчанию `true`, явное выключение через `HttpsRedirection__Enabled=false`;
- composition root: `GET /events` → `200`, `GET /events/{unknown}` → `404`, `POST /events` без токена → `401`, с токеном `User` → `403`, с токеном `Admin` → `201`; `PUT`/`DELETE /events/{id}` без токена → `401`, с `User` → `403`, с `Admin` → `204`; бронь без токена → `401`, с токеном → `202`, прошедшее событие → `400`, прошедшее событие в `+03:00` и в `Z` сохраняется одинаково и в обоих случаях даёт `400`, будущее событие со смещением бронируется (`202`), 11-я активная бронь → `409` с текстом лимита; регистрация с `"role": "Admin"` в теле создаёт администратора и даёт `201` на `POST /events`; чужую бронь нельзя прочитать или отменить (`403`), админ может и то и другое; повторная отмена → `409`; неверный пароль и неизвестный логин дают одинаковый `400`; вход логином в другом регистре работает; битый токен → `401`; все ошибки — `application/problem+json`; в `swagger.json` требование токена есть только у защищённых операций;
- сущность `Event`: конструктор, нормализация дат, резерв одного и нескольких мест, нехватка мест, возврат мест, ограничение сверху `TotalSeats`, ненулевое количество, `UpdateDetails` сохраняет места;
- `EventService` и места: `AvailableSeats == TotalSeats` при создании, `TotalSeats <= 0`, сохранение мест при `PUT`, каскадное удаление броней вместе с событием; сервис отдаёт DTO и не оставляет агрегат в трекере;
- сущность `Booking`: создание в статусе `Pending`, `Confirm`/`Reject`/`Cancel`, заполнение `ProcessedAt` и `CancelledAt`, запрет повторной обработки и повторной отмены, отмена `Rejected`, проверка обязательных полей;
- сущность `User`: фабрика, нормализация и границы логина, роль, обязательность хеша пароля, недопустимая роль;
- `BookingService`: создание брони для существующего события, `UserId` в брони, уменьшение `AvailableSeats`, бронирование до лимита мест, `NoAvailableSeatsException` после исчерпания, уникальные `Id`, чтение по `Id` без расхода места, отражение смены статуса, ошибки для несуществующего и удалённого события, неизвестной брони;
- новые правила `BookingService`: прошедшее событие и событие, начинающееся ровно сейчас → `EventAlreadyStartedException`; лимит 10 активных броней и настраиваемый лимит из `BookingOptions`; лимиты разных пользователей независимы; отмена владельцем, админом и запрет чужой отмены; отмена освобождает место и слот лимита; повторная отмена и отмена `Rejected` → `409`;
- конкурентность `BookingService`: 5 мест и 20 параллельных запросов, каждый в отдельном scope, дают ровно 5 успешных броней и 15 отказов, `AvailableSeats = 0`; 10 мест и 10 параллельных запросов дают 10 уникальных `Id`;
- `UserService`: пароль сохраняется PBKDF2-хешем, логин нормализуется, дубль логина → ошибка, без поля `role` создаётся `User`, с `role = Admin` — администратор, успешный логин возвращает токен, неверный пароль и неизвестный логин дают `InvalidCredentialsException` с одинаковым сообщением, гонка регистрации (`DuplicateKeyException` от уникального индекса) превращается в `UserValidationException`, а нарушение другого индекса пробрасывается;
- `AdminSeeder`: создаёт администратора с хешем пароля, пропускает сидинг при наличии администратора, без конфигурации и при занятом логине, не падает при параллельном создании (`DuplicateKeyException`);
- `Pbkdf2PasswordHasher`: версионированный формат, случайная соль (одинаковые пароли дают разные хеши), проверка пароля, отказ для пустого/битого/устаревшего SHA-256-хеша и для служебного `LEGACY_USER_WITHOUT_PASSWORD`;
- `JwtTokenGenerator`: подпись, issuer, audience, claims `sub`/`name`/`role`, срок жизни, разные токены для разных пользователей;
- `BookingProcessor`: подтверждение `Pending`-броней, заполнение `ProcessedAt`, пропуск уже обработанных и отсутствующих броней, отказ и возврат места при ошибке подтверждения (через `SaveChangesInterceptor`), сохранение места при успешном подтверждении, отмена по `CancellationToken`;
- `BookingProcessingService`: пакетная обработка, параллельный запуск задержек (детерминированный счётчик одновременных задержек через `TimeProvider`, без измерения wall-clock), запуск опроса и корректная остановка по `CancellationToken`.

Интеграционными тестами покрыто:

- миграции `InitialCreate`, `AddUsersAndBookingOwners`, `WidenPasswordHash`, `NormalizeUserLogins`, `AddBookingCancelledAt` и `RestrictUserBookingDeletion` применяются; через `information_schema` проверяются таблицы, snake_case-колонки, длина `password_hash` (256), внешние ключи `bookings.event_id → events.id` с `ON DELETE CASCADE` и `bookings.user_id → users.id` с `ON DELETE RESTRICT`, уникальный индекс `users.login`;
- миграция нормализации: накатываются миграции до `AddUsersAndBookingOwners`, вставляется пользователь с логином `MixedCase`, затем применяются остальные миграции — логин становится `mixedcase`;
- гонка регистрации: два `DbContext` с одним логином — одно сохранение проходит, второе даёт `DuplicateKeyException` с `ConstraintName = IX_users_login`;
- миграция с backfill: накатывается только `InitialCreate`, вставляется бронь без владельца, затем применяются остальные миграции — бронь привязывается к служебному пользователю `legacy`;
- `EventRepository`: добавление, чтение, чтение для изменения, удаление, каскадное удаление броней, фильтры `title`/`from`/`to` и их комбинации (`From + To`, `Title + To`, `Title + From + To`), границы включительно, пагинация и сортировка;
- `BookingRepository`: добавление, чтение, чтение для подтверждения без события, загрузка с событием для отказа и отмены, подсчёт только `Pending`/`Confirmed` по пользователю, выборка `Pending`-id с порядком, подтверждение, отклонение с возвратом места, отмена, нарушение внешних ключей события и пользователя;
- `UserRepository`: добавление, поиск по логину, уникальность логина на PostgreSQL без учёта регистра, проверка наличия администратора; нарушение уникального индекса приходит как `DuplicateKeyException`;
- каскадное удаление броней вместе с событием и запрет удаления пользователя с бронями проверяются на уровне схемы PostgreSQL отдельными тестами.

Всего 280 тестов: 180 юнит-тестов в `MiddleCsharp.Tests`, 47 HTTP-тестов в `MiddleCsharp.Presentation.Tests` и 53 интеграционных.

Юнит-тесты написаны по принципу AAA (Arrange-Act-Assert). Каждый тест получает `TestApplication` с уникальной InMemory-базой, поэтому тесты не влияют друг на друга. Конкурентные тесты создают отдельный scope и отдельный `AppDbContext` на каждый параллельный запрос. Тест параллельной обработки не измеряет миллисекунды: `DelayTrackingTimeProvider` считает одновременно запущенные задержки и проверяет пик.

Интеграционные тесты используют один контейнер `postgres:17-alpine` на всю коллекцию. Перед каждым тестом база приводится к чистому состоянию через `EnsureDeleted()` и `Migrate()`, поэтому тесты не зависят от порядка запуска. Connection string и порт берутся из контейнера Testcontainers. Для запуска нужен Docker; контейнер поднимается автоматически.

```bash
dotnet test
```

## Известные ограничения

- нет ограничения попыток входа (rate limiting / lockout) и требований к сложности пароля сверх минимальной длины;
- JWT не отзывается: после удаления пользователя или смены пароля выданный токен действует до истечения `LifetimeMinutes`;
- пользователи, созданные до перехода на PBKDF2, не смогут войти — хеш SHA-256 несовместим (см. раздел «База данных»);
- логины нормализуются в приложении; отдельного индекса по `lower(login)` нет, поэтому уникальность без учёта регистра обеспечивается кодом и миграцией `NormalizeUserLogins`;
- `SeatReservationLock` — один `SemaphoreSlim` на процесс: он сериализует бронирования и отмены по всем событиям и не защищает от гонок, если запущено несколько экземпляров API. Для multi-instance развёртывания нужно блокировать строку события в PostgreSQL (`SELECT ... FOR UPDATE` в транзакции) или использовать optimistic concurrency; `GetByIdForUpdateAsync` сейчас делает отслеживаемое чтение, а не блокировку строки.

## Структура проекта

```
middle-csharp/
├── .config/
│   └── dotnet-tools.json
├── docker-compose.yml
├── src/
│   ├── MiddleCsharp.Domain/
│   │   ├── Entities/
│   │   │   ├── Booking.cs
│   │   │   ├── Event.cs
│   │   │   ├── EventConstraints.cs
│   │   │   ├── User.cs
│   │   │   └── UserConstraints.cs
│   │   ├── Enums/
│   │   │   ├── BookingStatus.cs
│   │   │   └── UserRole.cs
│   │   ├── Exceptions/
│   │   │   ├── ActiveBookingLimitExceededException.cs
│   │   │   ├── BookingAccessDeniedException.cs
│   │   │   ├── BookingAlreadyCancelledException.cs
│   │   │   ├── BookingNotCancellableException.cs
│   │   │   ├── BookingNotFoundException.cs
│   │   │   ├── EventAlreadyStartedException.cs
│   │   │   ├── EventNotFoundException.cs
│   │   │   ├── EventValidationException.cs
│   │   │   ├── InvalidCredentialsException.cs
│   │   │   ├── NoAvailableSeatsException.cs
│   │   │   ├── NotFoundException.cs
│   │   │   └── UserValidationException.cs
│   │   └── MiddleCsharp.Domain.csproj
│   ├── MiddleCsharp.Application/
│   │   ├── Abstractions/
│   │   │   ├── Persistence/
│   │   │   │   ├── IBookingRepository.cs
│   │   │   │   ├── IEventRepository.cs
│   │   │   │   ├── IUnitOfWork.cs
│   │   │   │   └── IUserRepository.cs
│   │   │   └── Security/
│   │   │       ├── IPasswordHasher.cs
│   │   │       └── ITokenGenerator.cs
│   │   ├── Commands/
│   │   │   ├── CreateEventCommand.cs
│   │   │   └── UpdateEventCommand.cs
│   │   ├── Concurrency/
│   │   │   ├── ISeatReservationLock.cs
│   │   │   └── SeatReservationLock.cs
│   │   ├── DTOs/
│   │   │   ├── AuthToken.cs
│   │   │   ├── BookingInfo.cs
│   │   │   ├── BookingMappingExtensions.cs
│   │   │   ├── CreateEventRequest.cs
│   │   │   ├── EventFilter.cs
│   │   │   ├── EventMappingExtensions.cs
│   │   │   ├── EventRequestBase.cs
│   │   │   ├── EventResponse.cs
│   │   │   ├── LoginRequest.cs
│   │   │   ├── LoginResponse.cs
│   │   │   ├── PaginatedResult.cs
│   │   │   ├── PaginationLimits.cs
│   │   │   ├── RegisterRequest.cs
│   │   │   └── UpdateEventRequest.cs
│   │   ├── Exceptions/
│   │   │   └── DuplicateKeyException.cs
│   │   ├── Options/
│   │   │   ├── AdminSeedOptions.cs
│   │   │   ├── BookingOptions.cs
│   │   │   └── JwtOptions.cs
│   │   ├── Processing/
│   │   │   ├── BookingProcessingOptions.cs
│   │   │   ├── BookingProcessingService.cs
│   │   │   └── BookingProcessor.cs
│   │   ├── Services/
│   │   │   ├── AdminSeeder.cs
│   │   │   ├── BookingService.cs
│   │   │   ├── EventService.cs
│   │   │   ├── IBookingService.cs
│   │   │   ├── IEventService.cs
│   │   │   ├── IUserService.cs
│   │   │   └── UserService.cs
│   │   ├── DependencyInjection.cs
│   │   └── MiddleCsharp.Application.csproj
│   ├── MiddleCsharp.Infrastructure/
│   │   ├── Migrations/
│   │   │   ├── 20261123161211_InitialCreate.cs
│   │   │   ├── 20261123161211_InitialCreate.Designer.cs
│   │   │   ├── 20261128192742_AddUsersAndBookingOwners.cs
│   │   │   ├── 20261128192742_AddUsersAndBookingOwners.Designer.cs
│   │   │   ├── 20261128200522_WidenPasswordHash.cs
│   │   │   ├── 20261128200522_WidenPasswordHash.Designer.cs
│   │   │   ├── 20261128200608_NormalizeUserLogins.cs
│   │   │   ├── 20261128200608_NormalizeUserLogins.Designer.cs
│   │   │   ├── 20261129161449_AddBookingCancelledAt.cs
│   │   │   ├── 20261129161449_AddBookingCancelledAt.Designer.cs
│   │   │   ├── 20261129161512_RestrictUserBookingDeletion.cs
│   │   │   ├── 20261129161512_RestrictUserBookingDeletion.Designer.cs
│   │   │   └── AppDbContextModelSnapshot.cs
│   │   ├── Persistence/
│   │   │   ├── Configurations/
│   │   │   │   ├── BookingConfiguration.cs
│   │   │   │   ├── EventConfiguration.cs
│   │   │   │   └── UserConfiguration.cs
│   │   │   ├── Repositories/
│   │   │   │   ├── BookingRepository.cs
│   │   │   │   ├── EventRepository.cs
│   │   │   │   └── UserRepository.cs
│   │   │   ├── AppDbContext.cs
│   │   │   ├── AppDbContextFactory.cs
│   │   │   └── UnitOfWork.cs
│   │   ├── Security/
│   │   │   ├── JwtTokenGenerator.cs
│   │   │   └── Pbkdf2PasswordHasher.cs
│   │   ├── DependencyInjection.cs
│   │   └── MiddleCsharp.Infrastructure.csproj
│   └── MiddleCsharp.Presentation/
│       ├── Authentication/
│       │   ├── ClaimsPrincipalExtensions.cs
│       │   └── JwtAuthenticationExtensions.cs
│       ├── Controllers/
│       │   ├── AuthController.cs
│       │   ├── BookingsController.cs
│       │   └── EventsController.cs
│       ├── DTOs/
│       │   └── GetEventsQuery.cs
│       ├── Filters/
│       │   └── ProblemDetailsContentTypeFilter.cs
│       ├── Hosting/
│       │   └── HttpsRedirectionPolicy.cs
│       ├── Middleware/
│       │   └── ExceptionHandlingMiddleware.cs
│       ├── Properties/
│       │   └── launchSettings.json
│       ├── Swagger/
│       │   └── AuthorizeOperationFilter.cs
│       ├── appsettings.Development.json
│       ├── appsettings.json
│       ├── MiddleCsharp.Presentation.csproj
│       └── Program.cs
├── tests/
│   ├── MiddleCsharp.IntegrationTests/
│   │   ├── BookingRepositoryTests.cs
│   │   ├── EventRepositoryTests.cs
│   │   ├── MigrationTests.cs
│   │   ├── PostgresCollection.cs
│   │   ├── PostgresFixture.cs
│   │   ├── RegistrationConcurrencyTests.cs
│   │   ├── RepositoryTestBase.cs
│   │   ├── UserRepositoryTests.cs
│   │   └── MiddleCsharp.IntegrationTests.csproj
│   ├── MiddleCsharp.Presentation.Tests/
│   │   ├── Filters/
│   │   │   └── ProblemDetailsContentTypeFilterTests.cs
│   │   ├── Hosting/
│   │   │   ├── CompositionRootTests.cs
│   │   │   ├── HttpsRedirectionPolicyTests.cs
│   │   │   └── PresentationApplicationFactory.cs
│   │   ├── Middleware/
│   │   │   └── ExceptionHandlingMiddlewareTests.cs
│   │   └── MiddleCsharp.Presentation.Tests.csproj
│   └── MiddleCsharp.Tests/
│       ├── BackgroundServices/
│       │   ├── BookingProcessingServiceTests.cs
│       │   └── BookingProcessorTests.cs
│       ├── DTOs/
│       │   ├── EventRequestValidationTests.cs
│       │   └── PaginatedResultTests.cs
│       ├── Models/
│       │   ├── BookingTests.cs
│       │   ├── EventTests.cs
│       │   └── UserTests.cs
│       ├── Security/
│       │   ├── JwtTokenGeneratorTests.cs
│       │   └── Pbkdf2PasswordHasherTests.cs
│       ├── Services/
│       │   ├── AdminSeederTests.cs
│       │   ├── BookingServiceTests.cs
│       │   ├── EventServiceCrudTests.cs
│       │   ├── EventServiceFailureTests.cs
│       │   ├── EventServiceQueryTests.cs
│       │   ├── EventServiceSeatTests.cs
│       │   └── UserServiceTests.cs
│       ├── DelayTrackingTimeProvider.cs
│       ├── FixedTimeProvider.cs
│       ├── StubTokenGenerator.cs
│       ├── TestApplication.cs
│       ├── TestData.cs
│       └── MiddleCsharp.Tests.csproj
├── middle-csharp.http
├── middle-csharp.sln
└── README.md
```
