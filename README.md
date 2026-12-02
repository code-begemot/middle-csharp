# Middle C# — Events & Bookings Microservices

Репозиторий: <https://github.com/code-begemot/middle-csharp>.

Учебный проект: монолит разделён на три независимых сервиса, каждый со своей базой PostgreSQL. Сервисы общаются только через Apache Kafka, прямых HTTP-вызовов между ними нет. JWT-токен выдаёт сервис Users, а Events и Bookings проверяют его по общим секрету, издателю и аудитории. Сервис Events кеширует событие по идентификатору и топ-10 популярных событий в Redis. Для наблюдаемости подключены OpenTelemetry, Prometheus, Jaeger, Grafana и Serilog.

## Состав системы

| Компонент | Назначение | Порт на хосте | База |
|---|---|---|---|
| `users-service` | регистрация, логин, пароли, выдача JWT, сидинг администратора | `5101` | `users-db`, БД `usersdb`, порт `5433` |
| `events-service` | CRUD событий, учёт мест, подписка на `booking-confirmed`/`booking-cancelled`, публикация `booking-rejected` | `5102` | `events-db`, БД `eventsdb`, порт `5434` |
| `bookings-service` | создание и отмена броней, фоновая обработка, публикация в Kafka, подписка на `booking-rejected` | `5103` | `bookings-db`, БД `bookingsdb`, порт `5435` |
| `zookeeper` | координация Kafka | `2181` | — |
| `kafka` | брокер сообщений | `9092` | — |
| `redis` | кеш событий и топа-10 сервиса Events | `6379` | — |
| `prometheus` | сбор метрик `/metrics` трёх сервисов | `9090` | — |
| `jaeger` | приём OTLP-трейсов и UI; OTLP gRPC на `4317` | `16686` | — |
| `grafana` | дашборд поверх Prometheus | `3000` | — |

Swagger:

- Users: `http://localhost:5101/swagger`
- Events: `http://localhost:5102/swagger`
- Bookings: `http://localhost:5103/swagger`

Метрики сервисов:

- Users: `http://localhost:5101/metrics`
- Events: `http://localhost:5102/metrics`
- Bookings: `http://localhost:5103/metrics`

## Структура решения

