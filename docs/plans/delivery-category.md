# Декомпозиция: категория товаров «Доставка» (`Delivery = 54`) и сид ключевых слов

> Источники: задача [delivery-category](../tasks/delivery-category.md) (критерии приёмки,
> edge cases, решения заказчика 1–7) и [ADR-038](../adr/038-delivery-category.md) — единственный
> источник технических решений (решения A1, B1, C1, D1, п. 3 «Ключевые слова в БД», п. 4
> «Контракты и обратная совместимость», п. 5 «Нет ретроактивности», п. 6 «Наблюдаемость»,
> «План внедрения», «План проверки»).
>
> Дополняющие ADR: **005** (категории — enum в коде, справочника в БД нет), **010** (правило
> «только добавление», группа — данные с бэкенда), **019** (in-memory кэш категорий),
> **022** (словарь «категория → группа», `GetAll()` как источник UI-справочника),
> **027/030** (фоновая предкатегоризация), **032** (дефолт магазина в конвейере),
> **033** (журнал решений), **035** (ключевые слова: таблица, нормализация, сид, `ON CONFLICT`,
> одноразовость сида).
>
> **Этот документ — только декомпозиция.** Новых архитектурных решений он не содержит и не
> заменяет ADR-038. Состав сида однозначен и задан таблицей ADR-038 п. 3: **7 boost + 25 exclude =
> 32 строки**. Любое отклонение от этой таблицы (по словам, категориям, типам списков) — повод
> остановиться и эскалировать к @software-architect, а не решать самостоятельно. Реализация —
> строго по одной задаче за цикл (skill
> `task-review-gate`): реализация → AI-ревью → ручное ревью → коммит человеком.
>
> Изменения — только Analytics (Domain + одна миграция-сид + тесты). Фронтенд, Go-сервисы
> (`backend/`, `bot/`), MongoDB, nginx, docker-compose, конфигурация, схема PostgreSQL и
> существующие миграции **не меняются** (ADR-038, «Последствия»).

## Ход выполнения

| № | Задача | Слаг / файлы | Статус |
| --- | --- | --- | --- |
| 01 | Домен: `Delivery = 54`, имя «Доставка», группа «Транспорт» + тесты справочника и API-каталога | `01-delivery-category-domain` → `docs/reviews/delivery-category/01-delivery-category-domain.md` | committed |
| 02 | Миграция-сид: 32 строки ключевых слов `Delivery`/exclude-целей, тесты миграции и идемпотентности | `02-delivery-category-keywords-seed` → `docs/reviews/delivery-category/02-delivery-category-keywords-seed.md` | committed |
| 03 | Приёмочные тесты: матчинг референсов и «Доставка на такси», регрессия такси, реестр промта, сквозная регрессия + ручная проверка API/UI | `03-delivery-category-acceptance` → `docs/reviews/delivery-category/03-delivery-category-acceptance.md` | committed |

Строки таблицы задают единственный допустимый порядок исполнения: задача N стартует только после
того, как задача N-1 проверена человеком и **закоммичена**. Параллельного выполнения нет
(02 семантически опирается на код 54 из 01; 03 проверяет поведение сида из 02).
Значения `in-progress` / `review` / `approved` / `committed` выставляют исполнитель и
`project-manager`; при старте все задачи — `pending`.

## Сводка и порядок исполнения

| № | Задача | Слой | Приор. | Оценка (чел.-дн.) | Зависит от |
| --- | --- | --- | --- | --- | --- |
| 01 | Домен: enum + `DisplayNames` + `CategoryGroups` + тесты | Domain / Tests | P0 | 0.25–0.5 | — |
| 02 | SQL-сид `add_delivery_category_keywords` + тесты миграции | Migrations / Tests | P0 | 0.75–1.0 | 01 |
| 03 | Матчинг/разграничения, реестр промта, регрессия, ручная приёмка | Tests / Manual | P0 | 0.5–1.0 | 02 |

**Критический путь:** 01 → 02 → 03. Суммарно ≈ 1.5–2.5 чел.-дн. до ручной приёмки.
Параллельных блоков нет: одна и та же категория проходит путь «enum → данные → проверка
поведения», промежуточных независимых срезов нет.

## 0. Инварианты (из ADR-038 — обязательны, не обсуждаются)

1. **Только добавление** (ADR 010/038 A1): коды 0–53 и `Other = 255` неизменны, `Undefined = 0`
   сохраняется, новое значение — ровно `Delivery = 54`. Никакой перенумерации, переименований,
   слияний с `Other`/`Taxi`.
