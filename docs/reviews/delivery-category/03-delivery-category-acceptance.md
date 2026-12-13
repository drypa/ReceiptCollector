# Задача 03 — Приёмочные тесты разграничений, регрессия, ручная приёмка

- **Задача**: docs/plans/delivery-category.md#4 (раздел «4. Задача 03 — Приёмочные тесты разграничений, регрессия, ручная приёмка»)
- **Дата**: 2026-12-13
- **Ревью**: раундов — 1, вердикт APPROVED (0 blockers)

## Что сделано

Добавлены приёмочные тесты, подтверждающие разграничения категории «Доставка»
(ADR-038 п. 2) на РЕАЛЬНОМ SQL-сиде из 199 слов (167 старых + 32 новых): четыре
референсных названия получают boost `Delivery` и exclude конкурирующих
`Taxi`/`Carsharing`/`Other`/`Telecommunication` без boost конкурентов;
«Доставка на такси» даёт boost `Delivery` + exclude `Taxi` и не даёт boost
`Taxi`/`Carsharing`; дефисное «пункт-выдачи» не матчится на `пункт выдач`
(зафиксированный компромисс ADR-038 п. 3), а вариант с пробелом по-прежнему
матчится; обычные строки такси не получают подсказок от сида Delivery. В тест
реестра категорий AI-промта добавлена «Доставка», в тесты AI-клиента — приём
ответа `Delivery`/`delivery` (путь `Enum.TryParse` + `Enum.IsDefined` для кода 54).
Продакшн-код, миграции, промпт и фронтенд не менялись. Дополнительно выполнена
ручная проверка API по плану ADR-038; браузерные пункты остаются за человеком
(см. «Итоги ревью»).

## Изменённые файлы

- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/Infrastructure/DeliveryCategoryKeywordsMigrationTests.cs` —
  добавлены приёмочные тесты матчинга на реальном сиде:
  `Reference_names_boost_delivery_and_exclude_competitors` (теория по четырём
  референсам), `Delivery_by_taxi_is_delivery_not_taxi`,
  `Point_hyphen_is_not_matched` (с позитивным контролем «пункт выдачи»),
  `Plain_taxi_strings_are_not_affected` (теория по «Такси», «Поездка Яндекс Такси»,
  «Яндекс Go Такси»). Хелперы `GetHintsForSeedAsync`/`ReadSnapshotAsync`/
  `ParseListType` строят `CommodityCategoryKeywordSnapshot` из строк EF после
  применения скрипта и передают в матчер название, нормализованное
  `CommodityNameNormalizer.NormalizeName` (ADR-034).
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityCategorizationServiceTests.cs` —
  в `Suggest_passes_catalog_of_categories_without_undefined_to_ai` добавлено
  `names.Contains("Delivery")`; сверка счётчика с
  `CommodityCategoryHelper.GetAll().Count(c => c.Id != Undefined)` сохранена.
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/OpenAiCompatibleAiClientTests.cs` —
  новая теория `SuggestCategoryAsync_accepts_delivery_category` для ответов
  `{"category": "Delivery"}` и `{"category": "delivery"}`.
- `docs/plans/delivery-category.md` — статус задачи 03 в таблице «Ход выполнения»
  переведён `pending → in-progress → review → approved`; других правок плана нет.

## Как проверено

- `cd Analytics && dotnet build` — 0 ошибок, 30 предупреждений (все предсуществующие
  NU1902/NU1903 по уязвимым зависимостям, как и до задачи); новых предупреждений нет.
- `cd Analytics && dotnet test --filter "FullyQualifiedName~DeliveryCategoryKeywordsMigrationTests|FullyQualifiedName~CommodityCategorizationServiceTests|FullyQualifiedName~OpenAiCompatibleAiClientTests"` —
  Passed 79, Failed 0, Skipped 0.
- `cd Analytics && dotnet test` — Passed 887, Failed 0, Skipped 0 (baseline 876 + 11
  новых тестов; набор `DeliveryCategoryKeywordsMigrationTests` — 14 passed).
- `git diff --check` — чисто.
- Самостоятельный прогон @code-reviewer: `dotnet build` — 0 ошибок; 79 passed по
  фильтру; полный `dotnet test` — 887 passed; `git diff --check` — чисто.
  Ревьюер подтвердил не-тавтологичность тестов и сверил их выводы с полным
  прод-снимком сида (167 старых + 32 новых = 199 слов; строки «Такси» — 0 совпадений).
- Ручная проверка API (локально: `postgres:16-alpine` + `mongo:8.2.3`, миграции через
  `ReceiptCollector.Analytics.Migrations`, API на `127.0.0.1:5039`, AI-заглушка):
  1. Каталог: `GET /api/commodities/categories` → 200, содержит
     `{ id: 54, key: "Delivery", name: "Доставка", group: "Транспорт" }`
     (56 категорий). Замена несуществующего в коде `GET /api/receipts/categories`
     на фактический `GET /api/commodities/categories`: каталог подтверждён.
     `GET /api/merchants/categories` существует и также отдаёт категории.
  2. Сохранение по API: одиночное `PUT /api/commodities/{id}/category {"categoryId":54}`
     → 200; сброс в `null` → 200; batch `PUT /api/commodities/categories` →
     200 `{"updated":1}`; повторный GET показывает `54`/«Доставка».
  3. Фильтры: журнал решений `?suggestedCategory=54` и `?finalCategory=54` → 200;
     страница предкатегорий → 200 с `proposedCategoryId: 54`. Фильтр страницы
     товаров не расширялся: `?categoryFilter=Delivery` → 400 (допустимы только
     `any`/`uncategorized`/`undefined`), `?categoryFilter=any` → 200 с корректным
     `X-Total-Count`; в UI страницы товаров ровно три варианта (по исходнику).
  4. AI-путь: при пустом `AI:BaseUrl` suggest чека → 503, batch-suggest → 200
     `aiAvailable:false`. С AI-заглушкой receipt-suggest и batch-suggest → 200,
     `source: ai`; в промте «доставка на такси» — exclude `Taxi`/`Carsharing`/
     `Telecommunication`/`Other` + boost `Delivery` (слово `доставк`), boost `Taxi`
     отсутствует; в промте «курьерская доставка» — boost/exclude от `доставк` и
     `курьер`; в промте «такси» блока подсказок нет.
  5. Фоновая предкатегоризация с заглушкой создала предложение `Delivery` для
     «Курьерская доставка» в `precategorized_commodities` (`status=proposed`),
     видно через `GET /api/precategorized-commodities`.
  6. Агрегация: отдельной страницы отчётов в Analytics нет; проверено SQL —
     `GROUP BY category_id, category_name` даёт «Доставку» (54) отдельной строкой.
  7. Ретроактивность: повторный прогон миграций — «All migrations are up to date»;
     сид остался 199 слов (7 boost Delivery), категория товара не изменилась.
- Сверка полного сида (199 слов) на уровне тестов и ручной проверки: строки
  «Такси»/«Поездка Яндекс Такси»/«Яндекс Go Такси» не получают подсказок;
  «Доставка на такси» — boost `Delivery` + exclude `Taxi` без boost `Taxi`.

## Итоги ревью

- Исправлено по замечаниям ревьюера: не требовалось (раунд 1, 0 blockers).
- Браузерные пункты ручной приёмки **не выполнялись** и остаются за человеком:
  - `<optgroup label="Транспорт">` с «Доставкой» в UI чеков и UI товаров;
  - ручное сохранение категории на чеке и на странице товаров (включая batch)
    и сброс категории;
  - «Доставка» отдельной строкой в отчёте — страницы отчётов в Analytics нет,
    поэтому агрегация проверена только SQL-запросом.
- Заменено несуществующее `GET /api/receipts/categories` на фактический
  `GET /api/commodities/categories` (каталог подтверждён); `GET /api/merchants/categories`
  существует и также отдаёт категории.
- AI в ручной проверке — заглушка: проверен сквозной путь (`suggest` → промт →
  парсинг ответа) и состав промт-подсказок; качество решения реальной модели
  не проверялось. Поведение разграничений детерминированно закреплено тестами.
- Оставлено без изменений (non-blocking suggestions ревьюера, с обоснованием):
  1. `Plain_taxi_strings_are_not_affected` проверяет `Assert.Empty` на всём новом
     сиде, а не на изолированной фикстуре: вывод сверен с полным набором из 199 слов
     (строки такси — 0 совпадений), отдельная фикстура избыточна.
  2. Тест «по желанию» `Delivery_food_is_not_pulled` не добавлен: пункт помечен
     «по желанию» и не входит в перечень задачи; сид не менялся.
  3. Устаревшее упоминание `GET /api/receipts/categories` в плане/ADR не правилось:
     документы правятся отдельно, вне рамок этой задачи.
  4. Косметическое замечание про статус задачи 02 в таблице: не относится к задаче 03,
     статусы ведёт человек/оркестратор; изменение оставлено как есть.
- Инварианты подтверждены: продакшн-код, промпт `BuildPayload`, миграции и фронтенд
  не менялись; фильтр страницы товаров не расширялся; ретроактивности нет.

## Заметки для коммита

- Рекомендуемое сообщение коммита:

  ```
  test(analytics): acceptance tests for Delivery category

  - matching on the real 199-word seed: 4 reference names boost Delivery and exclude
    Taxi/Carsharing/Other/Telecommunication without competitor boosts
  - "Доставка на такси" -> boost Delivery + exclude Taxi, no Taxi/Carsharing boost
  - hyphenated "пункт-выдачи" does not match "пункт выдач" (spaced form still matches)
  - plain taxi strings get no hints from the Delivery seed
  - AI catalog test includes Delivery; client accepts Delivery/delivery response
  - tests only: no production code, migrations, prompt or frontend changes
  ```

- На что обратить внимание при ручной проверке:
  1. UI чеков и UI товаров: селект категории содержит «Доставку» в
     `<optgroup label="Транспорт">`; ручное сохранение проходит на чеке и на
     странице товаров (включая batch), сброс категории работает.
  2. Фильтры журнала решений (предложенная/итоговая категория) и страницы
     предкатегорий: «Доставка» выбирается и возвращает корректные записи.
  3. `POST /api/receipts/{id}/categories/suggest` на позициях «Курьерская доставка»,
     «Доставка транспортной компанией», «Доставка товара клиенту»,
     «Доставка товара в пункт-выдачи» и «Доставка на такси» при доступном AI
     предлагает `Delivery`; обычные строки такси подсказок Delivery не получают.
  4. Отсутствие ретро-изменений: ранее категоризированные товары
     (Other/Taxi/Telecommunication/Undefined) после миграции и рестарта не изменились.
  5. Фильтр страницы товаров по-прежнему принимает только
     `any`/`uncategorized`/`undefined`; `categoryFilter=Delivery` отклоняется (400).