```text
docker-compose.yml                       # сервисы, Prometheus, Jaeger, Grafana
prometheus.yml                           # scrape-конфиг Prometheus
grafana/
  provisioning/                          # datasource Prometheus и provider дашбордов
  dashboards/middle-csharp-observability.json
src/
  Shared/
    MiddleCsharp.Contracts/              # BookingConfirmed, BookingCancelled, BookingRejected, имена топиков
    MiddleCsharp.Observability/          # Serilog, OpenTelemetry, /metrics и request-логи для всех сервисов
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
- **Infrastructure** — EF Core, репозитории, миграции, Kafka, Redis-кеш;
- **Presentation** — контроллеры, JWT, Problem Details, Swagger, composition root.

Абстракция кеша (`ICacheService`) лежит в Application, реализация на StackExchange.Redis — в Infrastructure сервиса Events. Application не знает про Redis.

`MiddleCsharp.Contracts` — единственный общий проект. В нём лежат контракт сообщений и константы топиков; внутренние детали сервисов туда не попадают.

## Разделение данных

- `usersdb.users` — только пользователи;
- `eventsdb.events` — только события и количество мест;
- `eventsdb.booking_reservations` — идемпотентная проекция броней, применённых к событиям. Статусы: `Reserved`, `Rejected`, `Released`, `Cancelled` (отмена пришла раньше подтверждения). Внешнего ключа на `events` нет: запись `Rejected` хранится и для несуществующего события;
- `bookingsdb.bookings` — только брони;
- `bookingsdb.outbox_messages` — transactional outbox: топик, ключ, payload и отметка публикации.

Навигационных свойств между сущностями разных сервисов нет. В `bookings` хранятся `event_id` и `user_id` как обычные GUID, внешних ключей на чужие базы нет. У каждого сервиса свои миграции EF Core, которые применяются при старте: `InitialCreate` в Users, `InitialCreate` + `AddOutbox` в Bookings, `InitialCreate` + `AddBookingReservations` + `DropBookingReservationEventForeignKey` в Events.

## Поток сообщений

Топики: `booking-confirmed`, `booking-cancelled`, `booking-rejected`. Все три создаёт
сервис Events при старте; при ошибке создание повторяется с backoff, поэтому сервис
восстанавливается сам, если брокер был недоступен. Ключ сообщения — `EventId`, поэтому
сообщения одного события попадают в один partition **своего топика**. Kafka не даёт
порядка между разными топиками: `BookingConfirmed` и `BookingCancelled` могут быть
доставлены в любом порядке. Оба сценария обработаны идемпотентно — см. ниже.

### BookingConfirmed

1. Клиент вызывает `POST /events/{eventId}/book` в сервисе Bookings. Bookings не проверяет существование события и не уменьшает места: он отвечает только за брони.
2. Бронь сохраняется в `bookingsdb` со статусом `Pending`.
3. `BookingProcessingService` периодически находит `Pending`-брони, выдерживает задержку и вызывает `BookingProcessor`.
4. `BookingProcessor` под process-wide lock переводит бронь в `Confirmed` и в той же транзакции добавляет `BookingConfirmed` в `outbox_messages`. Блокировка защищает только транзакцию; Kafka в ней не участвует.
5. **После коммита** `OutboxPublishService` забирает неопубликованные строки в порядке `id` и публикует их в `booking-confirmed`; после подтверждения брокера строка получает `published_at`.
6. `BookingEventsConsumer` в Events читает сообщения группой `events-service`, создаёт DI-scope и вызывает application-handler.
7. Handler находит событие и уменьшает `AvailableSeats`. Результат фиксируется в таблице `booking_reservations` (`booking_id` — первичный ключ), поэтому повторная доставка того же сообщения не списывает место второй раз.
8. Если событие не найдено, мест не хватает или producer прислал некорректное число мест, создаётся запись `Rejected` и публикуется `BookingRejected`; бронь в Bookings перестаёт быть подтверждённой.
9. Если `BookingRejected` опубликовать не удалось, исключение уходит в consumer: offset не коммитится, сообщение доставляется повторно, а handler находит сохранённый `Rejected` и публикует отказ ещё раз. Bookings пропускает повторный отказ — бронь уже `Rejected`.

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

### BookingRejected

1. Events публикует `BookingRejected`, когда `BookingConfirmed` не удалось применить: события нет или не хватает мест.
2. Bookings читает этот топик группой `bookings-service`, создаёт DI-scope и переводит бронь из `Pending` или `Confirmed` в `Rejected`.
3. Повторная доставка безопасна: бронь в другом статусе (`Rejected`, `Cancelled`) пропускается.
4. Если публикация отказа не удалась после записи `Rejected`, consumer повторяет обработку до 5 раз (см. «Гарантии и ограничения»). Если брокер недоступен все 5 попыток, offset коммитится с ошибкой в лог, и бронь остаётся `Confirmed`; собственного outbox у сервиса Events нет, поэтому этот край остаётся ограничением.

Контракт `BookingRejected` содержит `bookingId`, `eventId`, `reason`, `rejectedAt`.

### BookingCancelled

1. При отмене подтверждённой брони Bookings сохраняет `Cancelled` в свою БД и в той же транзакции ставит `BookingCancelled` в `outbox_messages`.
2. `OutboxPublishService` публикует сообщение с тем же ключом `EventId` после коммита.
3. Events возвращает места только если в `booking_reservations` есть запись `Reserved`: `ReleaseSeats` вызывается с сохранённым количеством мест, запись переходит в `Released`.
4. Если записи ещё нет (подтверждение ещё не пришло или отмена обогнала его), Events сохраняет отмену как `Cancelled`. Позднее `BookingConfirmed` для этой брони видит существующую запись и место **не** занимает. Это закрывает отсутствие порядка между топиками: отмена может быть доставлена раньше подтверждения.
5. Повторная отмена не возвращает место второй раз. Отмена брони, по которой место не резервировалось (отказ), ничего не меняет. Отмена ещё не подтверждённой брони (`Pending`) сообщение не публикует.

Контракт `BookingCancelled` содержит `bookingId`, `eventId`, `userId`, `seats`, `cancelledAt`.

### Гарантии и ограничения

- Публикация идёт через transactional outbox. `bookings` и `outbox_messages` меняются одной транзакцией, поэтому подтверждённая или отменённая бронь всегда имеет сообщение в очереди. `OutboxPublishService` доставляет его после коммита; при недоступном брокере строка остаётся неопубликованной и повторяется на следующем опросе. Доставка at-least-once: падение между публикацией и записью `published_at` даёт дубль, а consumer-ы идемпотентны.
- Consumer работает в режиме at-least-once и коммитит offset вручную только после успешной обработки. Обработка идемпотентна: повторная доставка `BookingConfirmed` не списывает место второй раз, повторная `BookingCancelled` не возвращает его второй раз, а отмена, пришедшая раньше подтверждения, блокирует поздний резерв.
- Транзиентная ошибка обработчика (например, недоступна БД) не теряет сообщение: offset не коммитится, consumer делает `Seek` на тот же offset и повторяет обработку до 5 раз, после чего коммитит с ошибкой в лог. Битое JSON-сообщение пропускается сразу, чтобы не блокировать partition.
- Kafka не участвует в критической секции Bookings: пока брокер недоступен, outbox копит строки, а создание и отмена броней продолжают работать. Publisher доставляет строки в порядке `id`, поэтому «отравленное» сообщение задерживает очередь, пока не будет опубликовано; DLQ нет.
- Bookings не знает о событиях, поэтому бронь на несуществующее событие или на событие без мест сначала принимается. Дальше Events публикует `BookingRejected`, и бронь переходит в `Rejected` — подтверждённая бронь без места не остаётся.

## JWT и роли

- Токен выдаёт только Users: `POST /auth/login`.
- Events и Bookings проверяют тот же токен. Общие значения: `Jwt:Secret`, `Jwt:Issuer`, `Jwt:Audience`.
- Claims: `sub` — идентификатор пользователя, `role` — роль.
- В Swagger сервиса Users схема `Bearer` объявлена для единообразия, но ни одна операция токена не требует: сервис только выдаёт токены.
- `POST/PUT/DELETE /events` — только `Admin`.
- `GET /events` и `GET /events/{id}` — анонимные.
- Все эндпоинты броней требуют аутентификации. Владелец читает и отменяет свою бронь; `Admin` может читать и отменять любую.
- Пароли хранятся PBKDF2-HMAC-SHA256.
- Первый администратор создаётся сидингом `AdminSeed` в сервисе Users. Логин задан в `docker-compose.yml` (`admin`), а пароль берётся из `ADMIN_SEED_PASSWORD` в `.env`; JWT-секрет — из `JWT_SECRET`. В репозитории лежит только образец `.env.example` с placeholder-значениями.

## Быстрый запуск через Docker

Требования: Docker Desktop или Docker Engine с Compose.

Перед первым запуском скопируйте образец окружения и замените значения:

```bash
cp .env.example .env
```

`docker-compose.yml` читает `JWT_SECRET`, `ADMIN_SEED_PASSWORD` и `POSTGRES_PASSWORD` из `.env`. Файл `.env` в `.gitignore`; если его нет, `docker compose` остановится с сообщением о недостающей переменной, а не запустится с паролем из репозитория.

Если базы уже созданы предыдущим запуском, их пароль остался прежним: либо оставьте в `.env` `POSTGRES_PASSWORD=postgres`, либо пересоздайте данные командой `docker compose down -v`.

```bash
docker compose up --build -d
docker compose ps
```

Поднимаются Zookeeper, Kafka, три PostgreSQL, три сервиса, а также Prometheus, Jaeger и Grafana. Kafka и базы имеют healthcheck, сервисы ждут готовности своих зависимостей.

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

## Наблюдаемость

В каждом сервисе подключены OpenTelemetry SDK и Serilog, а конфигурация вынесена в общий проект `src/Shared/MiddleCsharp.Observability`. В `docker-compose.yml` добавлены Prometheus, Jaeger и Grafana.

| Инструмент | Назначение | Адрес и доступ |
|---|---|---|
| Prometheus | сбор метрик `/metrics` трёх сервисов | `http://localhost:9090` |
| Jaeger | приём OTLP-трейсов, поиск и просмотр трейсов | `http://localhost:16686`; OTLP gRPC `localhost:4317` |
| Grafana | дашборд по метрикам Prometheus | `http://localhost:3000`, логин `admin`, пароль `admin` (или `GRAFANA_ADMIN_PASSWORD` из `.env`) |
| Prometheus метрики Users | Prometheus text format | `http://localhost:5101/metrics` |
| Prometheus метрики Events | Prometheus text format | `http://localhost:5102/metrics` |
| Prometheus метрики Bookings | Prometheus text format | `http://localhost:5103/metrics` |