2. **Группа — существующая «Транспорт»** (ADR 038 B1, решение заказчика 2): только запись в
   `CategoryGroups`; новая группа/константа группы не создаётся, `GetGroup` не меняется,
   фронтенд не правится (группировка приходит данными).
3. **Никаких изменений схемы БД** (ADR 038 D1): миграция — **только `INSERT`** в существующую
   `commodity_category_keywords`; таблицы, индексы, CHECK, FK не создаются/не меняются;
   справочника категорий в БД нет (ADR 005), `category_id` — `int` без FK, код 54 допустим.
4. **Никакой ретроактивности** (ADR 038 п. 5, решение заказчика 4): ни одного
   `UPDATE`/`DELETE` по `commodities` и `precategorized_commodities`; никакого пересчёта кэша,
   журнала решений, отчётов задним числом. В SQL-скрипте допустим только `INSERT`.
5. **Контракты не меняются** (ADR 038 п. 4): `CategoryDto { Id, Key, Name, Group }`, `suggest`
   (в т.ч. batch и `aiAvailable = false`/503 при пустом `AI:BaseUrl`), `PUT .../categories`
   (assign-only), семантика сброса категории — без правок. Изменение аддитивное (новое значение
   enum в справочнике).
6. **Состав сида — ровно таблица ADR-038 п. 3**: 7 boost + 25 exclude = 32 строки
   (категория, тип списка, `word`, `normalized_word` — буквально из таблицы). Сид
   **не «улучшать»**: слова «такси» не добавлять, новых boost/exclude «на всякий случай» не
   добавлять, существующий сид `20261112120000_add_commodity_category_keywords.sql` не
   редактировать.
7. **Фильтр страницы товаров не трогаем** (решение заказчика 6): `CommodityCategoryFilter`
   (`Any`/`Uncategorized`/`Undefined`) и `CommodityEndpoints.TryParseCategoryFilter` остаются
   как есть; `categoryFilter=Delivery` остаётся невалидным значением (400). Фильтры журнала
   решений и страницы предкатегорий подхватывают код 54 автоматически из справочника.
8. **Код `BuildPayload` не меняется** (ADR 035 FR-2, ADR 038 C1): разграничения живут только в
   БД; реестр категорий и валидация ответа ИИ подхватывают `Delivery` автоматически.
9. **Наблюдаемость не расширяется** (ADR 038 п. 6): новых метрик/логов/настроек нет,
   `AGENTS.md` / `.env*` / `docker-compose.yml` / `appsettings*.json` не меняются.

## 1. Карта изменений по файлам

### Добавляется

| Файл | Содержимое |
| --- | --- |
| `Analytics/src/ReceiptCollector.Analytics.Migrations/Scripts/20261212120000_add_delivery_category_keywords.sql` | Единственный `INSERT ... ON CONFLICT DO NOTHING` в `commodity_category_keywords`: 7 boost для `Delivery` (54) + 25 exclude для `Other` (255), `Taxi` (35), `Carsharing` (36), `Telecommunication` (39). С маркерами `-- seed:begin` / `-- seed:end` (по образцу ADR 035 — нужны тесту идемпотентности). Без DDL. |
| `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs` | Тесты миграции-сида на Testcontainers (`postgres:16-alpine`): состав/количество, точечные слова, отсутствие DDL/DML кроме INSERT, идемпотентность повтора; в задаче 03 сюда же добавляются тесты матчинга на реальном сиде. |
| `docs/reviews/delivery-category/01-delivery-category-domain.md`, `…/02-delivery-category-keywords-seed.md`, `…/03-delivery-category-acceptance.md` | Сводки изменений по задачам (создаёт исполнитель задачи, не декомпозитор). |

### Меняется

| Файл | Изменение |
| --- | --- |
| `Analytics/src/ReceiptCollector.Analytics.Domain/Modules/Commodities/CommodityCategory.cs` | enum-член `Delivery = 54` (после `HouseholdChemicals = 53`, до `Other = 255`) с комментарием из ADR-038 п. 1; `DisplayNames`: `{ Delivery, "Доставка" }` после `HouseholdChemicals`, перед `Other`; `CategoryGroups`: `{ Delivery, TransportGroup }` в конце блока «Транспорт», комментарий блока «8 категорий». |
| `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityCategoryTests.cs` | Счётчик enum 55 → 56 (переименовать тест правдиво); ассерты кода/имени/группы `Delivery`; `Enum.TryParse("Delivery")` + `Enum.IsDefined`; обновить XML-doc класса. |
| `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityEndpointsTests.cs` | В `ListCategories_returns_key_equal_to_enum_name` — ассерт `{ Key = "Delivery", Id = 54, Name = "Доставка", Group = "Транспорт" }`. |
| `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/ReceiptCollector.Analytics.Api.Tests.csproj` | `<None Include="..\..\src\ReceiptCollector.Analytics.Migrations\Scripts\20261212120000_add_delivery_category_keywords.sql" Link="Scripts/%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />` — без этого тест миграции не найдёт файл. |
| `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityCategorizationServiceTests.cs` | В `Suggest_passes_catalog_of_categories_without_undefined_to_ai` — `names.Contains("Delivery")` (реестр `CategoryNames` из `GetAll()`); счётчик уже сверяется с `GetAll().Count(...)`. |
| `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/OpenAiCompatibleAiClientTests.cs` | Новый кейс: ответ модели `{"category": "Delivery"}` принимается и парсится в `CommodityCategory.Delivery` (путь `Enum.TryParse` + `Enum.IsDefined`). |

