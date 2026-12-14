# План: поиск товаров по названию на странице «Товары» (`/commodities`)

- Задача: [docs/tasks/commodities-name-filter.md](../tasks/commodities-name-filter.md) (FR-1…FR-5, NFR-1…NFR-4, критерии приёмки, edge cases — обязательны)
- ADR: [docs/adr/039-commodities-name-filter.md](../adr/039-commodities-name-filter.md) (Принято, согласовано с заказчиком 2026-12-13)
- Опирается на: ADR-037 (норма серверного поиска), ADR-028 (страница «Товары», C6/режим проверки), ADR-036 (нормализация опустевшей страницы, паттерн хука), ADR-027/030 (UX поиска), ADR-005, ADR-023
- Статус: декомпозиция готова к выполнению

## Ход выполнения

| NN | Задача | Статус | Зависимости | Сводка |
| -- | ------ | ------ | ----------- | ------ |
| 01 | Серверное чтение: единый `GetPageAsync` (категория + `search`, экранирование ILIKE, обрезка терма, третий ключ сортировки) + компиляционная адаптация эндпоинта и существующих тестов | committed | — | `docs/reviews/commodities-name-filter/01-read-service-paged-search.md` |
| 02 | API: параметр `search` у `GET /api/commodities` и тесты эндпоинта | committed | 01 | `docs/reviews/commodities-name-filter/02-api-search-param.md` |
| 03 | Postgres-тесты поиска (Testcontainers `postgres:16-alpine`) | committed | 01 (от 02 не зависит) | `docs/reviews/commodities-name-filter/03-postgres-search-tests.md` |
| 04 | Frontend: `api/commodities.ts` + `hooks/useCommodities.ts` (debounce 300 мс, trim, сброс на 1-ю страницу, AbortController, C6) | committed | 02 | `docs/reviews/commodities-name-filter/04-frontend-api-hook.md` |
| 05 | UI: поле «Поиск:» в `CommoditiesPage.tsx` с блокировкой в режиме проверки | committed | 04 | `docs/reviews/commodities-name-filter/05-ui-search-field.md` |

Порядок выполнения строгий, по одной задаче (протокол skill `task-review-gate`): задача берётся
только после `committed` предыдущей и команды человека «продолжай». Причина порядка:

- **01 → 02**: смена внутреннего контракта `ICommodityReadService` (удаление `GetAsync`/`GetTotalCountAsync`)
  физически ломает компиляцию `CommodityEndpoints.GetAll` и обоих наборов существующих тестов, поэтому
  адаптация call-site и тестов входит в 01 (без неё репозиторий не собирается). Параметр HTTP `search`
  в 01 **не** добавляется — это отдельный, отдельно ревьюируемый шаг 02.
- **01 → 03**: Postgres-тесты пишутся против финальной сигнатуры `GetPageAsync` из 01; от 02 не зависят
  (тестируют сервис, а не эндпоинт), но по протоколу берутся после `committed` 02.
- **02 → 04**: фронтенд опирается на согласованную семантику параметра `search` и на `X-Total-Count`
  по отфильтрованному набору; без серверной части ручная проверка UI (dev-стенд) невозможна.
- **04 → 05**: компонент страницы использует `search`/`setSearch` из хука.

## Общие ограничения (для всех задач)

- Источник истины — ADR-039 и критерии приёмки/edge cases задачи. Ничего не отменяет ADR 005, 023, 027, 028, 030, 036, 037.
- **Никаких** новых внешних зависимостей, NuGet/npm-пакетов, миграций, изменений схемы БД и индексов (NFR-1).
  Проверка в каждой задаче: в диффе нет `*.csproj`, `package.json`, `Persistence/Postgres/Migrations/*`, SQL-скриптов.
- Аддитивность (NFR-2): `GET /api/commodities` **без** `search` даёт прежние SQL/тело/`X-Total-Count`;
  на клиенте URL без поиска прежний (параметр не попадает в query string при пустом значении).
- `search` — необязательный строковый параметр, **без** `400` за длину/содержимое. Нормализация терма —
  только в `CommodityReadService` (единый источник истины для API и будущих потребителей).
- Скоуп пользователя `c.Receipt.UserId == userId` сохраняется; поиск его не ослабляет.
- Вне области: поиск по магазину/категории/дате/цене, подсветка совпадений, изменение фильтра категории,
  batch-эндпоинты и `suggest`, права доступа, страницы `/merchants`, `/precategorized`, `/decisions`,
  чеки, Go-сервисы, MongoDB, nginx, конфигурация, `docker-compose.yml`, `.env.example`, `AGENTS.md`.
- Поисковый терм **не логируется** (ADR-039 п. 9).
- После каждой задачи: сводка в `docs/reviews/commodities-name-filter/<NN>-<slug>.md`, ревью
  `@code-reviewer`, остановка до ручного коммита человеком. Агенты коммиты не делают.

---

## Задача 01. Серверное чтение: единый `GetPageAsync` с `search` + компиляционная адаптация

**Статус:** `committed`
**Зависимости:** нет
**Сводка:** `docs/reviews/commodities-name-filter/01-read-service-paged-search.md`

### Цель

Заменить два независимых метода чтения (`GetAsync` + `GetTotalCountAsync`) одним методом постраничного
чтения `GetPageAsync`, который возвращает страницу **и** общее количество по одному и тому же `IQueryable`
(структурная гарантия FR-3), добавить в него необязательный фильтр по `commodities.name` (подстрока,
регистронезависимо, спецсимволы литерально) и детерминирующий третий ключ сортировки. Здесь же — вынужденная
адаптация единственного production-вызова (`CommodityEndpoints.GetAll`) и существующих тестов, чтобы
решение собиралось и `dotnet test` проходил. HTTP-поведение на этой задаче **не меняется**.