### Что собирается

- **Трейсы.** Входящие HTTP-запросы (`AddAspNetCoreInstrumentation`), исходящие HTTP-запросы (`AddHttpClientInstrumentation`) и SQL-запросы EF Core (`AddEntityFrameworkCoreInstrumentation`). Экспорт — OTLP gRPC в Jaeger. Имена ресурсов: `users-service`, `events-service`, `bookings-service`. В SQL-спанах заполняется `db.statement`, поэтому запрос виден в Jaeger.
- **Метрики.** ASP.NET Core: гистограмма `http_server_request_duration_seconds` (в Prometheus это серии `_bucket`, `_sum` и `_count`; отдельной серии с именем без суффикса нет), `http_server_active_requests` и label `http_response_status_code` на метриках запросов. Рантайм .NET: `dotnet_gc_last_collection_heap_size_bytes`, `dotnet_thread_pool_thread_count` и остальные `dotnet_*`. Экспорт — Prometheus по `/metrics`; атрибут ресурса `service.name` добавлен как label `service_name`.
- **Логи.** Serilog с `CompactJsonFormatter`: каждая строка — самостоятельный JSON-объект с `@t` (время), `@mt` (сообщение), `@r` (отформатированные значения шаблона), `SourceContext` и `service_name`. Поле `@l` пишется только для уровней кроме `Information`, поэтому у обычного request-лога его нет. HTTP-запросы логируются через `UseSerilogRequestLogging`, который получает логгер текущего хоста из DI; `Enrich.FromLogContext` добавляет `RequestId` и `ConnectionId` из scope ASP.NET Core, а `CompactJsonFormatter` — `@tr` и `@sp` при активном трейсе. По `@tr`/`@sp` строка журнала ищется в Jaeger, по `RequestId` — в журнале. Обращения к `/metrics` выводятся на уровне `Debug` и отфильтровываются минимальным уровнем `Information`, поэтому не засоряют журнал. Пример реальной строки:

  ```json
  {"@t":"2026-12-01T18:53:52.8420111Z","@mt":"HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms","@r":["567.1468"],"@tr":"0816d8f06c52fabf2b0afe80b2a51707","@sp":"07d9d1ba7662da6e","RequestMethod":"GET","RequestPath":"/events","StatusCode":200,"Elapsed":567.146758,"SourceContext":"Serilog.AspNetCore.RequestLoggingMiddleware","RequestId":"0HNQFRHM5JA1A:00000001","ConnectionId":"0HNQFRHM5JA1A","service_name":"events-service"}
  ```