### Явно НЕ затрагивается

- `Analytics/frontend/**` — `groupCategories`/`renderCategorySelectOptions` универсальны, хардкода
  категорий/групп нет; фильтр страницы товаров не меняется (решение 6).
- `Analytics/src/ReceiptCollector.Analytics.Infrastructure/AI/OpenAiCompatibleAiClient.cs` —
  `BuildPayload`/`BuildUserContent` не правятся (ADR 038 C1, ADR 035 FR-2).
- `CommodityCategoryFilter` (`Application/Modules/Commodities/Models/CategorizationModels.cs`) и
  `CommodityEndpoints.TryParseCategoryFilter` — не расширяются на `Delivery`.
- `CommodityCategoryResolver`, `InMemoryCommodityCategoryCache`, `PrecategorizationBackgroundService`,
  `CategorizationDecisionRecorder` — только регрессия, без правок.
- `Analytics/src/ReceiptCollector.Analytics.Migrations/Scripts/20261112120000_add_commodity_category_keywords.sql`
  и `MigrationRunner`/`MigrationScriptsOptions` — не меняются (проект копирует `Scripts/**`
  в output автоматически).
- `backend/`, `bot/`, `docker/`, nginx, `docker-compose.yml`, `.env*`, `appsettings*.json`,
  `AGENTS.md`, `docs/adr/**`, `docs/tasks/**`.

## 2. Задача 01 — Домен: `Delivery = 54`, «Доставка», группа «Транспорт»

**Цель инкремента:** категория появляется в справочнике категорий и во всех местах, которые
строятся из справочника (селекты чеков/товаров, фильтры журнала решений и предкатегорий,
отчётные агрегации по `category_id/category_name`), в группе «Транспорт». AI-реестр и валидация
ответа подхватывают `Delivery` автоматически, без правок кода ИИ.

**Границы:** только enum + helper + два тестовых файла справочника. Ключевые слова, SQL и
матчинг — в задачах 02/03. Ручная проверка UI — в задаче 03.

### Шаг 1. `CommodityCategory.cs` — enum

1. После `HouseholdChemicals = 53` и до `Other = 255` добавить (текст из ADR-038 п. 1, п. 1):

   ```csharp
   // Доставка — код 54 (см. ADR 038)
   Delivery = 54, // Доставка: курьерская доставка, доставка транспортной компанией,
                  // доставка товара клиенту/в пункт выдачи, услуги ПВЗ/постаматов/почтовых отправлений
   ```

2. Комментарий-раздел «Транспорт — коды 31–37» **не трогать** (54 вне исторического диапазона,
   группа задаётся словарём, ADR 022 B1). `Other = 255` — последним, без изменений.

### Шаг 2. `CommodityCategoryHelper` — имя и группа

1. `DisplayNames`: `{ CommodityCategory.Delivery, "Доставка" }` — после `HouseholdChemicals`,
   перед `Other` (конвенция «новые перед Other»). Порядок словаря = порядок опций; внутри группы
   «Транспорт» «Доставка» окажется последней, после «Парковки» — это ожидаемо и не требует
   перестановок.
2. `CategoryGroups`: `{ CommodityCategory.Delivery, TransportGroup },` в конце блока
   «Транспорт», с пометкой `// NEW 54` в стиле соседних строк; комментарий блока обновить
   «Транспорт (8 категорий)».
3. `GetGroup` / `GetDisplayName` / `GetAll` — **не менять** (ADR-038 п. 1: «не меняются»).

### Шаг 3. Тесты

