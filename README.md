# Middle C# — Events & Bookings Microservices

Учебный проект девятого спринта: монолит разделён на три независимых сервиса, каждый со своей базой PostgreSQL. Сервисы общаются только через Apache Kafka, прямых HTTP-вызовов между ними нет. JWT-токен выдаёт сервис Users, а Events и Bookings проверяют его по общим секрету, издателю и аудитории.

## Состав системы

| Компонент | Назначение | Порт на хосте | База |
|---|---|---|---|
| `users-service` | регистрация, логин, пароли, выдача JWT, сидинг администратора | `5101` | `users-db`, БД `usersdb`, порт `5433` |
| `events-service` | CRUD событий, учёт мест, подписка на Kafka | `5102` | `events-db`, БД `eventsdb`, порт `5434` |
| `bookings-service` | создание и отмена броней, фоновая обработка, публикация в Kafka | `5103` | `bookings-db`, БД `bookingsdb`, порт `5435` |
| `zookeeper` | координация Kafka | `2181` | — |
| `kafka` | брокер сообщений | `9092` | — |

Swagger:

- Users: `http://localhost:5101/swagger`
- Events: `http://localhost:5102/swagger`
- Bookings: `http://localhost:5103/swagger`

## Структура решения

```text
src/
  Shared/
    MiddleCsharp.Contracts/              # BookingConfirmed, BookingCancelled, имена топиков
  Services/
    Users/
      MiddleCsharp.Users.Domain/
      MiddleCsharp.Users.Application/
      MiddleCsharp.Users.Infrastructure/
      MiddleCsharp.Users.Presentation/
    Events/
      MiddleCsharp.Events.Domain/
      MiddleCsharp.Events.Application/
      MiddleCsharp.Events.Infrastructure/
      MiddleCsharp.Events.Presentation/
    Bookings/
      MiddleCsharp.Bookings.Domain/
      MiddleCsharp.Bookings.Application/
      MiddleCsharp.Bookings.Infrastructure/
      MiddleCsharp.Bookings.Presentation/
tests/
  MiddleCsharp.Contracts.Tests/
  MiddleCsharp.Users.Tests/
  MiddleCsharp.Events.Tests/
  MiddleCsharp.Bookings.Tests/
  MiddleCsharp.IntegrationTests/
```

В каждом сервисе сохранены слои чистой архитектуры:

- **Domain** — сущности и доменные правила, без EF Core и ASP.NET Core;
- **Application** — use cases, порты репозиториев, DTO и фоновая логика;
- **Infrastructure** — EF Core, репозитории, миграции, Kafka;
- **Presentation** — контроллеры, JWT, Problem Details, Swagger, composition root.

`MiddleCsharp.Contracts` — единственный общий проект. В нём лежат контракт сообщений и константы топиков; внутренние детали сервисов туда не попадают.

## Разделение данных

- `usersdb.users` — только пользователи;
- `eventsdb.events` — только события и количество мест;
- `bookingsdb.bookings` — только брони.

Навигационных свойств между сущностями разных сервисов нет. В `bookings` хранятся `event_id` и `user_id` как обычные GUID, внешних ключей на чужие базы нет. У каждого сервиса своя миграция EF Core `InitialCreate`, которая применяется при старте.

## Поток сообщений

### BookingConfirmed

1. Клиент вызывает `POST /events/{eventId}/book` в сервисе Bookings. Bookings не проверяет существование события и не уменьшает места: он отвечает только за брони.
2. Бронь сохраняется в `bookingsdb` со статусом `Pending`.
3. `BookingProcessingService` периодически находит `Pending`-брони, выдерживает задержку и вызывает `BookingProcessor`.
4. `BookingProcessor` под process-wide lock переводит бронь в `Confirmed` и делает `SaveChangesAsync`.
5. **После успешного сохранения** Bookings публикует `BookingConfirmed` в топик `booking-confirmed`. Ключ сообщения — `EventId`, поэтому все брони одного события попадают в один partition и обрабатываются по порядку.
6. Events при старте создаёт топики `booking-confirmed` и `booking-cancelled`, если их ещё нет. Создание вынесено в отдельный `IHostedService` и не валит приложение при ошибке.
7. `BookingEventsConsumer` в Events читает сообщения группой `events-service`, создаёт DI-scope и вызывает application-handler.
8. Handler находит событие и уменьшает `AvailableSeats`. Если событие не найдено или мест нет, сообщение пропускается с warning в лог; offset коммитится, чтобы «плохое» сообщение не блокировало partition.