### Запуск и проверка

Стек мониторинга поднимается вместе с сервисами:

```bash
docker compose up --build -d
```

Grafana настраивается через provisioning, без ручных кликов: datasource Prometheus (`http://prometheus:9090`) и дашборд `Middle C# — Service Observability` из `grafana/dashboards/middle-csharp-observability.json`. Файлы провижининга лежат в `grafana/provisioning/`. Дашборд лежит в папке `Middle C#`; `allowUiUpdates` выключен, поэтому в UI он только для чтения — источник истины это JSON в репозитории.

После `docker compose up` Prometheus первые 15–30 секунд может показывать цели `DOWN`: сервисы применяют миграции и подключаются к Kafka и Redis. Дождитесь следующего скрейпа или обновите страницу Targets.

Проверка:

```bash
# Метрики сервиса в формате Prometheus
curl -s http://localhost:5102/metrics | grep -E '^http_server_(request_duration_seconds_count|active_requests)'

# Все три job в Prometheus должны быть UP
curl -s http://localhost:9090/api/v1/targets \
  | jq '.data.activeTargets[] | {job: .labels.job, health}'

# Список сервисов в Jaeger
curl -s http://localhost:16686/api/services | jq

# Трейсы Events с HTTP- и SQL-спанами
curl -s "http://localhost:16686/api/traces?service=events-service&limit=20&lookback=1h" \
  | jq '.data[].spans[] | {operationName, tags}'

# Логи: каждая строка — JSON
docker compose logs events-service --tail 5
```

Дашборд содержит throughput (RPS), latency p50/p95/p99, error rate 5xx, active requests, распределение запросов по статус-кодам и метрики рантайма .NET (GC heap, thread pool). Переменная `Service` фильтрует панели по одному сервису.

Для локального `dotnet run` поднимите только Jaeger:

```bash
docker compose up -d jaeger
```

`Otlp:Endpoint` в `appsettings.json` указывает на `http://localhost:4317`. В Docker он переопределяется переменной `Otlp__Endpoint=http://jaeger:4317`.

`/metrics` намеренно открыт без JWT, как и Swagger: это локальный учебный стенд. В продакшене эндпоинт закрывают сетевой политикой или выносят на отдельный порт.

## Сквозной сценарий

Пример для bash. Нужны `curl` и `jq`.

```bash
set -a; source .env; set +a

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
  -d "{\"login\":\"admin\",\"password\":\"$ADMIN_SEED_PASSWORD\"}" | jq -r .accessToken)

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

`role` в регистрации не принимается: тело может содержать любые лишние поля, но новая учётная запись всегда получает роль `User`. Администратор создаётся только сидингом `AdminSeed` — иначе любой мог бы выдать себе права на управление событиями.

### Events

| Метод | Путь | Доступ | Успех | Ошибки |
|---|---|---|---|---|
| GET | `/events` | анонимно | `200 OK` | `400`, `500` |
| GET | `/events/top` | анонимно | `200 OK` | `500` |
| GET | `/events/{id}` | анонимно | `200 OK` | `404`, `500` |
| POST | `/events` | `Admin` | `201 Created` | `400`, `401`, `403`, `413`, `415`, `500` |
| PUT | `/events/{id}` | `Admin` | `204 No Content` | `400`, `401`, `403`, `404`, `413`, `415`, `500` |
| DELETE | `/events/{id}` | `Admin` | `204 No Content` | `401`, `403`, `404`, `500` |

Параметры `GET /events`: `title`, `from`, `to`, `page` (по умолчанию 1), `pageSize` (по умолчанию 10, максимум 100). `from > to` даёт `400`. Сортировка стабильная: `StartAt`, затем `Id`.

`GET /events/top` возвращает до 10 событий, отсортированных по убыванию доли проданных мест: `(totalSeats - availableSeats) / totalSeats`. При равной доле порядок стабилизируется по `StartAt`, затем по `Id`. В топ входят все события с `totalSeats > 0`, включая прошедшие и события без проданных мест; доля считается на лету, поэтому на холодном кеше это полный проход по таблице. Ответ кешируется под ключом `events:top10`.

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
| `ConnectionStrings:DefaultConnection` | строка подключения к собственной БД сервиса; пароль задаётся через переменную окружения |
| `Jwt:Secret`, `Jwt:Issuer`, `Jwt:Audience` | общие параметры JWT для всех трёх сервисов |
| `Jwt:LifetimeMinutes` | время жизни токена (Users) |
| `AdminSeed:Login`, `AdminSeed:Password` | сидинг администратора (Users) |
| `Kafka:BootstrapServers` | адрес брокера |
| `Kafka:ConsumerGroup` | группа потребителя: `events-service` для Events, `bookings-service` для Bookings |
| `Redis:ConnectionString` | строка подключения к Redis; в Docker — `redis:6379`, локально — `localhost:6379` |
| `Cache:EventTtl`, `Cache:TopEventsTtl` | TTL кеша события по id и топа-10 |
| `Booking:MaxActiveBookingsPerUser` | лимит активных броней пользователя |
| `BookingProcessing:PollingInterval`, `BookingProcessing:ProcessingDelay` | параметры фоновой обработки |
| `Outbox:PollingInterval`, `Outbox:BatchSize` | параметры публикации transactional outbox |

Локальные несекретные значения лежат в `appsettings.json` и `appsettings.Development.json` каждого сервиса. Строка подключения в `appsettings.json` содержит хост, порт, базу и пользователя, но не пароль: он передаётся только через `ConnectionStrings__DefaultConnection` (локальный запуск и design-time) либо через переменные `docker-compose.yml`, которые берут значения из `.env` (образец — `.env.example`): `JWT_SECRET`, `ADMIN_SEED_PASSWORD`, `POSTGRES_PASSWORD`. Реальные секреты в репозиторий не попадают.

### Локальный запуск без Docker для сервисов

```bash
# инфраструктура
docker compose up -d users-db events-db bookings-db kafka zookeeper redis

