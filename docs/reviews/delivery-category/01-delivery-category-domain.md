# Задача 01 — Домен: `Delivery = 54`, «Доставка», группа «Транспорт»

- **Задача**: docs/plans/delivery-category.md#2 (раздел «2. Задача 01 — Домен: `Delivery = 54`, «Доставка», группа «Транспорт»»)
- **Дата**: 2026-12-13
- **Ревью**: раундов — 1, вердикт APPROVED (0 blockers)

## Что сделано

В справочник категорий товаров добавлена категория «Доставка» (`Delivery`, код 54) —
следующий свободный код после `HouseholdChemicals = 53`, без перенумерации
существующих значений. Категория получила отображаемое имя «Доставка» и отнесена
к существующей группе UI «Транспорт»; новых групп не создавалось. Так как и
справочник API (`GET /api/commodities/categories`, `GET /api/receipts/categories`),
и реестр категорий AI-промпта, и валидация ответа модели строятся из enum/`GetAll()`,
«Доставка» появилась в селектах, фильтрах журнала решений и предкатегорий, а также
в AI-подсказках автоматически — без правок `BuildPayload` и фронтенда. Изменение
строго аддитивное: без миграций БД, изменений контрактов, Go-сервисов и
конфигурации; существующие категоризированные товары не перекатегоризируются
(ADR-038, п. 1, 4, 5).

## Изменённые файлы

- `Analytics/src/ReceiptCollector.Analytics.Domain/Modules/Commodities/CommodityCategory.cs` —
  enum-член `Delivery = 54` с комментарием-составом из ADR-038 (после
  `HouseholdChemicals = 53`, до `Other = 255`); `DisplayNames` +1 запись
  `{ Delivery, "Доставка" }` (после `HouseholdChemicals`, перед `Other`);
  `CategoryGroups` +1 запись `{ Delivery, TransportGroup }` в конце блока
  «Транспорт», комментарий блока обновлён на «Транспорт (8 категорий)».
  `GetGroup`/`GetDisplayName`/`GetAll` и комментарий-раздел «Транспорт — коды 31–37»
  не менялись, коды 0–53 и 255 неизменны.
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityCategoryTests.cs` —
  счётчик enum 55 → 56 (тест переименован в `CommodityCategory_EnumCount_ShouldBe56`);
  обновлён XML-doc класса (56 значений, добавлена «Доставка», ADR-038); проверка
  `GetDisplayName(Delivery) == "Доставка"`; ассерт группы `Delivery == "Транспорт"`
  в `GetGroup_ReturnsExpectedGroupsForNewCategories`; новый тест
  `DeliveryCategory_HasExpectedCodeNameGroupAndParse` (код 54, имя, группа,
  `Other == 255`, `Enum.TryParse("Delivery")` + `Enum.IsDefined`).
- `Analytics/tests/ReceiptCollector.Analytics.Api.Tests/CommodityEndpointsTests.cs` —
  в `ListCategories_returns_key_equal_to_enum_name` добавлен ассерт
  `{ Key = "Delivery", Id = 54, Name = "Доставка", Group = "Транспорт" }`.
- `docs/plans/delivery-category.md` — статус задачи 01 в таблице «Ход выполнения»
  переведён `pending → in-progress → review → approved → committed`; других правок
  в плане нет.

## Как проверено

- `cd Analytics && dotnet build` — 0 ошибок (30 предсуществующих предупреждений
  NU1902/NU1903 по уязвимым зависимостям, к изменению отношения не имеют; новых
  предупреждений не добавлено).
- `cd Analytics && dotnet test --filter "FullyQualifiedName~CommodityCategoryTests|FullyQualifiedName~CommodityEndpointsTests"` —
  Passed 71, Failed 0, Skipped 0.
- `cd Analytics && dotnet test` — Passed 871, Failed 0, Skipped 0 (Testcontainers/Docker
  доступны, Postgres-наборы прошли).
- Самостоятельный прогон @code-reviewer: `dotnet build` — 0 ошибок; `dotnet test` —
  871 passed, 0 failed; `git diff --check` — чисто. Вердикт APPROVED, раунд 1.

## Итоги ревью

- Исправлено по замечаниям ревьюера: не требовалось (раунд 1, 0 blockers).
- Оставлено без изменений (с обоснованием): комментарий блока групп обновлён на
  «Транспорт (8 категорий)» без упоминания исторического диапазона 31–37 — ревьюер
  отметил это как non-blocker; защитимо, так как код 54 находится вне исторического
  диапазона 31–37 и группа задаётся словарём (ADR-022), а не диапазоном.
- Положительно отмечено: в `GetAll_ContainsEveryEnumMemberWithDisplayName` комментарий
  теперь ссылается на «число членов enum» вместо хардкода 55 — проверка не требует
  ручного обновления при будущих расширениях справочника.
- Инварианты задачи подтверждены: коды 0–53 и `Other = 255` не изменены; добавлен
  только `Delivery = 54`; группа — существующая «Транспорт»; контракты `CategoryDto`
  / suggest / apply не менялись; `BuildPayload` не менялся; ретроактивности нет;
  фильтр страницы товаров (`CommodityCategoryFilter`/`TryParseCategoryFilter`) не
  расширялся.

## Заметки для коммита

- Рекомендуемое сообщение коммита:

  ```
  feat(analytics): add commodity category Delivery (54) in Transport group

  - enum member Delivery = 54 with ADR-038 comment (after HouseholdChemicals = 53)
  - DisplayNames: «Доставка» (before Other); CategoryGroups: TransportGroup
    («Транспорт» now 8 categories, code 54 is outside legacy range 31–37)
  - tests: enum count 56, code/name/group of Delivery, Enum.TryParse + IsDefined,
    API catalog { Id = 54, Key = "Delivery", Name = "Доставка", Group = "Транспорт" }
  - additive only: no numbering changes (0–53 and 255 intact), no contracts,
    no BuildPayload, no migrations, no frontend/Go changes, no retroactivity
  ```

- На что обратить внимание при ручной проверке:
  1. `GET /api/commodities/categories` и `GET /api/receipts/categories` содержат
     элемент `{ id: 54, key: "Delivery", name: "Доставка", group: "Транспорт" }`.
  2. Коды 0–53 и `Other = 255` не изменились; новых/переименованных групп нет,
     «Доставка» — в существующей группе «Транспорт».
  3. В селектах категорий (чеки и товары) «Доставка» отображается в
     `<optgroup label="Транспорт">` последней в группе (порядок `DisplayNames`,
     после «Парковки») — это ожидаемо, переставлять существующие записи не нужно.
  4. Фильтр страницы товаров не изменился: доступны только `any`/`uncategorized`/
     `undefined`, `categoryFilter=Delivery` по-прежнему отклоняется (400).
  5. AI-реестр и парсинг ответа подхватывают `Delivery` автоматически; отдельных
     правок промпта/`BuildPayload` в коммите нет.