Контракт `BookingConfirmed`:

```json
{
  "bookingId": "…",
  "eventId": "…",
  "userId": "…",
  "seats": 1,
  "confirmedAt": "2026-11-29T17:23:41.958678Z"
}
```

### BookingCancelled

1. При отмене подтверждённой брони Bookings сохраняет `Cancelled` в свою БД.
2. После сохранения публикуется `BookingCancelled` с тем же ключом `EventId`.
3. Events возвращает места через `ReleaseSeats`, не превышая `TotalSeats`.
4. Отмена ещё не подтверждённой брони (`Pending`) сообщение не публикует: место в Events ещё не уменьшалось.

Контракт `BookingCancelled` содержит `bookingId`, `eventId`, `userId`, `seats`, `cancelledAt`.

### Гарантии и ограничения

- Публикация выполняется после коммита в БД, без outbox. Если публикация упала после сохранения, статус брони уже изменён, а сообщение может быть потеряно; это осознанный компромисс в рамках задания.
- Consumer работает в режиме at-least-once и коммитит offset вручную после обработки. Отдельной таблицы идемпотентности нет: при повторной доставке возможен повторный пересчёт места.
- Bookings не знает о событиях, поэтому бронь на несуществующее событие принимается, а Events логирует пропуск. Это следствие eventual consistency и запрета на синхронные вызовы.

## JWT и роли

- Токен выдаёт только Users: `POST /auth/login`.
- Events и Bookings проверяют тот же токен. Общие значения: `Jwt:Secret`, `Jwt:Issuer`, `Jwt:Audience`.
- Claims: `sub` — идентификатор пользователя, `role` — роль.
- `POST/PUT/DELETE /events` — только `Admin`.
- `GET /events` и `GET /events/{id}` — анонимные.
- Все эндпоинты броней требуют аутентификации. Владелец читает и отменяет свою бронь; `Admin` может читать и отменять любую.
- Пароли хранятся PBKDF2-HMAC-SHA256.
- Первый администратор создаётся сидингом `AdminSeed` в сервисе Users. В `docker-compose.yml` для учебного запуска задан `admin` / `AdminSecret!2026`; в реальном окружении пароль и JWT-секрет нужно переопределить.

## Быстрый запуск через Docker

Требования: Docker Desktop или Docker Engine с Compose.

```bash
docker compose up --build -d
docker compose ps
```

Поднимаются Zookeeper, Kafka, три PostgreSQL, три сервиса. Kafka и базы имеют healthcheck, сервисы ждут готовности своих зависимостей.

Проверить, что всё поднялось:

```bash
docker compose ps
curl -s http://localhost:5101/swagger/v1/swagger.json > /dev/null
curl -s http://localhost:5102/swagger/v1/swagger.json > /dev/null
curl -s http://localhost:5103/swagger/v1/swagger.json > /dev/null
```

Остановить и удалить данные:

```bash
docker compose down
docker compose down -v
```

## Сквозной сценарий

Пример для bash. Нужны `curl` и `jq`.

```bash
USERS=http://localhost:5101
EVENTS=http://localhost:5102
BOOKINGS=http://localhost:5103

# 1. Пользователь
curl -s -X POST "$USERS/auth/register" \
  -H "Content-Type: application/json" \
  -d '{"login":"alice","password":"secret123"}'

USER_TOKEN=$(curl -s -X POST "$USERS/auth/login" \
  -H "Content-Type: application/json" \
  -d '{"login":"alice","password":"secret123"}' | jq -r .accessToken)

# 2. Администратор из AdminSeed
ADMIN_TOKEN=$(curl -s -X POST "$USERS/auth/login" \
  -H "Content-Type: application/json" \
  -d '{"login":"admin","password":"AdminSecret!2026"}' | jq -r .accessToken)

# 3. Событие на 3 места
EVENT_ID=$(curl -s -X POST "$EVENTS/events" \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -d '{
    "title":"Sprint 9 event",
    "description":"Kafka flow",
    "startAt":"2030-01-10T10:00:00Z",
    "endAt":"2030-01-10T11:00:00Z",
    "totalSeats":3
  }' | jq -r .id)

# 4. Бронь
BOOKING_ID=$(curl -s -X POST "$BOOKINGS/events/$EVENT_ID/book" \
  -H "Authorization: Bearer $USER_TOKEN" | jq -r .id)

# 5. Через несколько секунд бронь Confirmed, место уменьшилось
sleep 6
curl -s "$BOOKINGS/bookings/$BOOKING_ID" -H "Authorization: Bearer $USER_TOKEN" | jq
curl -s "$EVENTS/events/$EVENT_ID" | jq '.availableSeats'

# 6. Отмена подтверждённой брони возвращает место
curl -s -X DELETE "$BOOKINGS/bookings/$BOOKING_ID" \
  -H "Authorization: Bearer $USER_TOKEN"
sleep 6
curl -s "$EVENTS/events/$EVENT_ID" | jq '.availableSeats'
```

