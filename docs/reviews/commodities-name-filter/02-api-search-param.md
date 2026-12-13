# Задача 02 - API: параметр `search` у `GET /api/commodities` + тесты эндпоинта

- **Задача**: docs/plans/commodities-name-filter.md#задача-02-api-параметр-search-у-get-apicommodities--тесты-эндпоинта
- **Дата**: 2026-12-13
- **Ревью**: проведено @code-reviewer (независимый агент), раунд 1, вердикт **APPROVED**, blockers нет.
  Статус задачи — `approved` (ожидает ручного ревью и коммита человеком).

## Что сделано

`GET /api/commodities` аддитивно расширен необязательным query-параметром `search` (FR-1):
параметр добавлен в `CommodityEndpoints.GetAll` перед `CancellationToken` и пробрасывается в
`service.GetPageAsync(...)` как есть — без валидации, обрезки и трима в эндпоинте (нормализация
терма остаётся единственной в `CommodityReadService`, ADR-039 п. 3). `X-Total-Count` формируется
из `TotalCount` кортежа единого чтения, а не из размера страницы. Все прежние проверки
(`userId`, `limit > 0`, `offset >= 0`, `categoryFilter`), тексты `400`, путь/метод, дефолты
`limit = 10`/`offset = 0`, формат тела и отсутствие admin-gate на списке не изменялись; новых
кодов ответа нет. Тесты эндпоинта обновлены под новую арность и дополнены кейсами про `search`.

## Изменённые файлы

