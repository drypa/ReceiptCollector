# Задача 02 — Миграция-сид ключевых слов `Delivery`

- **Задача**: docs/plans/delivery-category.md#3 (раздел «3. Задача 02 — Миграция-сид ключевых слов `Delivery`»)
- **Дата**: 2026-12-13
- **Ревью**: раундов — 1, вердикт APPROVED (0 blockers)

## Что сделано

Добавлена аддитивная миграция-сид ключевых слов категории «Доставка»: один
`INSERT ... ON CONFLICT DO NOTHING` в существующую таблицу
`commodity_category_keywords` с 32 строками строго по таблице ADR-038 п. 3 —
7 boost для `Delivery` (54) и 25 exclude для `Other` (255), `Taxi` (35),
`Carsharing` (36), `Telecommunication` (39). Схема БД, индексы, CHECK и
существующий сид не меняются; скрипт не изменяет и не удаляет существующие
строки, `commodities`/`precategorized_commodities` не затрагиваются
(инварианты 3 и 4). Слово «такси» в сид не добавлено: кейс «Доставка на такси»
покрывается существующими признаками доставки. Скрипт копируется в output
тестовой сборки; новый Testcontainers-набор проверяет состав, распределение,
точечные слова, идемпотентность повтора и аддитивность.

## Изменённые файлы