Ожидаемое поведение: после подтверждения `availableSeats` уменьшается на 1, после отмены — возвращается. Уменьшение происходит только в Events при обработке сообщения из Kafka, а не в Bookings.

Проверить топики и группу:

```bash
docker compose exec kafka kafka-topics \
  --bootstrap-server kafka:29092 --describe --topic booking-confirmed

docker compose exec kafka kafka-consumer-groups \
  --bootstrap-server kafka:29092 --describe --group events-service
```

Логи обработки:

```bash
docker compose logs events-service | grep -E "BookingConfirmed|BookingCancelled|Ignoring"
```

## API

### Users / Auth

| Метод | Путь | Доступ | Успех | Ошибки |
|---|---|---|---|---|
| POST | `/auth/register` | анонимно | `204 No Content` | `400`, `500` |
| POST | `/auth/login` | анонимно | `200 OK` + `accessToken` | `400`, `500` |

`role` в регистрации необязателен; без него создаётся `User`. Явная роль `Admin` в теле запроса сохранена как учебное упрощение, в реальном проекте администратора должен создавать только сидинг или отдельный защищённый сценарий.

### Events

| Метод | Путь | Доступ | Успех | Ошибки |
|---|---|---|---|---|
| GET | `/events` | анонимно | `200 OK` | `400`, `500` |
| GET | `/events/{id}` | анонимно | `200 OK` | `404`, `500` |
| POST | `/events` | `Admin` | `201 Created` | `400`, `401`, `403`, `413`, `415`, `500` |
| PUT | `/events/{id}` | `Admin` | `204 No Content` | `400`, `401`, `403`, `404`, `413`, `415`, `500` |
| DELETE | `/events/{id}` | `Admin` | `204 No Content` | `401`, `403`, `404`, `500` |

Параметры `GET /events`: `title`, `from`, `to`, `page` (по умолчанию 1), `pageSize` (по умолчанию 10, максимум 100). `from > to` даёт `400`. Сортировка стабильная: `StartAt`, затем `Id`.

### Bookings

| Метод | Путь | Доступ | Успех | Ошибки |
|---|---|---|---|---|
| POST | `/events/{id}/book` | аутентификация | `202 Accepted` + `Location` | `400`, `401`, `409`, `500` |
| GET | `/bookings/{id}` | владелец или `Admin` | `200 OK` | `401`, `403`, `404`, `500` |
| DELETE | `/bookings/{id}` | владелец или `Admin` | `204 No Content` | `401`, `403`, `404`, `409`, `500` |

Маршрут создания брони сохранён прежним, но обслуживает его сервис Bookings. В Swagger сервиса Events этого маршрута нет.

Ошибки возвращаются в формате Problem Details (`application/problem+json`): `type`, `title`, `status`, `detail`, `instance`, `traceId`. Для `500` внутренние детали не раскрываются.

## Конфигурация

Основные ключи:

| Ключ | Назначение |
|---|---|
| `ConnectionStrings:DefaultConnection` | строка подключения к собственной БД сервиса |
| `Jwt:Secret`, `Jwt:Issuer`, `Jwt:Audience` | общие параметры JWT для всех трёх сервисов |
| `Jwt:LifetimeMinutes` | время жизни токена (Users) |
| `AdminSeed:Login`, `AdminSeed:Password` | сидинг администратора (Users) |
| `Kafka:BootstrapServers` | адрес брокера |
| `Kafka:ConsumerGroup` | группа потребителя Events, по умолчанию `events-service` |
| `Booking:MaxActiveBookingsPerUser` | лимит активных броней пользователя |
| `BookingProcessing:PollingInterval`, `BookingProcessing:ProcessingDelay` | параметры фоновой обработки |

Локальные значения лежат в `appsettings.json` и `appsettings.Development.json` каждого сервиса. В Docker они переопределяются переменными окружения из `docker-compose.yml`.

### Локальный запуск без Docker для сервисов