- `Analytics/src/ReceiptCollector.Analytics.Api/Modules/Commodities/CommodityEndpoints.cs` — в
  `GetAll` добавлен параметр `[FromQuery] string? search = null` **перед** `CancellationToken`
  (CT остаётся последним); `search` проброшен в `service.GetPageAsync(userId.Value, limit, offset,
  filter, search, cancellationToken: cancellationToken)` без модификаций; добавлен комментарий о том,
  что нормализация выполняется только в сервисе. `X-Total-Count` по-прежнему ставится из `totalCount`
  кортежа. Остальные эндпоинты модуля (`UpdateCategory`, `ListCategories`) не изменялись.
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityEndpointsTests.cs` — существующие
  позиционные вызовы `GetAll(...)` обновлены под новую арность (7 аргументов, `search` перед `CT`);
  в `400`-ветки (`not_authenticated`, `invalid_category_filter`, `negative_offset`) передан
  непустой `search` и сохранена/добавлена проверка `DidNotReceiveWithAnyArgs().GetPageAsync(...)`
  (search не влияет на `400`). Добавлены новые кейсы: `search` передаётся в сервис как есть
  (`"  молок  "` → сервис получил ровно эту строку, `Received(1)`); `search = null`/`""` → сервис
  получает значение как есть, поведение прежнее (NFR-2, Theory на 2 кейса); `X-Total-Count` берётся
  из `TotalCount`, а не из размера страницы (страница 1 элемент, `total = 7` → заголовок `7`);
  `search` вместе с `categoryFilter = uncategorized` уходят в сервис в одном вызове.
- `docs/plans/commodities-name-filter.md` — статус задачи 02 переведён в `review` (таблица
  «Ход выполнения» и раздел задачи).

## Как проверено

- `cd Analytics && dotnet build ReceiptCollector.Analytics.sln` — успешно, 0 ошибок (30 предупреждений
  NU1902/NU1903 по транзитивным зависимостям — существующие, к задаче не относятся).
- `cd Analytics && dotnet test tests/ReceiptCollector.Analytics.Api.Tests --filter "FullyQualifiedName~CommodityEndpointsTests"` —
  Passed: 63, Failed: 0, Skipped: 0. Примечание: фильтр `~CommodityEndpointsTests` сматчил также
  подстроку в `PrecategorizedCommodityEndpointsTests` (потому 63, а не 22); все прошли.
- Точный прогон только класса `CommodityEndpointsTests`
  (`--filter "FullyQualifiedName~ReceiptCollector.Analytics.Api.Tests.CommodityEndpointsTests."`) —
  Passed: 22, Failed: 0, Skipped: 0 (17 прежних кейсов + 5 новых).
- `cd Analytics && dotnet test ReceiptCollector.Analytics.sln` — **Passed: 893, Failed: 0, Skipped: 0,
  Total: 893** (Docker запущен, Postgres/Testcontainers-тесты выполняются). Прирост +5 к 888 из задачи 01
  — ровно новые кейсы `search`.
- NFR-1: `git diff --stat -- '*csproj' '*/Migrations/*' '*.sql' 'Analytics/frontend/package.json'` —
  пусто (нет новых зависимостей/миграций/скриптов/правок csproj/package.json).
- Scope: `grep` по solution подтвердил, что все позиционные вызовы `CommodityEndpoints.GetAll` находятся
  в отредактированном тестовом файле и используют верную арность; других production-потребителей нет.

## Отклонения от плана

Отклонений нет. Реализация полностью следует разделу «Задача 02» плана и ADR-039 (п. 1 контракт API,
п. 3 слой API). `search` в эндпоинте не валидируется и не нормализуется; `X-Total-Count` берётся из
`TotalCount` кортежа; новых кодов ответа не добавлено; admin-gate на список не появляется.

Дополнительно (в рамках духа плана, не scope creep): в `400`-кейсы `negative_offset` добавлена проверка
`DidNotReceiveWithAnyArgs().GetPageAsync(...)` — план требовал «расширить существующие проверки
`DidNotReceiveWithAnyArgs()`» для невалидных `limit/offset/categoryFilter`; в `negative_offset` такой
проверки ранее не было, и её добавление с непустым `search` прямо реализует тезис «search не влияет на
400-ветки». Отдельный кейс на невалидный `limit <= 0` не добавлялся (в плане не запрошен, существующее
покрытие `offset`/`categoryFilter`/`userId` сохранено).

## Что не входит в задачу

- Изменения `CommodityReadService`/контракта чтения `ICommodityReadService` (сделано в задаче 01).
- Postgres-тесты поиска на реальном PostgreSQL (задача 03).
- Frontend: `api/commodities.ts`, `hooks/useCommodities.ts`, поле поиска в UI (задачи 04–05).
- Новые коды ответов, ProblemDetails, изменение текстов существующих ошибок.
- Поиск на `PUT`/batch/`suggest`/`categories`; схема БД, миграции, индексы, `pg_trgm`, новые пакеты,
  изменение прав доступа.

## Итоги ревью

Ревью провёл @code-reviewer (независимый агент), **раунд 1, вердикт APPROVED**, blockers отсутствуют.

Итоги независимой проверки ревьюера:

- **Scope**: дифф затронул ровно два файла кода — `CommodityEndpoints.cs` (только `GetAll`) и
  `CommodityEndpointsTests.cs`. `UpdateCategory`, `ListCategories`, batch/suggest-эндпоинты,
  `CommodityItemDto`, контракт `ICommodityReadService` и `CommodityReadService` не изменены.
- **Реализация**: `[FromQuery] string? search = null` стоит перед `CancellationToken` (CT последний);
  `search` проброшен в `GetPageAsync` без трима/валидации/обрезки; `X-Total-Count` — из `totalCount`
  кортежа, не из `items.Count`.
- **Аддитивность (NFR-2)**: путь/метод, дефолты `limit = 10`/`offset = 0`, условия и тексты всех четырёх
  `400`, формат тела, отсутствие admin-gate на списке — не изменились; новых кодов ответа нет.
- **NFR-1**: `git diff --stat -- '*csproj' '*/Migrations/*' '*.sql' 'Analytics/frontend/package.json'` — пусто.
- **Тесты**: все 9 позиционных вызовов `GetAll` имеют 7 аргументов с `search` перед `CT` (ложной зелени
  из-за порядка аргументов нет); 5 новых кейсов реально проверяют заявленное (упали бы при триме в
  эндпоинте и при `items.Count`); `DidNotReceiveWithAnyArgs().GetPageAsync(...)` во всех трёх `400`-ветках;
  смысл прежних кейсов сохранён (+5 кейсов: 22 против 17 в классе).
- **Проверки ревьюера**: `dotnet build ReceiptCollector.Analytics.sln` — 0 ошибок;
  `dotnet test ReceiptCollector.Analytics.sln` — **Passed: 893, Failed: 0, Skipped: 0**;
  класс `CommodityEndpointsTests` — **Passed: 22, Failed: 0**.
- **Гигиена**: отладочного/закомментированного кода нет, поисковый терм не логируется (ADR-039 п. 9),
  инъекции исключены параметризацией на уровне сервиса.

Неблокирующие замечания (в задаче 02 не исправляются):

1. Ветка `limit <= 0` → `400` не покрыта тестом (не была покрыта и до задачи 02; план её не требовал).
2. Прежний кейс `GetAll_sets_x_total_count_header` (пустая страница, total = 7) слабее нового
   `GetAll_sets_x_total_count_from_total_count_not_page_size`; дублирования, ломающего смысл, нет.

Статус задачи — `approved`; далее ручной ревью человеком и его коммит.

## Заметки для коммита

- Рекомендуемое сообщение коммита:
  `Analytics: add search query param to GET /api/commodities (ADR-039 task 02)`
- На что обратить внимание при ручной проверке:
  - порядок параметров `GetAll`: `search` стоит **перед** `CancellationToken` (CT всегда последний) —
    тесты вызывают эндпоинт позиционно, рассинхрон арности ловится компилятором;
  - `search` не валидируется и не нормализуется в эндпоинте (нет `400` за длину/спецсимволы) —
    трим/обрезка до 200 выполняются только в `CommodityReadService` (ADR-039 п. 3, C1/C2);
  - `X-Total-Count` берётся из `TotalCount` кортежа `GetPageAsync`, а не из `items.Count` (иначе
    счётчик «схлопнется» до размера страницы);
  - аддитивность (NFR-2): без `search` поведение прежнее — тот же путь/метод, дефолты `limit = 10`/
    `offset = 0`, тексты `400`, формат тела, отсутствие admin-gate на списке;
  - поисковый терм не логируется (ADR-039 п. 9);
  - остальные эндпоинты модуля (`UpdateCategory`, `ListCategories`, batch/suggest) не изменялись.