1. `CommodityCategoryTests.cs`:
   - `CommodityCategory_EnumCount_ShouldBe55` → имя и ожидание **56** (было 55 значений);
     обновить XML-doc класса (перечень «56 значений — добавлена Доставка…»).
   - Новый тест (или расширение `HouseholdChemicalsCategory_HasExpectedCodeAndGroup` рядом):
     `(int)CommodityCategory.Delivery == 54`, `GetDisplayName(...) == "Доставка"`,
     `GetGroup(...) == "Транспорт"`, `(int)CommodityCategory.Other == 255` (защита от
     перенумерации).
   - Парсинг: `Enum.TryParse<CommodityCategory>("Delivery", out var parsed)` → `true`,
     `Enum.IsDefined(parsed)` → `true`, `parsed == CommodityCategory.Delivery` (путь, которым
     пользуются suggest/apply/парсер ключевых слов).
   - `GetGroup_ReturnsExpectedGroupsForNewCategories`: добавить
     `Assert.Equal("Транспорт", …GetGroup(CommodityCategory.Delivery))`.
   - `GetAll_ContainsEveryEnumMemberWithDisplayName` и `Enum_Values_AreUnique` проходят
     **без правок** — это регрессионная сетка.
2. `CommodityEndpointsTests.cs` (`ListCategories_returns_key_equal_to_enum_name`): ассерт
   `Key == "Delivery" && Id == 54 && Name == "Доставка" && Group == "Транспорт"`.
3. Ожидаемо **не** требуют правок (проверить прогоном, а не редактировать):
   `CommodityCategoryKeywordEndpointsTests` (каталог и порядок берутся из `GetAll()`),
   `CommodityCategoryKeywordServiceTests`, `CommodityCategorizationServiceTests`
   (счётчик сверяется с `GetAll()`).

### Критерий выхода задачи 01

```bash
cd Analytics && dotnet test
```

Все тесты зелёные (включая Testcontainers-наборы, если поднят Docker). `dotnet build` без
предупреждений, новых предупреждений не добавлять. В сводке
`docs/reviews/delivery-category/01-delivery-category-domain.md` указать: изменённые файлы,
результат прогона, явное подтверждение инвариантов 1, 2, 5, 8 (коды не тронуты, группы не
тронуты, контракты не тронуты, `BuildPayload` не тронут).

## 3. Задача 02 — Миграция-сид ключевых слов `Delivery`

**Цель инкремента:** разграничения «Доставка vs Такси/Каршеринг/Прочее/Связь» заведены
**в БД** так же, как у остальных категорий (решение заказчика 5), аддитивным `INSERT`.
Схема БД, существующий сид и данные `commodities`/`precategorized_commodities` не меняются.

**Границы:** только новый SQL-скрипт + копирование его в output тестов + новый тестовый файл
миграции. Тесты матчинга на сиде и ручная проверка — задача 03.

### Шаг 1. Файл скрипта и его имя

`Analytics/src/ReceiptCollector.Analytics.Migrations/Scripts/20261212120000_add_delivery_category_keywords.sql`

- Конвенция имени: `<timestamp>_add_delivery_category_keywords.sql`; `timestamp` — момент
  реализации в формате `yyyyMMddHHmmss`, **строго больше** последнего в каталоге
  (`20261112120000_add_commodity_category_keywords.sql`) — `MigrationRunner` применяет файлы в
  ordinal-порядке имени. Рекомендуемое значение: `20261212120000` (дата задачи). Уже
  закоммиченный скрипт не переименовывать и не редактировать (ADR 035: применённые миграции
  неизменны).
- Заголовочный комментарий (кратко): ADR-038 п. 3; почему только `INSERT` (схема уже есть,
  ADR 038 D1); почему нет FK на категорию (ADR 005); почему `ON CONFLICT DO NOTHING`
  (страховка повтора, ADR 035); почему сид одноразовый (`migration_scripts_history`,
  ADR 035 B1); почему ретроактивности нет (ADR 038 п. 5).

### Шаг 2. Содержимое скрипта

1. Один `INSERT INTO commodity_category_keywords (id, category_id, list_type, word, normalized_word) VALUES … ON CONFLICT DO NOTHING;`
   с маркерами `-- seed:begin` / `-- seed:end` вокруг блока (по образцу существующего сида —
   нужны тесту идемпотентности; на выполнение не влияют).
2. Строки — **строго по таблице ADR-038 п. 3** (значения `category_id`, `list_type`, `word`,
   `normalized_word` копировать буквально, `word` = `normalized_word` для всех строк):
   - `Delivery (54)`, `boost`, 7 слов: `доставк`, `курьер`, `пункт выдач`, `пвз`, `постамат`,
     `почтомат`, `почтовое отправлен`;
   - `Other (255)`, `exclude`, 7 слов: те же;
   - `Taxi (35)`, `exclude`, 6 слов: `доставк`, `курьер`, `пвз`, `постамат`, `почтомат`,
     `почтовое отправлен` (без `пункт выдач`);
   - `Carsharing (36)`, `exclude`, те же 6;
   - `Telecommunication (39)`, `exclude`, те же 6.
   - **Итого 7 boost + 25 exclude = 32 строки** (итог таблицы ADR-038 п. 3).