```bash
# инфраструктура
docker compose up -d users-db events-db bookings-db kafka zookeeper

# три процесса в отдельных терминалах
dotnet run --project src/Services/Users/MiddleCsharp.Users.Presentation
dotnet run --project src/Services/Events/MiddleCsharp.Events.Presentation
dotnet run --project src/Services/Bookings/MiddleCsharp.Bookings.Presentation
```

Локальные порты: `5101`, `5102`, `5103`. Kafka доступна на `localhost:9092`.

## Миграции

Инструмент `dotnet-ef` зафиксирован в `.config/dotnet-tools.json`:

```bash
dotnet tool restore
```

Создать миграцию для конкретного сервиса:

```bash
dotnet ef migrations add <Name> \
  --project src/Services/Users/MiddleCsharp.Users.Infrastructure \
  --output-dir Migrations

dotnet ef migrations add <Name> \
  --project src/Services/Events/MiddleCsharp.Events.Infrastructure \
  --output-dir Migrations

dotnet ef migrations add <Name> \
  --project src/Services/Bookings/MiddleCsharp.Bookings.Infrastructure \
  --output-dir Migrations
```

При старте каждый сервис применяет свои миграции через `MigrateAsync()`. `EnsureCreated()` не используется.

## Тесты

```bash
dotnet build
dotnet test
```

- `MiddleCsharp.Contracts.Tests` — константы топиков и JSON round-trip контрактов;
- `MiddleCsharp.Users.Tests` — домен, сервис пользователей, PBKDF2, JWT, сидинг, HTTP-края `/auth`;
- `MiddleCsharp.Events.Tests` — домен события, CRUD/фильтры/пагинация, handler `BookingConfirmed`/`BookingCancelled`, HTTP-авторизация;
- `MiddleCsharp.Bookings.Tests` — домен брони, создание/отмена/лимит, `BookingProcessor` и публикация, HTTP-края;
- `MiddleCsharp.IntegrationTests` — PostgreSQL в Testcontainers, три отдельные БД, репозитории, миграции и проверка схемы через `information_schema`.

Интеграционные тесты поднимают Docker-контейнер, поэтому для полного `dotnet test` Docker должен быть запущен. Только быстрые тесты:

```bash
dotnet test tests/MiddleCsharp.Users.Tests/MiddleCsharp.Users.Tests.csproj
dotnet test tests/MiddleCsharp.Events.Tests/MiddleCsharp.Events.Tests.csproj
dotnet test tests/MiddleCsharp.Bookings.Tests/MiddleCsharp.Bookings.Tests.csproj
```

## Принятые решения девятого спринта

- **Три сервиса, три БД, никаких общих таблиц.** Связь между сервисами — только `UserId`/`EventId` и сообщения Kafka.
- **Общий контракт в `MiddleCsharp.Contracts`.** Издатель и подписчик используют один тип и одну константу топика.
- **Kafka-издатель — singleton.** `KafkaBookingEventPublisher` создаёт `IProducer` один раз, задаёт ключ `EventId` и освобождает продюсера при остановке.
- **Kafka-подписчик — `BackgroundService`.** Блокирующий `Consume` вынесен в фоновый цикл, на каждое сообщение создаётся DI-scope, чтобы использовать scoped `DbContext` и репозитории.
- **Топики создаёт Events.** Отдельный `IHostedService` через `AdminClient` создаёт `booking-confirmed` и `booking-cancelled`; ошибка создания логируется и не останавливает сервис.
- **Публикация после сохранения.** Сначала `SaveChangesAsync`, затем Kafka; outbox и идемпотентность consumer'а оставлены вне рамок.
- **Общий JWT.** Секрет, издатель и аудитория одинаковые; Users подписывает, Events и Bookings проверяют.
- **Свои HTTP-слои у каждого сервиса.** Middleware ошибок, Problem Details, Swagger и JWT-настройка продублированы осознанно, чтобы сервисы не делили общий код кроме контрактов.
- **Тесты без Kafka Testcontainers.** Контракты и handler проверяются юнит-тестами, сквозной сценарий — вручную в compose.

## Осознанно вне рамок

- outbox и гарантированная доставка при падении после коммита;
- таблица идемпотентности consumer'а;
- локальная проекция событий в Bookings и проверки существования/старта/мест при создании брони;
- несколько экземпляров сервисов и распределённые блокировки;
- изменение ёмкости через `PUT`;
- `DateTimeOffset`, аутентификация через внешний identity provider;
- автоматические Kafka-тесты через Testcontainers.
