# Задача 01 - Серверное чтение: единый `GetPageAsync` с `search` + компиляционная адаптация

- **Задача**: docs/plans/commodities-name-filter.md#задача-01-серверное-чтение-единый-getpageasync-с-search--компиляционная-адаптация
- **Дата**: 2026-12-13
- **Ревью**: не проведён (субагент @code-reviewer недоступен — лимит вложенности субагентов); реализация готова к ревью, раунд организует вызывающая сторона. Статус задачи — `review`.

## Что сделано
Слой серверного чтения товаров «Товаров» теперь имеет единственный метод `GetPageAsync`,
который возвращает страницу и общее количество из одного и того же отфильтрованного
`IQueryable` — согласованность выборки и счётчика (FR-3) гарантирована структурно, а не
«по договорённости» между двумя независимыми вызовами. Добавлен необязательный фильтр по
`commodities.name`: подстрока без учёта регистра, спецсимволы (`%`, `_`, `\`) трактуются
литерально (экранирование в порядке `\` → `%` → `_`, `escapeCharacter` — один обратный слэш),
поисковый терм тримится и обрезается до 200 символов. Добавлен третий ключ сортировки `Id`
для детерминированной пагинации. Эндпоинт `GET /api/commodities` переведён на один вызов
сервиса, `X-Total-Count` берётся из результата; HTTP-контракт (сигнатура `GetAll`, проверки,
коды и тексты ошибок) не изменялся. HTTP-параметр `search` на этой задаче не добавляется —
это задача 02.

## Изменённые файлы
- `Analytics/src/ReceiptCollector.Analytics.Application/Modules/Commodities/Contracts/ICommodityReadService.cs` — единственный метод чтения `GetPageAsync(userId, limit, offset, categoryFilter = Any, search = null, ct = default)` → `(IReadOnlyCollection<CommodityItemDto> Items, int TotalCount)`; `search` перед `CancellationToken`; методы `GetAsync`/`GetTotalCountAsync` удалены.
- `Analytics/src/ReceiptCollector.Analytics.Infrastructure/Modules/Commodities/CommodityReadService.cs` — реализация: приватный константный лимит `MaxSearchTermLength = 200`; хелперы `NormalizeSearchTerm` (null/Trim/пусто → null, обрезка до 200) и `BuildLikePattern` (экранирование `\`→`\\`, затем `%`→`\%`, затем `_`→`\_`, паттерн `%term%`); `EF.Functions.ILike(c.Name, pattern, escapeCharacter: "\\")`; `CountAsync` до `Skip/Take` по тому же отфильтрованному запросу; сортировка `PurchasedAt DESC, Name ASC, Id ASC`; фильтр по имени только при непустом терме.
- `Analytics/src/ReceiptCollector.Analytics.Api/Modules/Commodities/CommodityEndpoints.cs` — `GetAll` переведён на один вызов `GetPageAsync`, `X-Total-Count` из `totalCount`; сигнатура `GetAll` и все проверки (userId, `limit > 0`, `offset >= 0`, categoryFilter) и тексты ошибок не менялись.
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityReadServiceFilterTests.cs` — вызовы переведены на `GetPageAsync(..., cancellationToken: CancellationToken.None)`; кейсы Any/Uncategorized/Undefined сохранены; тест total count переписан на `TotalCount` из `GetPageAsync`; добавлен кейс «total count не ограничен размером страницы». Поисковых кейсов нет (EF InMemory не транслирует ILike — это задача 03).
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityEndpointsTests.cs` — заглушки `GetPageAsync` (NSubstitute, кортеж `(items, totalCount)`), проверки `Received(1)`/`DidNotReceiveWithAnyArgs()` под один вызов; смысл кейсов (400 по limit/offset/categoryFilter, отсутствие вызова сервиса при невалидных параметрах, `X-Total-Count` из результата, проброс categoryFilter) сохранён. HTTP-параметр `search` не добавлялся.
- `docs/plans/commodities-name-filter.md` — статус задачи 01 переведён в `review` (таблица «Ход выполнения» и раздел задачи).

## Как проверено
- `cd Analytics && dotnet build ReceiptCollector.Analytics.sln` — успешно, 0 ошибок (присутствуют существующие предупреждения NU1902/NU1903 по транзитивным зависимостям, не связаны с задачей).
- `cd Analytics && dotnet test tests/ReceiptCollector.Analytics.Api.Tests --filter "FullyQualifiedName~CommodityReadServiceFilterTests|FullyQualifiedName~CommodityEndpointsTests"` — Passed: 64, Failed: 0, Skipped: 0.
- `cd Analytics && dotnet test ReceiptCollector.Analytics.sln` — Passed: 888, Failed: 0, Skipped: 0 (Docker запущен, Postgres/Testcontainers-тесты проекта выполняются).
- NFR-1: `git diff --stat -- '*csproj' '*/Migrations/*' '*.sql' 'Analytics/frontend/package.json'` — пусто (нет новых зависимостей/миграций/скриптов).
- DoD «нет других обращений к `GetAsync`/`GetTotalCountAsync`»: grep по solution — остаточные вызовы относятся только к чужим сервисам (`IReceiptReadService` и т.п.); у `ICommodityReadService` их нет.

## Отклонения от плана
Отклонений нет. Реализация полностью следует разделу «Задача 01» плана и ADR-039 (решения
A3/B2/C2). HTTP-параметр `search` у эндпоинта намеренно не добавляется — это задача 02
(в этой задаче меняется только внутренний контракт чтения и компиляционная адаптация).

## Что не входит в задачу
- HTTP query-параметр `search` у `GET /api/commodities` и тесты эндпоинта про поиск (задача 02).
- Postgres-тесты поиска на реальном PostgreSQL (задача 03).
- Frontend: `api/commodities.ts`, `hooks/useCommodities.ts`, поле поиска в UI (задачи 04–05).
- Схема БД, миграции, индексы, `pg_trgm`, новые пакеты, изменение прав доступа, batch/suggest-пути.

## Итоги ревью
Ревью провёл @code-reviewer (независимый агент), раунд 1, вердикт APPROVED, blockers отсутствуют.
Ревьюер самостоятельно выполнил независимый прогон: `dotnet build ReceiptCollector.Analytics.sln` —
0 ошибок; `dotnet test ReceiptCollector.Analytics.sln` — Passed 888, Failed 0, Skipped 0;
точечно Commodity-тесты — Passed 64, Failed 0.

Итоги проверки ревьюера:
- Scope: изменены ровно 5 файлов из раздела «Затрагиваемые файлы» плана; HTTP-параметр `search`
  не добавлен (задача 02), Postgres-тесты (задача 03), frontend (04–05) — scope creep отсутствует.
- ADR-039 A3/B2/C2 соблюдены: единый `GetPageAsync` → `(Items, TotalCount)`, `COUNT` до `Skip/Take`
  по одному `IQueryable`; `ILike(c.Name, pattern, escapeCharacter: "\\")`, порядок экранирования
  `\` → `%` → `_` трассирован на примере `a\b%c_d` → `%a\\b\%c\_d%`; `MaxSearchTermLength = 200`,
  `NormalizeSearchTerm` (null/Trim/пусто → null); сортировка `PurchasedAt DESC, Name ASC, Id ASC`;
  скоуп `Receipt.UserId` и семантика `ApplyFilter` не изменились.
- NFR-2: при `searchTerm is null` предикат по имени не добавляется, проекция `CommodityItemDto`
  прежняя, `X-Total-Count` не изменился.
- NFR-1: `git diff --stat -- '*csproj' '*/Migrations/*' '*.sql' 'Analytics/frontend/package.json'` — пусто.

Неблокирующие замечания (действий в задаче 01 не требуют):
1. `BuildLikePattern` можно вынести в `internal` и покрыть чистым юнит-тестом без Docker.
   Решение: в задаче 01 не делаем — план намеренно откладывает тесты поиска на задачу 03, где кейс
   «литеральные `%`/`_`/`\`» поймает ошибку порядка экранирования.
2. Обрезка `trimmed[..200]` теоретически может разрезать суррогатную пару.
   Решение: действий не требует — на SQL-параметр не влияет (отмечено в «Рисках и подводных камнях» плана).

По вердикту APPROVED статус задачи 01 переведён в `approved` (таблица «Ход выполнения» и раздел задачи).

## Заметки для коммита
- Рекомендуемое сообщение коммита: `Analytics: unify commodity paged read with name search filter (ADR-039 task 01)`
- На что обратить внимание при ручной проверке: порядок экранирования спецсимволов (`\` первым,
  затем `%`, затем `_`), `escapeCharacter` как строка из одного символа `"\\"`, `COUNT` до
  `Skip/Take` по тому же `IQueryable`, фильтр по имени только при непустом (после Trim) терме
  (NFR-2 — без `search` SQL и тело ответа прежние), сохранение скоупа пользователя
  `c.Receipt.UserId == userId`, отсутствие логирования поискового терма (ADR-039 п. 9),
  аддитивность HTTP-контракта (сигнатура `GetAll` не менялась), третий ключ сортировки `Id`.