3. Группировать строки по категориям с короткими комментариями (как в существующем сиде),
   `gen_random_uuid()` для `id`.
4. **Запрещено** в скрипте: `CREATE`/`ALTER`/`DROP`, `UPDATE`, `DELETE`, любые записи в
   `commodities`/`precategorized_commodities`, любые слова, которых нет в таблице ADR
   (в частности слово «такси» — решение 7 уже покрыто токенами доставки).
5. Нормализация слов — по правилам ADR 035 (`trim + lowercase + collapse пробелов`);
   `CommodityNameNormalizer` к словам не применяется.

### Шаг 3. Копирование скрипта в output тестов

В `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/ReceiptCollector.Analytics.Api.Tests.csproj`
рядом с двумя существующими `<None Include=…Scripts…>` добавить такой же элемент для нового
скрипта (`Link="Scripts/%(Filename)%(Extension)"`,
`CopyToOutputDirectory="PreserveNewest"`). Проект миграций править не нужно — там уже
`<None Update="Scripts\**\*">`.

### Шаг 4. Тесты миграции (`Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs`)

Каркас — по образцу `Infrastructure/CommodityCategoryKeywordSchemaTests.cs`: `IAsyncLifetime`,
`PostgreSqlContainer` (`postgres:16-alpine`), `EnsureCreatedAsync` создаёт таблицу из EF-модели
(скрипт её не создаёт), затем скрипт применяется целиком одним `NpgsqlCommand` (как это делает
`MigrationRunner`). Тесты:

1. `Script_contains_only_insert_statements` — текст скрипта не содержит `CREATE TABLE`,
   `ALTER TABLE`, `DROP`, `UPDATE`, `DELETE` (страховка инвариантов 3 и 4; ретроактивность
   невозможна по построению).
2. `Migration_inserts_delivery_boost_and_excludes_for_target_categories` — после применения:
   всего 32 строки; 7 `boost`; 25 `exclude`; все `boost` имеют `category_id = 54`; `exclude`
   распределены `255: 7`, `35: 6`, `36: 6`, `39: 6`; ни одной строки других категорий/типов.
3. `Migration_seed_words_match_adr_table` — точечные проверки `(category, list_type, normalized_word)`:
   `(54, boost, доставк)`, `(54, boost, пункт выдач)`, `(54, boost, почтовое отправлен)`,
   `(255, exclude, доставк)`, `(35, exclude, курьер)`, `(36, exclude, доставк)`,
   `(39, exclude, почтомат)`; и отсутствие `(54, boost, такси)` / любого слова «такси» в
   сиде (`Words.DoesNotContain(w => w.Contains("такси"))`) — фиксирует запрет «улучшать» сид.
4. `Migration_is_idempotent_on_replay` — вырезать блок между `-- seed:begin` / `-- seed:end`
   и выполнить его ещё дважды: без исключений, количество строк не меняется (32), дубликатов
   нет (`ON CONFLICT DO NOTHING`).
5. `Script_does_not_touch_existing_seed_rows` — заранее вставить «пользовательскую» строку
   другой категории (например, `(53, boost, "губка")`), применить скрипт и убедиться, что она
   на месте и не изменена: скрипт строго аддитивен и не делает `UPDATE`/`DELETE`.
6. Существующий `CommodityCategoryKeywordSchemaTests` (ожидания 167 строк по старому скрипту)
   **не редактируется** — он читает только старый файл и остаётся зелёным.

### Критерий выхода задачи 02

```bash
cd Analytics && dotnet test --filter "FullyQualifiedName~DeliveryCategoryKeywordsMigrationTests"
cd Analytics && dotnet test
```

Оба прогона зелёные. В сводке `docs/reviews/delivery-category/02-delivery-category-keywords-seed.md`:
имя скрипта и его ordinal-позиция относительно `20261112120000…`, фактическое число строк и
распределение (ожидаемо 32 = 7 boost + 25 exclude: `255: 7`, `35: 6`, `36: 6`, `39: 6`),
результат тестов, подтверждение инвариантов 3, 4, 6, 9, и явная пометка, что старый сид и
`MigrationRunner` не тронуты.

## 4. Задача 03 — Приёмочные тесты разграничений, регрессия, ручная приёмка

