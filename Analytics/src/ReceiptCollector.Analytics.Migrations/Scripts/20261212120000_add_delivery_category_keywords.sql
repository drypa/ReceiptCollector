-- Сид ключевых слов категории «Доставка» (Delivery = 54), ADR-038 п. 3.
-- Источник истины состава — таблица ADR-038 п. 3: 7 boost для Delivery (54) и 25 exclude
-- для Other (255), Taxi (35), Carsharing (36), Telecommunication (39); итого 32 строки.
--
-- Почему только INSERT: таблица commodity_category_keywords уже создана миграцией
-- 20261112120000_add_commodity_category_keywords.sql; схема, индексы и CHECK не меняются
-- (ADR-038 D1). FK на категорию нет: справочника категорий в БД нет (ADR-005), целочисленный
-- код 54 допустим так же, как коды остальных значений enum.
--
-- Почему ON CONFLICT DO NOTHING: страховка повторного/частичного выполнения того же скрипта
-- (ADR-035). Штатная одноразовость обеспечивается migration_scripts_history (ADR-035 B1):
-- удалённое администратором слово не воскресает при рестарте или повторном деплое.
--
-- Ретроактивности нет (ADR-038 п. 5): скрипт строго аддитивен — существующие строки таблицы
-- не изменяются и не удаляются, commodities и precategorized_commodities не затрагиваются.
--
-- Нормализация слов — trim + lowercase + collapse пробелов (ADR-035); для строк этого сида
-- word совпадает с normalized_word. CommodityNameNormalizer к словам не применяется.

-- seed:begin
INSERT INTO commodity_category_keywords (id, category_id, list_type, word, normalized_word) VALUES
    -- Доставка (Delivery = 54): признаки доставки → boost
    (gen_random_uuid(), 54,  'boost',   'доставк',           'доставк'),
    (gen_random_uuid(), 54,  'boost',   'курьер',            'курьер'),
    (gen_random_uuid(), 54,  'boost',   'пункт выдач',       'пункт выдач'),
    (gen_random_uuid(), 54,  'boost',   'пвз',               'пвз'),
    (gen_random_uuid(), 54,  'boost',   'постамат',          'постамат'),
    (gen_random_uuid(), 54,  'boost',   'почтомат',          'почтомат'),
    (gen_random_uuid(), 54,  'boost',   'почтовое отправлен', 'почтовое отправлен'),

    -- Other (255): доставка не должна уходить в «Прочее»
    (gen_random_uuid(), 255, 'exclude', 'доставк',           'доставк'),
    (gen_random_uuid(), 255, 'exclude', 'курьер',            'курьер'),
    (gen_random_uuid(), 255, 'exclude', 'пункт выдач',       'пункт выдач'),
    (gen_random_uuid(), 255, 'exclude', 'пвз',               'пвз'),
    (gen_random_uuid(), 255, 'exclude', 'постамат',          'постамат'),
    (gen_random_uuid(), 255, 'exclude', 'почтомат',          'почтомат'),
    (gen_random_uuid(), 255, 'exclude', 'почтовое отправлен', 'почтовое отправлен'),

    -- Taxi (35): доставка (в т.ч. «Доставка на такси») — не такси
    (gen_random_uuid(), 35,  'exclude', 'доставк',           'доставк'),
    (gen_random_uuid(), 35,  'exclude', 'курьер',            'курьер'),
    (gen_random_uuid(), 35,  'exclude', 'пвз',               'пвз'),
    (gen_random_uuid(), 35,  'exclude', 'постамат',          'постамат'),
    (gen_random_uuid(), 35,  'exclude', 'почтомат',          'почтомат'),
    (gen_random_uuid(), 35,  'exclude', 'почтовое отправлен', 'почтовое отправлен'),

    -- Carsharing (36): доставка — не каршеринг
    (gen_random_uuid(), 36,  'exclude', 'доставк',           'доставк'),
    (gen_random_uuid(), 36,  'exclude', 'курьер',            'курьер'),
    (gen_random_uuid(), 36,  'exclude', 'пвз',               'пвз'),
    (gen_random_uuid(), 36,  'exclude', 'постамат',          'постамат'),
    (gen_random_uuid(), 36,  'exclude', 'почтомат',          'почтомат'),
    (gen_random_uuid(), 36,  'exclude', 'почтовое отправлен', 'почтовое отправлен'),

    -- Telecommunication (39): почтовые отправления/доставка — не «Связь и интернет»
    (gen_random_uuid(), 39,  'exclude', 'доставк',           'доставк'),
    (gen_random_uuid(), 39,  'exclude', 'курьер',            'курьер'),
    (gen_random_uuid(), 39,  'exclude', 'пвз',               'пвз'),
    (gen_random_uuid(), 39,  'exclude', 'постамат',          'постамат'),
    (gen_random_uuid(), 39,  'exclude', 'почтомат',          'почтомат'),
    (gen_random_uuid(), 39,  'exclude', 'почтовое отправлен', 'почтовое отправлен')
ON CONFLICT DO NOTHING;
-- seed:end