- `Analytics/src/ReceiptCollector.Analytics.Migrations/Scripts/20261212120000_add_delivery_category_keywords.sql` —
  новый скрипт: единственный `INSERT` 32 строк (7 boost `Delivery` 54; 25 exclude:
  `Other` 255 — 7, `Taxi` 35 — 6, `Carsharing` 36 — 6, `Telecommunication` 39 — 6),
  `word == normalized_word`, маркеры `-- seed:begin` / `-- seed:end`, без DDL и без
  destructive-DML. Timestamp строго больше предыдущего сида
  `20261112120000_add_commodity_category_keywords.sql`.
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/ReceiptCollector.Analytics.Api.Tests.csproj` —
  добавлен `<None Include="..\..\src\ReceiptCollector.Analytics.Migrations\Scripts\20261212120000_add_delivery_category_keywords.sql"
  Link="Scripts/%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />`
  рядом с двумя существующими скриптами.
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs` —
  новый набор из 5 тестов: `Script_contains_only_insert_statements`,
  `Migration_inserts_delivery_boost_and_excludes_for_target_categories`,
  `Migration_seed_words_match_adr_table`, `Migration_is_idempotent_on_replay`,
  `Script_does_not_touch_existing_seed_rows`.
- `docs/plans/delivery-category.md` — статус задачи 02 в таблице «Ход выполнения»
  переведён `pending → in-progress → review → approved`; других правок плана нет.

Старый сид `20261112120000_add_commodity_category_keywords.sql` и
`Infrastructure/CommodityCategoryKeywordSchemaTests.cs` не менялись.

## Как проверено

- `cd Analytics && dotnet build` — 0 ошибок, 30 предупреждений (все предсуществующие
  NU1902/NU1903 по уязвимым зависимостям, как и до задачи); новых предупреждений нет.
- `cd Analytics && dotnet test --filter "FullyQualifiedName~DeliveryCategoryKeywordsMigrationTests"` —
  Passed 5, Failed 0, Skipped 0.
- `cd Analytics && dotnet test` — Passed 876, Failed 0, Skipped 0 (871 после задачи 01
  + 5 новых тестов; паритетный тест старого сида на 167 строк зелёный).
- Проверка состава скрипта: 32 вызова `gen_random_uuid()` (32 строки сида);
  `git diff` по старому сиду пуст.
- Самостоятельный прогон @code-reviewer: `dotnet build` — 0 ошибок (те же 30
  существующих NU1902/NU1903), `dotnet test` — 876 passed, `git diff --check` — чисто.
  Ревьюер машинной сверкой подтвердил точное совпадение скрипта с таблицей ADR-038 п. 3
  (54 boost 7; 255 exclude 7; 35:6; 36:6; 39:6; `word == normalized_word`; «такси» нет;
  один `INSERT`; маркеры `seed:begin`/`seed:end` по одному).

## Итоги ревью

- Исправлено по замечаниям ревьюера: не требовалось (раунд 1, 0 blockers).
- Оставлено без изменений (non-blocking suggestions ревьюера, с обоснованием):
  1. Полное сравнение наборов зафиксировано только для boost-слов `Delivery`; exclude
     проверяются количеством и точечными словами. Состав всё равно сверен ревьюером
     построчно, а количество (25) и закрытость пар `(category, list_type)` закреплены
     тестами, поэтому отдельное полное сравнение exclude-наборов не добавлялось.
  2. Нет отдельного ассерта `word == normalized_word`: в скрипте это выполнено,
     ревьюер подтвердил сверкой; отдельный тест счёл избыточным.
  3. Кейс `ON CONFLICT` с заранее конфликтующей строкой не покрыт отдельным тестом:
     идемпотентность повторного выполнения блока покрыта
     (`Migration_is_idempotent_on_replay`), аддитивность — тестом сохранности
     существующей строки.
  4. В тесте «только INSERT» не проверяется имя целевой таблицы: это покрыто косвенно
     исполнением скрипта в Postgres (вставка идёт в существующую таблицу из EF-модели).
- Вопрос ревьюера к ADR-038 о формулировке «Маркера «сид» нет» (в ADR сказано, что
  маркера нет, а по плану в скрипте есть `-- seed:begin` / `-- seed:end` для теста
  идемпотентности) эскалирован @software-architect отдельно; на реализацию не влияет.
- Инварианты 3, 4, 6, 9 подтверждены: схема/индексы/CHECK не меняются, скрипт содержит
  только `INSERT`, состав — ровно таблица ADR-038 п. 3 (7 boost + 25 exclude = 32),
  «такси» не добавлено, старый сид и `MigrationRunner` не тронуты, ретроактивности нет.

## Заметки для коммита

- Рекомендуемое сообщение коммита:

  ```
  feat(analytics): seed Delivery category keywords (32 rows)

  - add 20261212120000_add_delivery_category_keywords.sql: single INSERT ... ON CONFLICT DO NOTHING
    into commodity_category_keywords, strictly per ADR-038 p. 3
  - 7 boost Delivery (54); 25 exclude: Other (255) 7, Taxi (35) 6, Carsharing (36) 6,
    Telecommunication (39) 6; word == normalized_word; no "такси"; seed:begin/end markers
  - additive only: no DDL, no changes to existing rows, commodities or precategorized_commodities;
    old seed and MigrationRunner untouched; no retroactivity
  - copy script into test output; add DeliveryCategoryKeywordsMigrationTests (composition,
    distribution, point words, replay idempotency, additivity)
  ```

- На что обратить внимание при ручной проверке:
  1. В скрипте только `INSERT ... ON CONFLICT DO NOTHING`: нет `CREATE`/`ALTER`/`DROP`,
     `UPDATE`, `DELETE`; маркеры `-- seed:begin` / `-- seed:end` присутствуют по одному.
  2. Ровно 32 строки: 7 boost `Delivery` (54) + 25 exclude (`Other` 255 — 7,
     `Taxi` 35 — 6, `Carsharing` 36 — 6, `Telecommunication` 39 — 6); `word` совпадает
     с `normalized_word`.
  3. Слова «такси» в сиде нет; «Доставка на такси» различается существующими признаками
     доставки (`доставк` → boost Delivery + exclude Taxi), состав сида не расширялся.
  4. Старый сид `20261112120000_add_commodity_category_keywords.sql` и его паритетный
     тест на 167 строк не тронуты; `MigrationRunner` не менялся.
  5. В `ReceiptCollector.Analytics.Api.Tests.csproj` есть `<None Include>` для нового
     скрипта с `Link="Scripts/%(Filename)%(Extension)"` и
     `CopyToOutputDirectory="PreserveNewest"`.