# пароль баз из .env должен быть доступен в текущем терминале
set -a; . ./.env; set +a

# три процесса в отдельных терминалах
dotnet run --project src/Services/Users/MiddleCsharp.Users.Presentation
dotnet run --project src/Services/Events/MiddleCsharp.Events.Presentation
dotnet run --project src/Services/Bookings/MiddleCsharp.Bookings.Presentation
```

В `appsettings.json` строка подключения хранится без пароля. Перед запуском каждого процесса задайте полную строку; порт и база у каждого сервиса свои:

```bash
# Users
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5433;Database=usersdb;Username=postgres;Password=$POSTGRES_PASSWORD"

# Events
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5434;Database=eventsdb;Username=postgres;Password=$POSTGRES_PASSWORD"

# Bookings
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5435;Database=bookingsdb;Username=postgres;Password=$POSTGRES_PASSWORD"
```

В PowerShell то же значение задаётся через `$env:ConnectionStrings__DefaultConnection = "..."`.

Локальные порты: `5101`, `5102`, `5103`. Kafka доступна на `localhost:9092`, Redis — на `localhost:6379`. В Docker сервис Events получает `Redis__ConnectionString=redis:6379`.

Для локального запуска администратора задайте пароль сидинга (не короче 12 символов),
иначе Users стартует без администратора и создать событие будет некому:

```bash
AdminSeed__Password='<пароль не короче 12 символов>' \
  dotnet run --project src/Services/Users/MiddleCsharp.Users.Presentation
```

## Кеширование

Redis подключён к сервису Events. Используется паттерн **Cache-Aside**: чтение сначала проверяет кеш, при промахе идёт в PostgreSQL и записывает результат в Redis. База данных остаётся источником истины, кеш — только ускорителем.

| Что кешируется | Ключ | TTL по умолчанию | Когда обновляется |
|---|---|---|---|
| Событие для `GET /events/{id}` | `event:{id}` | 5 минут (`Cache:EventTtl`) | инвалидируется после `PUT`, `DELETE` и изменения мест из Kafka |
| Топ-10 событий для `GET /events/top` | `events:top10` | 1 минута (`Cache:TopEventsTtl`) | только по TTL |

Кешируются DTO (`EventResponse`), а не доменные сущности и не EF-объекты. Так в Redis не попадают навигационные свойства, трекер изменений и внутренние детали персистентности.

### Почему выбрана инвалидация, а не обновление при записи

Для `event:{id}` после успешного `SaveChangesAsync` ключ удаляется. Следующий читающий запрос промахнётся, прочитает актуальную строку из БД и прогреет кеш заново.

Инвалидация выбрана потому, что:

- у данных остаётся один источник истины — PostgreSQL;
- не нужно повторять маппинг и сериализацию в сценариях записи;
- нет риска записать в кеш состояние, которое ещё не закоммичено;
- логика записи проще: `save → remove`, без отдельной ветки обновления.

Порядок операций везде один: **сначала БД, потом кеш**. Если процесс упадёт между шагами, база останется актуальной, а кеш либо будет отсутствовать, либо устареет не дольше TTL. Инвалидация никогда не выполняется до `SaveChangesAsync`.

### Почему топ-10 живёт только по TTL

Топ — рейтинговый агрегат. Он меняется при каждом подтверждении брони, и удалять `events:top10` на каждое сообщение Kafka было бы лишней нагрузкой. Небольшое устаревание виджета допустимо, поэтому TTL в 1 минуту ограничивает его сверху. Событие по id, наоборот, показывается на странице события, где устаревшие `availableSeats` заметнее, поэтому там TTL больше, но есть явная инвалидация.

### Kafka

`BookingConfirmed` и `BookingCancelled` меняют `AvailableSeats` события. После успешного сохранения изменений обработчик удаляет `event:{eventId}`. При повторной доставке, отказе или tombstone, когда данные события не менялись, инвалидации нет. Топ-10 при бронировании не инвалидируется — он обновляется по TTL.

### Недоступный Redis

Клиент создаётся с `AbortOnConnectFail = false` и `BacklogPolicy = FailFast`, а таймауты подключения и операций ограничены двумя секундами. Ошибки чтения, записи и удаления логируются как warning и не пробрасываются в API: запрос идёт в PostgreSQL и обслуживается как обычно. Для известных ошибок подключения и таймаута пишется одна строка с причиной, без стектрейса, чтобы недоступный Redis не заливал лог. Сервис запускается и работает при недоступном Redis; после его возвращения кеш снова прогревается. Это поведение закреплено тестами `RedisCacheTests` и `EventsWithoutRedisTests`.

### Проверка кеша вручную

```bash
# значение и оставшийся TTL события
docker compose exec redis redis-cli GET event:<id>
docker compose exec redis redis-cli TTL event:<id>