**Цель инкремента:** подтвердить критерии приёмки про AI-подсказки (4 референсных названия,
«Доставка на такси» → `Delivery`, регрессия обычных строк такси), реестр промта и отсутствие
регрессий в `suggest`/предкатегоризации/кэше, а также выполнить ручную проверку по плану
проверки ADR-038.

**Границы:** продакшн-код не меняется (ожидаемо — только тесты). Если приёмка выявит дефект
задач 01/02 — правка остаётся внутри этой задачи и фиксируется в сводке; если дефект
архитектурный — эскалация к @software-architect, а не самостоятельное решение.

### Шаг 1. Тесты матчинга на реальном сиде

Дополнить `Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs` (тот же фикстур: после
применения скрипта читаем строки через EF, строим `CommodityCategoryKeywordSnapshot` и зовём
`CategoryKeywordMatcher.GetHints(snapshot, CommodityNameNormalizer.NormalizeName(name))`):

1. `Reference_names_boost_delivery_and_exclude_competitors` — параметризованно по 4 референсам
   («Курьерская доставка», «Доставка транспортной компанией», «Доставка товара клиенту»,
   «Доставка товара в пункт-выдачи»):
   - есть подсказка `Delivery`/`boost` (для всех — слово `доставк`; для первого также `курьер`);
   - есть `exclude` у `Taxi`, `Carsharing`, `Other`, `Telecommunication`;
   - **нет** `boost` у `Taxi`/`Carsharing`/`Other`/`Telecommunication`.
2. `Delivery_by_taxi_is_delivery_not_taxi` — «Доставка на такси»: `boost Delivery` присутствует,
   `exclude Taxi` присутствует, `Assert.DoesNotContain(hints, h => h.Category is Taxi or Carsharing && h.ListType == Boost)`
   (решение заказчика 7; ADR-038 п. 2).
3. `Point_hyphen_is_not_matched` — «Доставка товара в пункт-выдачи»: матчится `доставк`, а
   `пункт выдач` **не** матчится (дефис в названии — зафиксированный компромисс ADR-038 п. 3);
   ассерт должен фиксировать это, а не требовать совпадения.
4. `Plain_taxi_strings_are_not_affected` — «Такси», «Поездка Яндекс Такси», «Яндекс Go Такси»:
   `GetHints` по сиду Delivery пуст (ни boost, ни exclude от новых слов); это регрессия
   разграничения Taxi.
5. `Delivery_food_is_not_pulled` (edge case, по желанию, дешёвый ассерт) — «Доставка еды» даёт
   `boost Delivery` только от `доставк` и не даёт подсказок про еду/ресторан (явных слов нет).
   Не превращать в требование изменить сид.

### Шаг 2. Реестр промта и парсинг ответа

1. `CommodityCategorizationServiceTests.Suggest_passes_catalog_of_categories_without_undefined_to_ai`:
   добавить `names.Contains("Delivery")`; сохранить сверку счётчика с
   `CommodityCategoryHelper.GetAll().Count(c => c.Id != Undefined)` (обновлять вручную не нужно).
2. `OpenAiCompatibleAiClientTests`: новый кейс «ответ `{"category": "Delivery"}` → `Delivery`»
   (и/или «регистронезависимый `delivery` → `Delivery`»), чтобы зафиксировать путь
   `Enum.TryParse`+`Enum.IsDefined` для кода 54.
3. Убедиться, что тест `SuggestCategoryAsync_prompt_no_longer_contains_hardcoded_disambiguation_block`
   зелёный **без правок** — код `BuildPayload` не менялся (ADR 035 FR-2).

### Шаг 3. Сквозная регрессия

```bash
cd Analytics && dotnet build
cd Analytics && dotnet test
```

Обязательно зелёные (без правок этих файлов):

- `CommodityCategorizationServiceTests`, `CommodityBatchCategorizationServiceTests`,
  `CommodityCategoryResolverTests` (конвейер `existing → merchant-default → cache → precategorized → ai`);
- `InMemoryCommodityCategoryCacheTests`, `CommodityRepositoryCacheWiringTests`,
  `Infrastructure/CommodityCategoryCacheInitializationHostedServiceTests`;
- `Infrastructure/PrecategorizationBackgroundServiceTests`,
  `Infrastructure/PrecategorizationOptionsTests`, `Infrastructure/PrecategorizationWorkWindowTests`
  (наполнение кэша из `commodities`, фон читает enum динамически);
- `Categories`-тесты журнала решений и предкатегорий (`CategorizationDecisionEndpointsTests`,
  `PrecategorizedCommodityEndpointsTests`) — селекторы строятся из справочника;
