# Задача 03 - Postgres-тесты поиска (Testcontainers `postgres:16-alpine`)

- **Задача**: docs/plans/commodities-name-filter.md#задача-03-postgres-тесты-поиска-testcontainers-postgres16-alpine
- **Дата**: 2026-12-13
- **Ревью**: проведено @code-reviewer (независимый агент), раунд 1, вердикт **APPROVED**, blockers нет.
  Статус задачи — `approved` (ожидает ручного ревью и коммита человеком).

## Что сделано

Создан один новый файл автотестов `CommodityReadServiceSearchTests.cs` (namespace
`ReceiptCollector.Analytics.Api.Tests.Infrastructure`), проверяющий семантику серверного поиска
`CommodityReadService.GetPageAsync` на **реальном PostgreSQL** (EF InMemory не транслирует `ILike`).
Каркас повторяет прецедент `MerchantRepositoryPageTests`: `IAsyncLifetime`,
`PostgreSqlBuilder().WithImage("postgres:16-alpine").WithCleanUp(true)`, `StartAsync` +
`EnsureCreatedAsync` в `InitializeAsync`, контекст `UseNpgsql(connectionString).UseSnakeCaseNamingConvention()`,
один контейнер на класс, `ClearDatabaseAsync()` (TRUNCATE всех таблиц схемы `RESTART IDENTITY CASCADE`)
перед каждым тестом. Покрыты все пункты ADR-039 п. 7: подстрока и регистронезависимость (кириллица),
фильтр до `COUNT`/пагинации, комбинация с `categoryFilter` (включая `Undefined` с `CategoryId == 0`),
пустой результат, скоуп пользователя, trim/пробельный запрос, литеральные `%`/`_`/`\`, обрезка длинного
терма до 200 символов, детерминированный порядок с tie-breaker по `Id`, пустое имя товара. Production-код
**не изменён**; санити-проверка подтвердила, что тесты реально доказывают требования (упали при отключении
экранирования и при удалении `ThenBy(Id)`), после чего обе временные правки откачены байт-в-байт.

## Изменённые файлы

- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/Infrastructure/CommodityReadServiceSearchTests.cs` —
  **новый файл**, 10 тестов `[Fact]` на реальном PostgreSQL. Хелперы сидирования: `CreateMerchant(name, id?)`,
  `CreateReceipt(userId, purchasedAt, merchantId, id?)`, `CreateCommodity(receiptId, name, categoryId?, id?)`
  и высокоуровневый `SeedAsync(params ReceiptSpec[])` с записями `ReceiptSpec(UserId, PurchasedAt,
  MerchantName, CommoditySpec[])` / `CommoditySpec(Name, CategoryId?, Id?)`. `PurchasedAt` — `DateTime`
  с `Kind = Utc` (`timestamptz`); имена товаров ≤ 256 символов (`varchar(256)`). `ClearDatabaseAsync()`
  перечисляет все 8 таблиц схемы (`commodities`, `receipts`, `precategorized_commodities`,
  `categorization_decisions`, `commodity_category_keywords`, `merchants`, `users`, `user_auth_links`).
- `docs/plans/commodities-name-filter.md` — статус задачи 03 переведён в `review` (таблица «Ход выполнения»
  и раздел задачи).

Production-код (`Analytics/src`) не изменялся: `git diff -- Analytics/src` пуст.

## Как проверено

- `cd Analytics && dotnet build tests/ReceiptCollector.Analytics.Api.Tests` — успешно, 0 ошибок
  (30 предупреждений NU1902/NU1903 по транзитивным зависимостям — существующие, к задаче не относятся).
- `cd Analytics && dotnet test tests/ReceiptCollector.Analytics.Api.Tests --filter "FullyQualifiedName~CommodityReadServiceSearchTests"` —
  **Passed: 10, Failed: 0, Skipped: 0, Total: 10** (Duration 13 s; Docker запущен).