### Затрагиваемые файлы

- `Analytics/src/ReceiptCollector.Analytics.Application/Modules/Commodities/Contracts/ICommodityReadService.cs`
- `Analytics/src/ReceiptCollector.Analytics.Infrastructure/Modules/Commodities/CommodityReadService.cs`
- `Analytics/src/ReceiptCollector.Analytics.Api/Modules/Commodities/CommodityEndpoints.cs` — **только** `GetAll` (перевод на один вызов, без нового query-параметра)
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityReadServiceFilterTests.cs`
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityEndpointsTests.cs` — **только** заглушки/позиционные вызовы и проверки вызова сервиса

Не трогать: `DependencyInjectionExtensions.cs` (регистрация `ICommodityReadService` уже есть),
`CommodityItemDto`, `CommodityCategoryFilter`, конфигурации EF, `PUT /{id}/category`, `GET /categories`,
batch-эндпоинты.

### Что сделать

1. **Контракт** `ICommodityReadService`: оставить единственный метод

   ```
   Task<(IReadOnlyCollection<CommodityItemDto> Items, int TotalCount)> GetPageAsync(
       Guid userId,
       int limit,
       int offset,
       CommodityCategoryFilter categoryFilter = CommodityCategoryFilter.Any,
       string? search = null,
       CancellationToken cancellationToken = default);
   ```

   `search` — перед `CancellationToken` (CT всегда последний, ADR-039 п. 3). Форма кортежа — как у
   `IMerchantRepository.GetPageAsync` (ADR-037). Методы `GetAsync` и `GetTotalCountAsync` **удалить**
   (единственный production-потребитель — `GetAll`, проверено grep'ом по solution).

2. **Реализация** `CommodityReadService`:
   - приватный константный лимит `MaxSearchTermLength = 200` (C2) и приватные статические хелперы:
     - `NormalizeSearchTerm(string? raw)` → `null`, если `raw is null` или после `Trim()` пусто;
       иначе `Trim()`, затем обрезка до 200 символов (без исключений);
     - `BuildLikePattern(string term)` → `"%" + escape(term) + "%"`, где `escape` сначала заменяет `\` → `\\`,
       затем `%` → `\%`, `_` → `\_` (порядок обязателен, B2);
   - один построитель запроса: `AsNoTracking()` + `Include(c => c.Receipt).ThenInclude(r => r.Merchant)` +
     `Where(c => c.Receipt.UserId == userId)` → фильтр категории (существующая логика `ApplyFilter`:
     `Uncategorized` → `CategoryId == null`, `Undefined` → `CategoryId == null || == 0`, `Any` → без фильтра,
     семантика **не меняется**) → фильтр по имени, **только если** нормализованный терм не `null`:
     `query = query.Where(c => EF.Functions.ILike(c.Name, pattern, "\\"))`;
   - `TotalCount = await query.CountAsync(ct)` — по тому же отфильтрованному запросу, **до** сортировки
     и `Skip/Take`;
   - страница: `OrderByDescending(c => c.Receipt.PurchasedAt).ThenBy(c => c.Name).ThenBy(c => c.Id)` →
     `Skip(offset).Take(limit)` → существующая проекция в `CommodityItemDto` (состав полей без изменений);
   - вернуть `(items, totalCount)`. Порядок ADR-039 п. 1: `PurchasedAt DESC, Name ASC, Id ASC`.
   - Пустой результат — `Items = []`, `TotalCount = 0`; никаких исключений.
   - Никакого логирования терма; допускается (не обязательно) лог факта применения фильтра без значения.

3. **Call-site** `CommodityEndpoints.GetAll`: заменить два вызова на один
   `var (items, totalCount) = await service.GetPageAsync(userId.Value, limit, offset, filter, cancellationToken: cancellationToken);`,
   `X-Total-Count` ставить из `totalCount`, возвращать `Results.Ok(items)`. Все проверки
   (`userId`, `limit > 0`, `offset >= 0`, `categoryFilter`) и тексты ошибок — дословно прежние.
   Сигнатуру `GetAll` на этой задаче **не менять** (параметр `search` появится в 02).

4. **Существующие тесты (компиляция + сохранение смысла):**
   - `CommodityReadServiceFilterTests`: перевести вызовы на `GetPageAsync(...)` с именованным
     `cancellationToken: CancellationToken.None`; кейсы `Any`/`Uncategorized`/`Undefined` сохранить
     как есть (проверка состава страницы); тест `GetTotalCountAsync_respects_the_filter` переписать на
     проверку `TotalCount` из того же `GetPageAsync` (например, два вызова с разными фильтрами и
     `limit = 10`, либо один вызов на фильтр). **Поисковые кейсы сюда не добавлять** (EF InMemory не
     транслирует `ILike` — их место в задаче 03). Тест `ReceiptItemDto_contains_commodity_id` не менять.
   - `CommodityEndpointsTests`: заглушки `_service.GetPageAsync(...)` вместо `GetAsync`/`GetTotalCountAsync`
     (`Returns((EmptyCommodities(), 0))`, `Returns((EmptyCommodities(), 7))`); `DidNotReceiveWithAnyArgs()`
     перевести на `GetPageAsync`; позиционные вызовы `GetAll(httpContext, _service, 10, 0, rawFilter, ct)`
     остаются прежними (сигнатура не менялась). Смысл проверок (`400` не доходит до сервиса,
     `X-Total-Count` = значение из сервиса, парсинг `categoryFilter`) сохранить.

### Definition of Done

- [ ] В `ICommodityReadService` ровно один метод чтения — `GetPageAsync`; `GetAsync`/`GetTotalCountAsync` удалены,
      других обращений в solution нет (`grep -rn "GetAsync\|GetTotalCountAsync" Analytics/src` показывает только
      чужие сервисы: `IReceiptReadService` и т. п.).
- [ ] Страница и `TotalCount` считаются из одного отфильтрованного `IQueryable`; `COUNT` — до `Skip/Take`.
- [ ] Фильтр по имени добавляется **только** при непустом (после `Trim`) терме; при `null`/`""`/пробелах
      `ILIKE` в запрос не попадает (NFR-2) — проверяется чтением кода и (полноценно) тестами задачи 03.
- [ ] Терм тримится и обрезается до 200 символов; `\`, `%`, `_` экранируются в указанном порядке;
      `escapeCharacter` передан как `"\\"` (один символ).
- [ ] Сортировка: `PurchasedAt DESC, Name ASC, Id ASC` (третий ключ добавлен).
- [ ] `GET /api/commodities` без `search` ведёт себя как прежде: тот же код ответа, та же форма тела,
      `X-Total-Count` = количество по фильтру категории; `400` на `limit <= 0`, `offset < 0`,
      невалидный `categoryFilter` и на отсутствие пользователя — сохранены.
- [ ] `cd Analytics && dotnet test` — зелёный (Docker запущен: Postgres-тесты проекта выполняются).

### Как проверить

```bash
cd Analytics
dotnet build ReceiptCollector.Analytics.sln
dotnet test tests/ReceiptCollector.Analytics.Api.Tests --filter "FullyQualifiedName~CommodityReadServiceFilterTests|FullyQualifiedName~CommodityEndpointsTests"
dotnet test ReceiptCollector.Analytics.sln          # полный прогон, обязателен
git diff --stat                                     # в диффе нет csproj/Migrations/скриптов
```

### Риски и подводные камни

- **Npgsql-перегрузка `ILike` с escape-символом.** В репозитории `Npgsql.EntityFrameworkCore.PostgreSQL`
  **8.0.4**; перегрузка `NpgsqlDbFunctionsExtensions.ILike(DbFunctions, string matchExpression, string pattern,
  string escapeCharacter)` в ней есть (подтверждено по XML-документации пакета в `~/.nuget/packages`).
  Параметр называется `escapeCharacter`; значение — строка из **одного** символа, поэтому передавать `"\\"`
  (в C# это один `\`); при неоднозначности разрешения перегрузки использовать именованный аргумент
  `escapeCharacter:`.
- **EF InMemory не транслирует `ILike`.** Любой InMemory-тест с непустым `search` упадёт на трансляции запроса.
  Поэтому в `CommodityReadServiceFilterTests` поисковых кейсов нет — только `search: null`. Поиск тестируется
  на реальном PostgreSQL (задача 03).
- **Порядок экранирования.** Сначала `\`, затем `%`, затем `_`. Обратный порядок даёт двойное экранирование.
  Кавычки и прочие символы не экранировать: запрос параметризован (инъекций нет).
- **`COUNT` после `Skip/Take`** вернёт размер страницы, а не общее число — считать до сортировки/пагинации,
  по тому же `IQueryable`. `Include` на `CountAsync` не влияет (EF его игнорирует) — построитель можно один.
- **Позиционные вызовы.** `CancellationToken` остаётся последним, `search` вставлен перед ним: компилятор
  поймает все места, но правки должны попасть в тот же коммит (иначе решение не собирается).
- **`ThenBy(c => c.Id)`** меняет порядок только для строк с одинаковыми `PurchasedAt` и `Name` — это принято
  ADR-039 п. 1 и не нарушает NFR-2 (тело/`X-Total-Count` без `search` прежние).
- **Обрезка по длине после `Trim`, до экранирования** — экранирование может удлинить паттерн, это нормально.
  Разрезание суррогатной пары на 200-м символе — теоретический edge case, не влияет на SQL-параметр.
- **Не логировать терм** (чувствительные данные, ADR-039 п. 9).
- `CommodityReadService` — `internal`, тесты видят его через `InternalsVisibleTo("ReceiptCollector.Analytics.Api.Tests")`
  (`src/ReceiptCollector.Analytics.Infrastructure/AssemblyInfo.cs`) — менять это не нужно.

### Что НЕ входит

- Query-параметр `search` в HTTP (задача 02) и любые новые тесты эндпоинта про поиск.
- Postgres-тесты поиска (задача 03).
- Frontend (задачи 04–05), `CommodityTable.tsx`, batch/suggest-пути, кэш/ИИ/предкатегоризация.
- Схема БД, миграции, индексы, `pg_trgm`, новые пакеты, изменение прав доступа.

---

## Задача 02. API: параметр `search` у `GET /api/commodities` + тесты эндпоинта

**Статус:** `committed`
**Зависимости:** 01 (`committed`)
**Сводка:** `docs/reviews/commodities-name-filter/02-api-search-param.md`

### Цель

Аддитивно расширить `GET /api/commodities` необязательным query-параметром `search` (FR-1), передавать его
в `GetPageAsync` как есть (нормализация — в сервисе), формировать `X-Total-Count` из результата единого
чтения. Закрыть HTTP-уровень автотестами: параметр доходит до сервиса, без параметра поведение прежнее,
валидации `limit/offset/categoryFilter` не изменились.

### Затрагиваемые файлы

- `Analytics/src/ReceiptCollector.Analytics.Api/Modules/Commodities/CommodityEndpoints.cs` (`GetAll`)
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityEndpointsTests.cs`

Не трогать: `UpdateCategory`, `ListCategories`, `CommodityBatchCategorizationEndpoints`, контракт сервиса
(уже содержит `search` после 01), `CommodityItemDto`.

### Что сделать

1. В `GetAll` добавить параметр `[FromQuery] string? search = null` **перед** `CancellationToken`
   (CT остаётся последним) и пробросить его в `service.GetPageAsync(userId.Value, limit, offset, filter, search, cancellationToken)`.
   Никакой валидации/обрезки в эндпоинте: `null`/пусто/пробелы нормализует сервис (ADR-039 п. 3).
   `X-Total-Count` — из `TotalCount` результата.
2. Не менять: путь/метод, дефолты `limit = 10`/`offset = 0`, тексты `400`, формат тела, admin-gate
   (у списка его нет и не появляется), обработку отсутствующего пользователя.
3. Тесты `CommodityEndpointsTests`:
   - обновить существующие позиционные вызовы `GetAll(...)` до новой арности
     (`GetAll(httpContext, _service, 10, 0, rawFilter, search, CancellationToken.None)`), смысл кейсов
     `parses_category_filter` / `invalid_category_filter` / `sets_x_total_count_header` / `negative_offset` /
     `not_authenticated` сохранить;
   - **новые кейсы:**
     - `search` передаётся в сервис как есть (например, `"  молок  "` → сервис получил ровно эту строку; трим — в сервисе);
     - `search = null` (и `""`) → сервис получает `null`/пустое значение, поведение прежнее (NFR-2);
     - `X-Total-Count` берётся из `TotalCount` результата `GetPageAsync` (например, страница 1 элемент, `total = 7` → заголовок `7`);
     - `search` вместе с `categoryFilter` (например, `uncategorized`) — оба значения уходят в сервис в одном вызове;
     - `search` не влияет на `400`-ветки: при невалидном `limit/offset/categoryFilter` сервис не вызывается
       (расширить существующие проверки `DidNotReceiveWithAnyArgs().GetPageAsync(...)`).
   - Эндпоинт вызывается один раз за запрос (проверка `Received(1)` на `GetPageAsync`).

### Definition of Done

- [ ] `GET /api/commodities?search=<term>` принимает параметр; отсутствие параметра = без поиска.
- [ ] `search` уходит в сервис без модификаций; нормализация — только в сервисе.
- [ ] `X-Total-Count` = `TotalCount` из `GetPageAsync` (по отфильтрованному набору).
- [ ] Все прежние коды ответов и их условия сохранены; новых кодов ответа нет (никаких `400` за `search`).
- [ ] Остальные эндпоинты модуля не изменены.
- [ ] `cd Analytics && dotnet test` — зелёный.

### Как проверить

```bash
cd Analytics
dotnet test tests/ReceiptCollector.Analytics.Api.Tests --filter "FullyQualifiedName~CommodityEndpointsTests"
dotnet test ReceiptCollector.Analytics.sln
```

### Риски и подводные камни

- **Порядок параметров.** Тесты вызывают `GetAll` позиционно; `search` вставлять перед `CancellationToken`,
  иначе `ct` уедет в `search` и тесты станут ложно-зелёными/красными по неверной причине.
- **Не валидировать `search` в эндпоинте** (нет `400` за длину/спецсимволы) — иначе расходимся с C1/C2 в ADR-039.
- **Не добавлять admin-gate** на список: поиск доступен любому аутентифицированному пользователю.
- `X-Total-Count` должен браться из кортежа, а не из `items.Count` (иначе счётчик «схлопнется» до размера страницы).
- Minimal API биндит `search` по имени, но тесты позиционные — рассинхрон арности ловится компилятором.

### Что НЕ входит

- Изменения `CommodityReadService`/контракта чтения (сделано в 01), Postgres-тесты (03), фронтенд (04–05).
- Новые коды ответов, ProblemDetails, изменение текстов существующих ошибок.
- Поиск на `PUT`/batch/`suggest`/`categories`.

---

## Задача 03. Postgres-тесты поиска (Testcontainers `postgres:16-alpine`)

**Статус:** `committed`
**Зависимости:** 01 (`committed`)
**Сводка:** `docs/reviews/commodities-name-filter/03-postgres-search-tests.md`

### Цель

Покрыть семантику серверного поиска автотестами на реальном PostgreSQL (EF InMemory для `ILike` непригоден):
подстрока и регистронезависимость (в т. ч. кириллица), комбинация с фильтром категории, согласованность
страницы и `TotalCount`, скоуп пользователя, trim/пробельный запрос, литеральные спецсимволы, обрезка
длинного запроса, детерминированный порядок. Это единственное место, где критерии приёмки «поиск серверный»,
«комбинируется с фильтром», «спецсимволы не ломают запрос», «чужие товары не находятся» проверяются автотестами.

### Затрагиваемые файлы

- **Новый:** `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/Infrastructure/CommodityReadServiceSearchTests.cs`
  (namespace `ReceiptCollector.Analytics.Api.Tests.Infrastructure`, прецедент — `Infrastructure/MerchantRepositoryPageTests.cs`)

Не трогать: `CommodityReadServiceFilterTests` (остаётся InMemory, без поиска), `MerchantRepositoryPageTests`,
production-код (если тест выявит дефект — правка идёт в задачу 01 отдельным раундом ревью, а не «тихо» здесь).

### Что сделать

1. Каркас по образцу `MerchantRepositoryPageTests`: `IAsyncLifetime`, `PostgreSqlBuilder().WithImage("postgres:16-alpine").WithCleanUp(true)`,
   в `InitializeAsync` — `StartAsync` + `EnsureCreatedAsync`, `CreateContext()` c `UseNpgsql(connectionString).UseSnakeCaseNamingConvention()`,
   в `DisposeAsync` — `DisposeAsync` контейнера. Один контейнер на класс, `ClearDatabaseAsync()` (TRUNCATE
   `commodities, receipts, categorized_…, merchants, users … RESTART IDENTITY CASCADE`) перед каждым тестом.
2. Хелперы сидирования: `CreateMerchant(name)`, `CreateReceipt(userId, purchasedAt)`, `CreateCommodity(receiptId, name, categoryId?, id?)`;
   `PurchasedAt` — `DateTime` в UTC (`timestamp with time zone`); `Name` ≤ 256 символов (`varchar(256)`).
3. Тесты (каждый — отдельный `[Fact]`, имя по стилю проекта):
   - **Подстрока, регистронезависимость, кириллица:** «Хлеб Бородинский» находится по `"хлеб"`; «Молоко 3,2%»
     находится по `"МОЛОКО"`; нерелевантные названия не попадают.
   - **Фильтр до пагинации/счётчика:** `limit: 1, offset: 1` при запросе с 3 совпадениями → `TotalCount == 3`,
     ровно один элемент, соответствующий 2-й строке детерминированного порядка.
   - **Комбинация с `categoryFilter`:** для каждого из `Any` / `Uncategorized` / `Undefined` — результат =
     пересечение (категория И имя), `TotalCount` = размер пересечения; кейс `Undefined` включает `CategoryId == 0`.
   - **Пустой результат:** `Items` пустой, `TotalCount == 0`, исключения нет.
   - **Скоуп пользователя:** у второго пользователя товар с таким же названием — в выдаче первого его нет;
     `TotalCount` учитывает только товары первого.
   - **Trim и пробельный запрос:** `"  хлеб  "` → совпадение; `"   "` и `null` дают одинаковый результат
     (полный список под фильтром категории), `TotalCount` = все товары пользователя.
   - **Литеральные `%`, `_`, `\`:** в БД есть названия с `%` и `_`. Запрос `"%"` находит только название
     с символом `%` (не все товары); `"_"` — только названия с `_`; запрос с висящим `"\"` в конце не даёт
     исключения (ожидаемо пустой результат). Ни один кейс не приводит к исключению провайдера.
   - **Длинный запрос (>200):** запрос из 300 символов, первые 200 которых совпадают с названием товара →
     товар найден (терм обрезан сервером), исключения/`400` нет.
   - **Детерминированный порядок при одинаковых `PurchasedAt`/`Name`:** 3 товара с одинаковыми датой и именем,
     разные `Id` → порядок по возрастанию `Id`; страницы `limit = 2` (offset 0 и 2) не пересекаются и вместе
     дают все 3 строки.
   - **Пустое имя товара** (`Name = ""`): не матчится непустым поиском и не ломает выборку без поиска
     (возвращается в общем списке).
4. Санити-проверка качества тестов: временно убрать экранирование/`ThenBy(Id)` локально и убедиться, что
   соответствующие тесты падают (в коммит это не попадает) — иначе тесты не доказывают требование.

### Definition of Done

- [ ] Новый файл тестов на реальном `postgres:16-alpine` через Testcontainers, структура и стиль — как в `MerchantRepositoryPageTests`.
- [ ] Покрыты все пункты ADR-039 п. 7 для `Infrastructure/CommodityReadServiceSearchTests` (см. список выше).
- [ ] Тесты зелёные и **падают** при отключении экранирования / третьего ключа сортировки / фильтра до `COUNT` (санити-проверка выполнена, откатена).
- [ ] Production-код в этой задаче не изменён (или, если найден дефект, — зафиксирован в сводке и вынесен в отдельный раунд задачи 01).
- [ ] Новых пакетов/nuget-ссылок нет: `Testcontainers.PostgreSql 3.7.0` уже подключён в тестовом проекте.
- [ ] `cd Analytics && dotnet test` — зелёный.

### Как проверить

```bash
cd Analytics
dotnet test tests/ReceiptCollector.Analytics.Api.Tests --filter "FullyQualifiedName~CommodityReadServiceSearchTests"
dotnet test ReceiptCollector.Analytics.sln
docker ps -a | grep postgres   # контейнеры после прогона не остаются (WithCleanUp(true))
```

### Риски и подводные камни

- **Docker обязателен.** Без Docker Postgres-тесты не запустятся (как и остальные Testcontainers-тесты проекта) —
  это осознанная цена (ADR-039 «Отрицательные / риски»); в сводке указать, что прогон требует Docker.
- **`EnsureCreatedAsync` вместо миграций** — прецедент `MerchantRepositoryPageTests`; схема строится по EF-модели,
  файлы миграций в тестах не применяются.
- **TRUNCATE-список** должен включать все таблицы схемы (иначе FK мешает очистке); брать актуальный список из
  `MerchantRepositoryPageTests.ClearDatabaseAsync` и дополнять по факту.
- **`timestamptz`**: `PurchasedAt` передавать как `DateTime` с `Kind = Utc` (иначе Npgsql 8 может бросить
  `Cannot write DateTime with Kind=Local/Unspecified to timestamptz`).
- **`varchar(256)` для `name`**: тест «длинный запрос» не должен пытаться вставить название длиннее 256.
- **Изоляция тестов:** один контейнер на класс + очистка перед каждым тестом; при параллельном запуске xUnit
  коллекции по умолчанию — тесты одного класса не параллельны, отдельная `[Collection]` не нужна.
- **Тест «литеральные `%`/`_`»** сформулировать так, чтобы он падал при снятом экранировании (иначе тест
  ничего не доказывает): в БД должны быть и названия без `%`, и `TotalCount` проверяется точно.
- **Не переносить сюда InMemory-кейсы** фильтра категории — они уже есть в `CommodityReadServiceFilterTests`.

### Что НЕ входит

- HTTP-уровень (02) и фронтенд (04–05).
- Изменение production-кода, кроме случая найденного дефекта (тогда — обратно в 01 по протоколу ревью).
- Тесты на производительность/`EXPLAIN ANALYZE` (NFR-4 — отдельное решение, ADR-039 п. 8).

---

## Задача 04. Frontend: `api/commodities.ts` + `hooks/useCommodities.ts`

**Статус:** `committed`
**Зависимости:** 02 (`committed`)
**Сводка:** `docs/reviews/commodities-name-filter/04-frontend-api-hook.md`

### Цель

Добавить клиентскую поддержку поиска: `fetchCommodities` принимает необязательный `search` и не включает его
в query string при пустом значении (NFR-2); `useCommodities` получает контролируемое значение поля
(`searchInput`) и применённый терм (`search`) по образцу `useMerchants`, с debounce 300 мс, trim, сбросом
на первую страницу при изменении запроса, сохранением нормализации C6 и отменой устаревших запросов.
UI-поле на этой задаче **не** добавляется (задача 05).

### Затрагиваемые файлы

- `Analytics/frontend/src/api/commodities.ts` (`FetchCommoditiesOptions`, `fetchCommodities`)
- `Analytics/frontend/src/hooks/useCommodities.ts`

Не трогать: `api/merchants.ts`, `useMerchants.ts`, `usePrecategorizedCommodities.ts`, `types/commodity.ts`,
`commodities-page-categorization`/batch-функции в `api/commodities.ts` (`suggestCommodityCategories`,
`saveCommodityCategories`, `fetchCategories`, `updateCommodityCategory`), компоненты.

### Что сделать

1. `api/commodities.ts`:
   - в `FetchCommoditiesOptions` добавить `search?: string`;
   - в `fetchCommodities` — `const term = search?.trim(); if (term) searchParams.set('search', term);`
     (параметр **не** попадает в URL при `undefined`/`''`/пробелах — прежний URL побайтово);
   - разбор `X-Total-Count` (fallback `X-Total-Items`) и формирование `PaginatedCommodities` — без изменений.
2. `hooks/useCommodities.ts` (по образцу `useMerchants`, но с сохранением текущей архитектуры одного триггера):
   - `const SEARCH_DEBOUNCE_MS = 300;` на уровне модуля;
   - состояние `searchInput` (значение поля) и `search` (применённый терм);
   - эффект debounce: `window.setTimeout(() => { setSearch(searchInput.trim()); setCurrentPage(1); }, SEARCH_DEBOUNCE_MS)`
     с `clearTimeout` в cleanup, зависимости `[searchInput]`;
   - `loadPage` добавляет `search` в зависимости `useCallback` (`[pageSize, categoryFilter, search]`) и передаёт
     `search: search || undefined` в `fetchCommodities` (или `search` — по конвенции проекта: пустая строка
     не попадает в URL в любом случае, но `undefined` читаемее, как в `useMerchants`);
   - **второй `useEffect`, зависящий от `search`, не добавлять**: единственный существующий
     `useEffect(() => { setCurrentPage(1); loadPage(1); }, [loadPage])` уже перезагружает страницу при смене
     применённого терма (иначе вернутся двойные запросы, что уже было исправлено ранее);
   - сохранить без изменений: `AbortController` + сравнение `abortRef.current !== controller`, нормализацию
     опустевшей страницы C6 (не более одной догрузки), `goToPage/nextPage/previousPage/refresh` (терм живёт
     в замыкании `loadPage` → перелистывание сохраняет поиск), отмену при размонтировании;
   - вернуть в объекте хука `search: searchInput` и `setSearch: setSearchInput` (имена как в `useMerchants`),
     остальные поля без изменений.
3. Проверить отсутствие регрессий по таймеру/состоянию: `setSearch` одинаковым значением не вызывает
   повторный запрос (`useState` батчит равные значения, `loadPage` не пересоздаётся).

### Definition of Done

- [ ] `fetchCommodities({ ..., search: '  молоко ' })` отправляет `search=%D0%BC...` (терм без пробелов);
      без `search`/с пустым значением URL прежний (параметра нет) — NFR-2.
- [ ] Хук возвращает `search`/`setSearch`; ввод дебаунсится 300 мс и тримится; изменение применённого терма
      сбрасывает на 1-ю страницу и перезагружает данные ровно одним запросом.
- [ ] Перелистывание сохраняет терм; `refresh()` (в т. ч. после сохранения категорий) использует текущий терм.
- [ ] Сохранены: `AbortController` + отбрасывание устаревших ответов, нормализация C6, сброс при смене `pageSize`.
- [ ] В `useCommodities` по-прежнему **один** эффект, инициирующий загрузку (+ эффект отмены при размонтировании).
- [ ] `npm run build` и `npm run lint` — успешно.

### Как проверить

```bash
cd Analytics/frontend
npm run build
npm run lint
```

Дополнительно (быстрая проверка без UI): временно вызвать хук в существующей dev-сборке нельзя — регрессия
проверяется на задаче 05 ручной приёмкой; на этой задаче достаточно `build` + `lint` + чтения диффа на предмет
«второго эффекта» и удаления нормализации C6.

### Риски и подводные камни

- **Второй `useEffect` с `[search]` запрещён** — вернутся двойные первичные запросы (исправлялось ранее, комментарий
  в `useCommodities.ts` про «прежние два `useEffect`»). Сброс страницы в `useEffect([loadPage])` достаточен.
- **Не терять C6.** Рекурсивная догрузка последней страницы (`load(computedTotalPages, false)`) должна остаться:
  при сохранении категорий под «Без категории» + активном поиске опустевшая страница обязана нормализоваться.
- **`search` в зависимостях `loadPage`** — иначе перелистывание и `refresh` будут использовать устаревший терм,
  а смена терма не перезагрузит данные.
- **Пустой `search` не должен попадать в URL** — иначе ломается NFR-2 (побайтово прежний запрос) и кэш/логи.
- **Не путать `searchInput` и `search`**: поле привязывается к `searchInput`, в API уходит `search`.
- **Не сбрасывать `totalItems`/`currentPage` вручную** в обход существующей логики ответа (там нормализация
  `currentPage` в диапазон `[1, totalPages]`).
- Таймер — только `window.setTimeout` и очистка в cleanup (иначе setState после размонтирования).

### Что НЕ входит

- Поле поиска и разметка UI (задача 05), правки `CommoditiesPage.tsx`/`CommodityTable.tsx`.
- Серверная часть (01–03), автотесты хуков (в проекте их нет: барьер — `build` + `lint` + ручная приёмка, ADR-011 E1).
- `AbortController` в другие хуки, унификация поиска на `/merchants`, `/precategorized`, `/decisions`.

---

## Задача 05. UI: поле «Поиск:» в `CommoditiesPage.tsx` с блокировкой в режиме проверки

**Статус:** `committed`
**Зависимости:** 04 (`committed`)
**Сводка:** `docs/reviews/commodities-name-filter/05-ui-search-field.md`

### Цель

Добавить на страницу «Товары» одно поле поиска по названию, оформленное как на `/merchants`,
`/precategorized`, `/decisions`: `type="search"`, подпись «Поиск:», плейсхолдер про название товара,
`maxLength={200}`, блокировка вместе с остальными контролами в режиме массовой категоризации. Никакой
логики пагинации/счётчика/таблицы/выделения не менять.

### Затрагиваемые файлы

- `Analytics/frontend/src/components/CommoditiesPage.tsx`
- `Analytics/frontend/src/index.css` (или соответствующий файл стилей) — **только если** компоновка поля в
  `.controls` требует правки; переиспользование существующего класса `page-size-selector` предпочтительно,
  тогда стили не меняются.

Не трогать: `CommodityTable.tsx` (пустое состояние «Товары не найдены.» уже покрывает нулевой результат),
`useCommodityPageCategorization.ts`, `Pagination.tsx`, `useAdmin`, batch/suggest-вызовы, другие страницы.

### Что сделать

1. В `CommoditiesPage` взять из хука `search` и `setSearch` (возвращены в задаче 04).
2. В блоке `<div className="controls">` шапки, **рядом с фильтром категории** (после селекта категории,
   перед «Обновить» — порядок как в макете задачи), добавить:

   ```
   <div className="page-size-selector">
     <label htmlFor="commodities-search">Поиск: </label>
     <input
       id="commodities-search"
       type="search"
       value={search}
       placeholder="Название товара"
       maxLength={200}
       onChange={(e) => setSearch(e.target.value)}
       disabled={isLoading || controlsLocked}
       title={controlsLocked ? CONTROLS_LOCKED_TITLE : undefined}
     />
   </div>
   ```

   (класс-обёртка — по фактической вёрстке: если `.controls` рассчитан на «label + input» без обёртки,
   как в `MerchantsPage`/`PrecategorizedCommoditiesPage`, использовать тот вариант; главное — визуальная
   согласованность и отсутствие переполнения шапки.)
3. Заблокировать поле в режиме проверки/сохранения (`controlsLocked`) — как остальные контролы, с тем же
   `title`. В режиме проверки таблица рендерит снапшот: смена поиска не должна вызывать перезапрос
   (это следствие `disabled`, дополнительных условий не добавлять).
4. Кнопка «Категоризировать страницу (N)», счётчик «Найдено товаров», пагинация, `CommodityTable`, логика
   выделения и сохранения — **без изменений**. Нормализация C6 при сохранении под «Без категории» + поиске
   работает за счёт `refresh()` из хука (задача 04).

### Definition of Done

- [ ] На `/commodities` в блоке управления есть поле с подписью «Поиск:», `type="search"`, плейсхолдером про
      название товара, `maxLength={200}`; оформлено как на других страницах приложения.
- [ ] Ввод сужает список с debounce (через хук), счётчик «Найдено товаров» и пагинация соответствуют результату.
- [ ] Очистка поля возвращает список под активным фильтром категории.
- [ ] В режиме проверки (review/saving) поле заблокировано с подсказкой `CONTROLS_LOCKED_TITLE`; снапшот не подменяется.
- [ ] Режим массовой категоризации, выделение строк и сохранение работают как раньше; спецлогики при смене поиска нет.
- [ ] `npm run build` и `npm run lint` — успешно.
- [ ] Ручная проверка на dev-стенде выполнена по чек-листу из «Финальная проверка» (пункты UI); результат отражён в сводке.

### Как проверить

```bash
cd Analytics/frontend
npm run build
npm run lint
```

Ручная проверка: поднять dev-стенд (`./up.dev.sh` из корня репозитория) либо `cd Analytics/frontend && npm run dev`
с запущенным Analytics API; пройти чек-лист из раздела «Финальная проверка» → «Ручные проверки UI».

### Риски и подводные камни

- **Переполнение шапки:** `.controls` — flex-контейнер с несколькими контролами; поле с длинным
  плейсхолдером может ломать строку. Использовать обёртку существующего класса (или минимальную правку CSS),
  не изобретая новый вид контрола.
- **Не блокировать по `totalItems`/`data.length`** — только `isLoading || controlsLocked`, как у остальных контролов.
- **Не менять `CommodityTable`** и не добавлять подсветку совпадений (вне области, ADR-039).
- **Не сбрасывать выделение вручную** при смене поиска: выделение живёт в пределах отображаемых строк (решение 8 заказчика).
- **Не добавлять `useEffect`/локальный state для поиска в компоненте** — единственный источник состояния — хук.
- Дубли `id`/`htmlFor`: `commodities-search` должен быть уникален на странице (поля с таким `id` больше нет).

### Что НЕ входит

- Изменения хука/API (задача 04), серверной части (01–03).
- Подсветка совпадений, дополнительные фильтры, изменение фильтра категории, batch-логика и права.
- Правки других страниц и общих компонентов (`Pagination`, `CommodityTable`, `Toasts`).

---

## Финальная проверка

### Общий прогон (обязателен перед закрытием задачи)

```bash
cd Analytics
dotnet build ReceiptCollector.Analytics.sln
dotnet test ReceiptCollector.Analytics.sln          # требуется Docker (Testcontainers)

cd Analytics/frontend
npm run build
npm run lint
```

Дополнительно:

```bash
cd /home/drypa/projects/ReceiptCollector
git diff --stat -- '*csproj' '*/Migrations/*' '*.sql' 'Analytics/frontend/package.json'   # должно быть пусто (NFR-1)
git diff --stat                                                                          # состав изменений соответствует плану
```

### Ручные проверки (критерии приёмки задачи)

На dev-стенде (`./up.dev.sh`), пользователь с доступом к «Товарам» (администратор — для пунктов с сохранением):

| # | Проверка | Ожидаемо |
| -- | -------- | -------- |
| 1 | Поле поиска в блоке управления (подпись «Поиск:», `type="search"`, плейсхолдер про название) | Выглядит как на `/merchants`, `/precategorized`, `/decisions` |
| 2 | Ввести `хлеб` при наличии «Хлеб Бородинский» | Совпадение найдено (подстрока, без учёта регистра, кириллица) |
| 3 | Ввести `МОЛОКО` при наличии «Молоко 3,2%» | Совпадение найдено (верхний регистр запроса) |
| 4 | Поиск товара, которого нет на загруженной странице (порядковый номер дальше `pageSize`) | Товар находится; «Найдено товаров» и пагинация соответствуют результату |
| 5 | Изменить запрос, находясь на странице 3 | Список сбрасывается на страницу 1; при перелистывании запрос сохраняется |
| 6 | Ввести запрос из одних пробелов | Эквивалентно пустому поиску: полный список под фильтром категории |
| 7 | Фильтр «Без категории» + поиск `сыр` | Только товары без категории с «сыр»; счётчик и пагинация — по пересечению |
| 8 | Сменить фильтр категории при активном поиске | Результат = пересечение нового фильтра и поиска |
| 9 | Очистить поле поиска | Возвращается список под активным фильтром категории |
| 10 | Запрос без совпадений | Штатное «Товары не найдены.», счётчик 0, пагинация не «залипает» на несуществующей странице, ошибки нет |
| 11 | Ввести `%`, затем `_`, затем `\` | Маска не активируется (обычно пустой результат или буквальные совпадения), ошибки 500 нет, страница не ломается |
| 12 | Вставить в поле очень длинный текст (>200 символов) | Страница не падает; запрос обрезан, ошибки нет |
| 13 | Быстрый набор нескольких запросов подряд | Итог соответствует последнему запросу, «мигания» устаревшими ответами нет |
| 14 | Режим проверки (кнопка «Категоризировать страницу») | Поле поиска и остальные контролы заблокированы с подсказкой; снапшот не подменяется; сохранение/отмена работают |
| 15 | Сохранение категорий под фильтром «Без категории» + активный поиск | После сохранения строки уходят из выборки; страница нормализуется (C6), при `total = 0` — штатное пустое состояние |
| 16 | Не-администратор | Поиск доступен; изменение категории по-прежнему запрещено сервером (403) |
| 17 | Запрос без параметра `search` (DevTools/curl) | URL без `search`, ответ и `X-Total-Count` прежние (NFR-2) |

### Трассировка требований → задачи

| Требование | Задачи |
| ---------- | ------ |
| FR-1, NFR-2 (`search` в API, аддитивность) | 01, 02 |
| FR-2 (подстрока, регистронезависимо, скоуп пользователя) | 01, 03 |
| FR-3 (согласованность страницы и `X-Total-Count`) | 01, 02, 03 |
| FR-4 (debounce 300 мс, trim, сброс страницы, отмена устаревших) | 04, 05 |
| FR-5 (прочие страницы/фильтры не меняются) | 01–05 (ограничение «что НЕ входит») |
| NFR-1 (без новых зависимостей/миграций/индексов) | 01, 03, общий прогон |
| NFR-3 (единообразие UX) | 04, 05 |
| NFR-4 (производительность) | 01 (фильтр до `COUNT`, без полнотекста) |
| Edge cases (пробелы, спецсимволы, длина, режим проверки, C6, сужение запроса, гонки) | 01, 03, 04, 05 |

После каждой задачи — сводка в `docs/reviews/commodities-name-filter/`, ревью `@code-reviewer` и остановка
до ручного ревью/коммита человеком (протокол skill `task-review-gate`). Агенты коммиты не выполняют.