- `CommodityCategoryKeywordSchemaTests` (167 строк старого сида), `CommodityCategoryKeywordEndpointsTests`,
  `CommodityCategoryKeywordServiceTests`.

### Шаг 4. Ручная проверка (план проверки ADR-038, п. 1–7)

Окружение: `cd Analytics && dotnet run` в `ReceiptCollector.Analytics.Migrations`, затем API
(или `./up.dev.sh` + `./build-frontend.sh`). Результат — в сводку задачи:

1. `GET /api/commodities/categories` содержит
   `{ id: 54, key: "Delivery", name: "Доставка", group: "Транспорт" }` (эндпоинта
   `GET /api/receipts/categories` в Analytics нет; `GET /api/merchants/categories` —
   категории магазинов, не товаров).
2. UI чеков и UI товаров: «Доставка» в `<optgroup label="Транспорт">`; ручное сохранение
   (одиночное на чеке, одиночное и batch на странице товаров) проходит, после перезагрузки
   отображается «Доставка»; сброс категории работает как раньше.
3. Фильтры журнала решений (`suggestedCategory`/`finalCategory`) и страницы предкатегорий
   содержат «Доставку» и возвращают корректные записи. Отдельно: фильтр страницы товаров
   **не изменился** — UI предлагает только `any`/`uncategorized`/`undefined`, а
   `GET /api/commodities?categoryFilter=Delivery` отвечает `400`.
4. `POST /api/receipts/{id}/categories/suggest` на позициях «Курьерская доставка», «Доставка
   транспортной компанией», «Доставка товара клиенту», «Доставка товара в пункт-выдачи»,
   «Доставка на такси» предлагает `Delivery` (при настроенном AI; при пустом `AI:BaseUrl` —
   `503`, batch — `200` + `aiAvailable = false`). Регрессия: «Такси» / «Поездка Яндекс Такси»
   по-прежнему уходит к `Taxi` (или остаётся без подсказки Delivery).
5. Фоновая предкатегоризация в рабочем окне складывает предложение `Delivery` в
   `precategorized_commodities`; уже накопленные строки очереди не изменились (сравнить
   снимок до/после).
6. Отчёт/аналитика: товар, отнесённый к «Доставке», агрегируется отдельной строкой.
7. Ретроактивность отсутствует: товары, ранее отнесённые к `Other`/`Taxi`/`Telecommunication`/
   `Undefined`, после миграции и рестарта не изменились (SQL-сверка до/после: `SELECT count(*)
   FROM commodities WHERE category_id = 54` — новые строки только за счёт действий после
   деплоя).

### Критерий выхода задачи 03

`cd Analytics && dotnet test` — зелёный; ручные пункты 1–7 выполнены и описаны в
`docs/reviews/delivery-category/03-delivery-category-acceptance.md` (с указанием окружения,
команд и наблюдений). Там же — подтверждение инвариантов 4, 5, 7 (фильтр не расширен,
контракты не менялись, ретроактивности нет).

## 5. Проверки (сводно)

| Проверка | Команда / действие | Затронутые тестовые файлы |
| --- | --- | --- |
| Сборка | `cd Analytics && dotnet build` | — |
| Полный прогон (после каждой задачи) | `cd Analytics && dotnet test` | все наборы `ReceiptCollector.Analytics.Api.Tests` |
| Только миграция-сид (задача 02) | `cd Analytics && dotnet test --filter "FullyQualifiedName~DeliveryCategoryKeywordsMigrationTests"` | `Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs` |
| Справочник/API (задача 01) | `cd Analytics && dotnet test --filter "FullyQualifiedName~CommodityCategoryTests|FullyQualifiedName~CommodityEndpointsTests"` | `CommodityCategoryTests.cs`, `CommodityEndpointsTests.cs` |
| Реестр промта и парсинг (задача 03) | `cd Analytics && dotnet test --filter "FullyQualifiedName~CommodityCategorizationServiceTests|FullyQualifiedName~OpenAiCompatibleAiClientTests"` | `CommodityCategorizationServiceTests.cs`, `OpenAiCompatibleAiClientTests.cs` |
| Ручная проверка API/UI (задача 03) | `ReceiptCollector.Analytics.Migrations` + API (или `./up.dev.sh` + `./build-frontend.sh`), пункты 1–7 плана проверки ADR-038 | — (результат — в сводке задачи 03) |

Изменяемые тестовые файлы: `CommodityCategoryTests.cs`, `CommodityEndpointsTests.cs`,
`CommodityCategorizationServiceTests.cs`, `OpenAiCompatibleAiClientTests.cs`,
`ReceiptCollector.Analytics.Api.Tests.csproj`, новый
`Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs`.