# топ-10
docker compose exec redis redis-cli GET events:top10

# все ключи событий
docker compose exec redis redis-cli --scan --pattern 'event:*'
```

Значения хранятся в JSON. После `PUT`/`DELETE` события ключ `event:{id}` должен исчезнуть; после подтверждения или отмены брони — тоже. Ключ `events:top10` исчезает только по истечении TTL.

### Границы

- cache stampede и одновременные промахи не координируются: несколько запросов могут сходить в БД и записать один и тот же ключ;
- возможна гонка cache-aside: читатель, прочитавший старую строку до коммита, может записать её в кеш уже после инвалидации. Тогда устаревшее событие живёт не дольше `Cache:EventTtl`; ключи не версионируются, поэтому это осознанно принятый компромисс;
- топ-10 может показывать удалённое или изменённое событие до истечения TTL;
- при падении между коммитом БД и удалением ключа устаревшее событие живёт не дольше `Cache:EventTtl`;
- кеш не переживает перезапуск Redis: после старта он пуст, данные прогреваются из БД;
- `CancellationToken` проверяется перед обращением к Redis, но не передаётся в `StringGetAsync`/`StringSetAsync`/`KeyDeleteAsync`: в StackExchange.Redis нет перегрузок с токеном. Отмена во время уже начавшегося вызова не наблюдается, ожидание ограничено `AsyncTimeout` в 2 секунды.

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

Пароль в строке подключения не хранится, поэтому командам, которым нужно соединение с БД (например, `dotnet ef database update`), задайте `ConnectionStrings__DefaultConnection` с паролем. Для `dotnet ef migrations add` соединение не требуется.

## Тесты

```bash
dotnet build
dotnet test
```

- `MiddleCsharp.Contracts.Tests` — константы топиков и JSON round-trip контрактов;
- `MiddleCsharp.Users.Tests` — домен, сервис пользователей, PBKDF2, JWT, сидинг, HTTP-края `/auth` (включая игнорирование `role` из регистрации), middleware ошибок, `/metrics` в Prometheus-формате;
- `MiddleCsharp.Events.Tests` — домен события, CRUD/фильтры/пагинация, кеширование (попадание, промах, TTL, инвалидация при CRUD и Kafka-событиях, работа при недоступном Redis), идемпотентный handler `BookingConfirmed`/`BookingCancelled`/`BookingRejected` (включая отмену до подтверждения и повторную публикацию отказа), HTTP-авторизация, `GET /events/top`, middleware ошибок, `/metrics`;
- `MiddleCsharp.Bookings.Tests` — домен брони, создание/отмена/лимит, `BookingProcessor`, outbox worker и публикация, обработка `BookingRejected`, HTTP-края, middleware ошибок, `/metrics`;
- `MiddleCsharp.IntegrationTests` — PostgreSQL в Testcontainers, три отдельные БД, репозитории (включая сортировку топ-10 по проценту продаж), `booking_reservations` (включая отказ по неизвестному событию и идемпотентность на реальных ограничениях PostgreSQL), `outbox_messages`, миграции и проверка схемы через `information_schema`; Redis в Testcontainers — реальные запись, чтение, удаление и TTL `RedisCache`.

Тесты `/metrics` проверяют не только заголовок и статус: в теле есть `http_server_request_duration_seconds_count`, `http_server_request_duration_seconds_bucket`, `http_server_active_requests`, label `http_response_status_code`, `dotnet_gc_last_collection_heap_size_bytes`, `dotnet_thread_pool_thread_count` и label `service_name` с именем сервиса именно в серии `http_server_request_duration_seconds_count{...}`. Это ровно те имена, на которые опираются запросы панелей дашборда, поэтому переименование инструмента или потеря метки уронят `dotnet test`, а не оставят панель пустой. Отдельные тесты поднимают хост с Serilog-sink и проверяют, что HTTP-запрос действительно пишет request-событие с `RequestMethod`, `StatusCode` и `service_name`.

Интеграционные тесты поднимают Docker-контейнер, поэтому для полного `dotnet test` Docker должен быть запущен. Только быстрые тесты:

```bash
dotnet test tests/MiddleCsharp.Users.Tests/MiddleCsharp.Users.Tests.csproj
dotnet test tests/MiddleCsharp.Events.Tests/MiddleCsharp.Events.Tests.csproj
dotnet test tests/MiddleCsharp.Bookings.Tests/MiddleCsharp.Bookings.Tests.csproj
```

## Принятые решения девятого спринта

- **Три сервиса, три БД, никаких общих таблиц.** Связь между сервисами — только `UserId`/`EventId` и сообщения Kafka.
- **Общий контракт в `MiddleCsharp.Contracts`.** Издатель и подписчик используют один тип и одну константу топика.
- **Kafka-издатель — singleton.** `KafkaBookingEventPublisher` и `KafkaBookingRejectedPublisher` создают `IProducer` один раз и освобождают продюсера при остановке. Ключ `EventId` хранится в строке outbox и передаётся издателю, поэтому сообщения одного события попадают в один partition.
- **Kafka-подписчик — `BackgroundService`.** Блокирующий `Consume` вынесен в фоновый цикл, на каждое сообщение создаётся DI-scope, чтобы использовать scoped `DbContext` и репозитории. Offset коммитится только после успешной обработки, транзиентные ошибки повторяются с `Seek` до 5 раз.
- **Топики создаёт Events.** Отдельный `BackgroundService` через `AdminClient` создаёт `booking-confirmed`, `booking-cancelled` и `booking-rejected`; при ошибке попытка повторяется с backoff до успеха.
- **Transactional outbox в Bookings.** Смена статуса брони и строка `outbox_messages` сохраняются одним `SaveChangesAsync`. `OutboxPublishService` публикует строки в порядке `id` и ставит `published_at` только после подтверждения брокера. Это даёт at-least-once и убирает Kafka из критической секции: недоступный брокер больше не задерживает создание и отмену броней и не теряет подтверждение после коммита. Порядок между топиками по-прежнему не гарантирован, поэтому позднее подтверждение отсекает tombstone `Cancelled` в Events.
- **Идемпотентность через `booking_reservations`.** Events по `BookingId` хранит результат применения брони (`Reserved`/`Rejected`/`Released`/`Cancelled`). Повторное `BookingConfirmed` не списывает место, повторное `BookingCancelled` не возвращает его. Внешнего ключа на `events` нет, поэтому `Rejected` и `Cancelled` сохраняются и для несуществующего события.
- **Отмена до подтверждения — не гонка, а tombstone.** `BookingConfirmed` и `BookingCancelled` идут в разных топиках, и Kafka не гарантирует порядок между ними. Если отмена пришла первой, Events пишет запись `Cancelled`; позднее подтверждение видит её и не занимает место. Без этого место осталось бы занятым навсегда, потому что повторной отмены уже не будет.
- **Повторная публикация отказа.** Если `BookingRejected` не удалось опубликовать, исключение возвращается в consumer. Повторная доставка `BookingConfirmed` находит сохранённый `Rejected` и публикует отказ ещё раз; Bookings такой дубль пропускает.
- **Компенсация отказа через `BookingRejected`.** Когда Events не может применить бронь, он публикует отказ, а Bookings переводит бронь в `Rejected`; подтверждённая бронь без места не остаётся.
- **Общий JWT.** Секрет, издатель и аудитория одинаковые; Users подписывает, Events и Bookings проверяют.
- **Свои HTTP-слои у каждого сервиса.** Middleware ошибок, Problem Details, Swagger и JWT-настройка продублированы осознанно, чтобы сервисы не делили общий код кроме контрактов.
- **Тесты без Kafka Testcontainers.** Контракты, handler, outbox worker и репозиторий outbox проверяются юнит- и интеграционными тестами на PostgreSQL; сквозной сценарий — вручную в compose.

## Принятые решения десятого спринта

- **Кеш за интерфейсом `ICacheService`.** Application не зависит от StackExchange.Redis; Redis-реализация и подключение живут в Infrastructure.
- **Cache-Aside для двух сценариев.** `GET /events/{id}` и `GET /events/top` сначала читают кеш, при промахе идут в репозиторий и записывают результат с TTL.
- **Инвалидация после записи.** `PUT` и `DELETE` удаляют `event:{id}` только после успешного `SaveChangesAsync`; следующий читающий запрос прогревает ключ.
- **Топ-10 только по TTL.** Рейтинговый агрегат допускает небольшое устаревание; инвалидация на каждую бронь была бы избыточной.
- **Kafka-обработчик инвалидирует событие.** `BookingConfirmed` и `BookingCancelled` меняют `AvailableSeats`, поэтому удаляют `event:{eventId}` после сохранения.
- **Кешируются DTO.** В Redis попадает `EventResponse`, а не доменная сущность и не EF-объект.
- **Redis-клиент — singleton.** `IConnectionMultiplexer` создаётся один раз и переиспользуется; `AbortOnConnectFail = false` позволяет сервису стартовать при недоступном Redis.
- **Кеш деградирует молча для клиента.** Ошибки Redis логируются, но не превращаются в `500`: запрос обслуживает PostgreSQL.
- **TTL и подключение — в конфигурации.** `Redis:ConnectionString`, `Cache:EventTtl`, `Cache:TopEventsTtl`; в Docker строка подключения переопределяется `Redis__ConnectionString=redis:6379`.
- **Тесты с заглушками кеша и репозитория.** Проверены попадание, промах, TTL, инвалидация при CRUD и Kafka-сообщениях; сортировка топа дополнительно проверена на PostgreSQL. Отдельные тесты на закрытом порту проверяют, что `RedisCache` не бросает исключения, а сервис стартует и отвечает без Redis. Интеграционный тест на реальном Redis в Testcontainers проверяет запись, чтение, удаление и TTL ключей.

## Принятые решения одиннадцатого спринта

- **Наблюдаемость вынесена в `src/Shared/MiddleCsharp.Observability`.** Конфигурация Serilog, OpenTelemetry, `/metrics` и request-логов была побайтово одинаковой в трёх сервисах, поэтому теперь живёт в одном месте: Presentation оставляет только вызов `AddServiceObservability("events-service")`, а версии пакетов OTel и Serilog заданы один раз. JWT, Problem Details и Swagger по-прежнему дублируются осознанно: у сервисов разные схемы и правила.
- **OTLP gRPC, а не HTTP.** Приложение отправляет трейсы на `http://jaeger:4317`; Jaeger all-in-one принимает OTLP при `COLLECTOR_OTLP_ENABLED=true`. Для локального запуска используется `http://localhost:4317`.
- **Имя сервиса задаётся в коде.** `AddService("users-service")` и аналогичные вызовы дают стабильные имена в Jaeger и `service_name` в Prometheus независимо от имени сборки.
- **EF Core instrumentation — beta-пакет.** Стабильной версии нет; выбран `1.21.0-beta.2`, совместимый с OpenTelemetry 1.21.0. Через `EnrichWithIDbCommand` в спаны добавлен `db.statement`, поэтому SQL виден в Jaeger.
- **Prometheus exporter — тоже beta-пакет.** Стабильной версии `OpenTelemetry.Exporter.Prometheus.AspNetCore` нет; выбран `1.21.0-beta.1`, совместимый с остальными пакетами 1.21.0.
- **Prometheus получает `service_name` как label.** Новые версии экспортёра не копируют resource-атрибуты в метки; `ResourceConstantLabels` включает только `service.name`, чтобы не раздувать кардинальность.
- **Serilog заменяет стандартный консольный логгер.** `CompactJsonFormatter` выбран по заданию; `ReadFrom.Configuration` оставляет уровни в `appsettings.json`, а `Enrich.WithProperty("service_name", ...)` добавляет источник в каждую строку.
- **Статический `Log.Logger` намеренно не перехватывается.** `preserveStaticLogger: true`: тесты поднимают несколько хостов в одном процессе, и закрытие общего статического логгера при остановке одного хоста ломало бы журнал остальных. Чтобы флаг не глушил HTTP-логи, `UseSerilogRequestLogging` получает логгер текущего хоста из DI (`app.Services.GetRequiredService<Serilog.ILogger>()`), а не через статический `Log.ForContext`.
- **Запросы к `/metrics` не попадают в request-логи.** `GetLevel` возвращает `Debug` для этого пути, а минимальный уровень Serilog — `Information`; метрики скрейпа всё равно видны в Prometheus, но журнал не разрастается.
- **Скрейпы `/metrics` не попадают в HTTP-метрики.** `MapPrometheusScrapingEndpoint().DisableHttpMetrics()`: иначе каждый скрейп раз в 15 секунд добавлял бы запрос в RPS, error rate и латентность, которые показывает дашборд.
- **Уровни логирования задаёт только Serilog.** Секция `Logging` из `appsettings.json` удалена: при `UseSerilog` она продолжала фильтровать события и дублировала `Serilog:MinimumLevel`.
- **Grafana провижинится файлами.** Datasource и dashboard описаны в `grafana/provisioning`; JSON дашборда лежит в репозитории.
- **OTLP-экспорт отключается в тестах.** Тестовые фабрики подставляют пустой `Otlp:Endpoint`; иначе каждый хост пытался бы подключиться к Jaeger. `/metrics` и метрики при этом остаются включены, поэтому эндпоинт покрыт HTTP-тестами.
- **Prometheus скрейпит внутренний порт 8080.** Наружу сервисы опубликованы на `5101–5103`, но внутри compose-сети Prometheus обращается к `*-service:8080`.

## Осознанно вне рамок

- централизованный сбор и поиск логов (Loki/ELK): `@tr` и `@sp` в JSON уже есть, но общей системы, где по ним ищут между сервисами, нет;
- alerting, SLO и дежурные уведомления;
- sampling, tail-based sampling и ограничение объёма трейсов;
- отдельная инструментация Kafka, Redis и Kestrel;
- аутентификация и network policy для `/metrics`;
- HA и долговременное хранение Prometheus/Jaeger;
- cache stampede и координация одновременных промахов;
- инвалидация топа-10 при изменениях событий и бронированиях: ключ живёт по TTL;
- ровно-однократная доставка: outbox даёт at-least-once, дубли отсекаются идемпотентными consumer-ами;
- локальная проекция событий в Bookings и проверки существования/старта/мест при создании брони (вместо этого — компенсация `BookingRejected`);
- выдача роли `Admin` через API: администратор создаётся только сидингом;
- несколько экземпляров сервисов и распределённые блокировки;
- изменение ёмкости через `PUT`;
- `DateTimeOffset`, аутентификация через внешний identity provider;
- автоматические Kafka-тесты через Testcontainers.