- **Санити-проверка** (качество тестов): временно отключено экранирование в `BuildLikePattern`
  (возврат `$"%{term}%"` без `Replace`) и удалён `.ThenBy(c => c.Id)` из сортировки; прогон дал
  **Failed: 2, Passed: 8** — упали ровно два соответствующих теста:
  - `GetPageAsync_Search_TreatsSpecialCharactersLiterally` — `Assert.Single() Failure: The collection
    contained 3 items` (маска `%` без экранирования вернула все товары);
  - `GetPageAsync_Search_DeterministicOrder_WithTieBreakerOnId` — `Assert.Equal() Failure: Collections
    differ` (без третьего ключа порядок связанных строк не по возрастанию `Id`).
  После проверки **обе правки откачены**; `git diff --quiet -- Analytics/src` подтвердил, что production-код
  вернулся байт-в-байт к закоммиченному состоянию (пустой дифф).
- `cd Analytics && dotnet test ReceiptCollector.Analytics.sln` — **Passed: 903, Failed: 0, Skipped: 0,
  Total: 903** (Duration 1 m 7 s; Docker запущен, Postgres/Testcontainers-тесты выполняются). Прирост +10
  к 893 из задачи 02 — ровно новые кейсы поиска.
- NFR-1: в диффе нет `*.csproj`, `package.json`, `Persistence/Postgres/Migrations/*`, SQL-скриптов
  (изменён только новый тестовый файл и документация). `Testcontainers.PostgreSql 3.7.0` уже был подключён
  в тестовом проекте — новых пакетов не добавлялось.
- `docker ps -a | grep postgres` — контейнеры после прогона не остаются (`WithCleanUp(true)`).
- Scope: `CommodityReadServiceFilterTests` (InMemory, без поиска) и `MerchantRepositoryPageTests` не
  изменялись.

## Отклонения от плана

1. **Тест детерминированного порядка усилен с 3 до 6 связанных строк.** План описывал кейс «3 товара с
   одинаковыми датой и именем, разные `Id` → порядок по возрастанию `Id`; страницы `limit = 2` (offset 0
   и 2)». На практике при 3 строках PostgreSQL без `ThenBy(Id)` мог вернуть их в порядке возрастания `Id`
   случайно, и санити-прогон **не уронил** этот тест — то есть тест не доказывал требование. Тест переписан
   на 6 товаров с сидом в обратном порядке `Id`: совпадение всего набора с возрастанием `Id` без третьего
   ключа сортировки маловероятно (1/6!), поэтому при удалении `ThenBy(Id)` тест надёжно падает (подтверждено
   санити-прогоном). Это усиление, а не ослабление проверки; семантика (порядок по возрастанию `Id`,
   непересекающиеся страницы) сохранена.
2. **TRUNCATE-список дополнен до всех 8 таблиц схемы.** Прецедент `MerchantRepositoryPageTests.ClearDatabaseAsync`
   перечислял 6 таблиц; план прямо разрешал «дополнять по факту». Добавлены `commodity_category_keywords`
   и `user_auth_links` (таблицы есть в `ReceiptDbContext`), чтобы очистка не зависела от FK.
3. **Добавлено статическое поле `PurchasedAt`** (единая дата покупки для сида, `Kind = Utc`) — деталь
   реализации хелперов, на объём проверки не влияет.

Отклонений, выходящих за рамки задачи, нет: production-код не менялся, новых пакетов нет, существующие
тесты не правились.

## Что не входит в задачу

- HTTP-уровень (задача 02) и фронтенд (задачи 04–05).
- Изменение production-кода `CommodityReadService`/`ICommodityReadService` (сделано в задаче 01; дефекты,
  если бы были найдены, фиксируются в сводке и выносятся в отдельный раунд задачи 01, а не чинятся «тихо»).
- Тесты на производительность/`EXPLAIN ANALYZE` (NFR-4 — отдельное решение, ADR-039 п. 8).
- Перенос InMemory-кейсов фильтра категории (остались в `CommodityReadServiceFilterTests`).

## Итоги ревью

Ревью провёл @code-reviewer (независимый агент), **раунд 1, вердикт APPROVED**, blockers отсутствуют.

Итоги независимой проверки ревьюера:

- **Каркас** соответствует прецеденту `MerchantRepositoryPageTests`: `IAsyncLifetime`,
  `PostgreSqlBuilder().WithImage("postgres:16-alpine").WithCleanUp(true)`, `StartAsync` +
  `EnsureCreatedAsync`, `UseNpgsql(...).UseSnakeCaseNamingConvention()`, контейнер — поле класса,
  `ClearDatabaseAsync()` (TRUNCATE ... RESTART IDENTITY CASCADE) перед каждым тестом. TRUNCATE-список
  дополнен до всех 8 таблиц `ReceiptDbContext` (план разрешал «дополнять по факту»).
- **Покрытие**: все 10 пунктов ADR-039 п. 7 закрыты, assertions не пустые — точные `TotalCount`
  (1/1/0) в кейсе литеральных `%`/`_`/`\`, `Undefined` включает `CategoryId == 0`, скоуп проверяется
  товаром второго пользователя с тем же названием, `"   "` и `null` дают идентичные наборы `Id`.
- **Санити-проверка воспроизведена независимо** (все мутации откачены, `git diff -- Analytics/src` пуст):
  отключение экранирования + удаление `.ThenBy(c => c.Id)` → **Failed: 2, Passed: 8** (упали ровно
  `TreatsSpecialCharactersLiterally` и `DeterministicOrder_WithTieBreakerOnId`); дополнительная третья
  мутация (COUNT по запросу без фильтра по имени) → **Failed: 7**. Контрольный прогон после отката — 10/10.
- **NFR-1**: нет правок `*.csproj`/`package.json`/миграций/SQL; `Testcontainers.PostgreSql 3.7.0` уже был
  в тестовом csproj.
- **Scope**: `CommodityReadServiceFilterTests` и `MerchantRepositoryPageTests` не изменены, production-код
  не затронут.
- **Качество**: нет `Thread.Sleep`/`Task.Delay`/`Console.WriteLine`/TODO, нет хрупких ожиданий (порядок
  фиксируется tie-breaker'ом, `PurchasedAt` — фиксированная UTC-константа), хелперы без дублирования.
- **Прогоны ревьюера**: точечно — **Passed: 10, Failed: 0**; полный `dotnet test ReceiptCollector.Analytics.sln`
  — **Passed: 903, Failed: 0** (прирост +10 к 893 из задачи 02). Контейнеры после прогона не остаются.

Неблокирующие замечания (в задаче 03 не исправляются):

1. `CommodityReadServiceSearchTests.cs:442-447` — хелпер `AsUtc` защитный: ветки `Local`/`Unspecified`
   недостижимы; можно оставить как документирование требования `timestamptz` или упростить.
2. Отклонение п. 1 сводки (6 строк вместо 3 в тесте порядка) — обоснованное усиление, принято ревьюером.

Статус задачи — `approved`; далее ручной ревью человеком и его коммит. Агенты коммиты не делают.

## Заметки для коммита

- Рекомендуемое сообщение коммита:
  `Analytics: add Postgres search tests for commodity name filter (ADR-039 task 03)`
- На что обратить внимание при ручной проверке:
  - файл тестов новый, production-код не затронут (`git diff -- Analytics/src` пуст) — проверять в первую
    очередь сам тестовый файл и его зелёный прогон;
  - прогон требует запущенного Docker (Testcontainers `postgres:16-alpine`); без Docker тесты не стартуют —
    это осознанная цена (ADR-039 «Отрицательные / риски»);
  - `EnsureCreatedAsync` вместо миграций (прецедент `MerchantRepositoryPageTests`): схема строится по
    EF-модели, файлы миграций в тестах не применяются;
  - `PurchasedAt` передаётся как `DateTime` с `Kind = Utc` — иначе Npgsql 8 бросает
    `Cannot write DateTime with Kind=Local/Unspecified to timestamptz`;
  - тест спецсимволов сформулирован так, чтобы падать при снятом экранировании (в БД есть названия с `%`,
    с `_` и без спецсимволов, `TotalCount` проверяется точно) — санити-проверка это подтвердила;
  - тест детерминированного порядка использует 6 связанных строк (см. «Отклонения» п. 1) — при 3 строках
    он был недостаточно чувствителен к отсутствию `ThenBy(Id)`;
  - новых пакетов/правок `csproj`/`package.json` нет (NFR-1); `Testcontainers.PostgreSql 3.7.0` уже был
    в тестовом проекте.