Обязательно зелёные **без правок** (регрессионная сетка): `CommodityCategoryKeywordSchemaTests.cs`
(167 строк старого сида), `CommodityCategoryKeywordEndpointsTests.cs`,
`CommodityCategoryKeywordServiceTests.cs`, `CategoryKeywordMatcherTests.cs`,
`CommodityCategoryResolverTests.cs`, `CommodityBatchCategorizationServiceTests.cs`,
`InMemoryCommodityCategoryCacheTests.cs`, `Infrastructure/PrecategorizationBackgroundServiceTests.cs`,
`Infrastructure/PrecategorizationOptionsTests.cs`, `Infrastructure/PrecategorizationWorkWindowTests.cs`,
`CategorizationDecisionEndpointsTests.cs`, `PrecategorizedCommodityEndpointsTests.cs`.
Все Postgres-тесты используют Testcontainers — нужен доступный Docker.

## 6. Что в задачу НЕ входит

- Автоматическая категоризация существующих товаров, миграция/пересчёт `commodities`,
  `precategorized_commodities`, кэша, журнала решений, отчётов (решение 4, ADR-038 п. 5).
- Фильтр по конкретной категории на странице товаров, расширение `CommodityCategoryFilter`
  (решение 6).
- Правки фронтенда, включая `categoryOptions.tsx` и селекты (универсальны).
- Правки `BuildPayload`/промпта в коде, few-shot-примеры, новые слова в сиде (в т.ч. «такси»).
- Изменения схемы БД, FK/CHECK на коды категорий, справочник категорий в БД.
- Go-сервисы (`backend/`, `bot/`), gRPC, MongoDB, nginx, docker-compose, конфигурация,
  `AGENTS.md`, новые метрики/логи.

## 7. Риски и замечания для разработчика

1. **Состав сида — ровно таблица ADR-038 п. 3:** 7 boost для `Delivery` (54) + 25 exclude
   (`Other` 7, `Taxi` 6, `Carsharing` 6, `Telecommunication` 6) = **32 строки**, слова и
   `normalized_word` — буквально из таблицы. Любое отклонение от таблицы (лишняя/недостающая
   строка, другой список, другой токен, «улучшение» формулировок) — **повод остановиться и
   эскалировать к @software-architect**; самостоятельно состав не расширять и не сокращать.
2. **Почтовые услуги без слов-признаков** (открытый вопрос 2 ADR-038): названия без
   `почт/доставк/пвз/постамат` получат только AI-реестр без keyword-boost. Это ограничение
   словарного подхода (ADR 035), отдельного действия не требуется; администратор может
   дополнить слова через `/commodity-category-keywords` без релиза.
3. **«Доставка воды» и подобное** — `доставк` даст boost Delivery, но категория попадает только
   в suggest/очередь и применяется после подтверждения администратора (edge case задачи,
   ADR-038 «Минусы»). Не пытаться «исправить» это новыми exclude-словами.
4. **`пункт выдач` не матчится на «пункт-выдачи»** (дефис) — осознанный компромисс ADR-038 п. 3;
   тест должен фиксировать текущее поведение, а не требовать совпадения. Не добавлять слово
   `выдач` (слишком широко).
5. **Сид одноразовый** (ADR 035 B1): удалённое администратором слово не воскресает; это
   ожидаемое поведение, не дефект. Восстановление — ручной прогон `INSERT` из миграции.
6. **Старый сид и `MigrationRunner` не трогать**: правка
   `20261112120000_add_commodity_category_keywords.sql` сломает паритетный тест (167 строк) и
   нарушит неизменность применённых миграций. Новый сид — только отдельным скриптом с
   timestamp больше последнего.
7. **Забытый `<None Include>` в тестовом csproj** — типичная причина падения теста миграции
   (`FileNotFoundException` при чтении `Scripts/…`).
8. **Testcontainers требует Docker**; без него миграционные тесты не пройдут — это ограничение
   существующей инфраструктуры тестов, не дефект задачи. При недоступном Docker зафиксировать
   в сводке и прогнать остальные наборы.
9. **Порядок опций**: «Доставка» окажется последней внутри группы «Транспорт» (порядок
   `DisplayNames`) — это нормально; менять порядок существующих записей ради «красоты» нельзя.
10. **Откат** (ADR-038 «План внедрения»): убрать значение из enum/helper и при необходимости
    удалить строки сида отдельной осознанной миграцией; строки `commodities` с `category_id = 54`
    (если появятся) требуют ручного решения — до отката их лучше не допускать.
