using ReceiptCollector.Analytics.Domain.Modules.Commodities;

namespace ReceiptCollector.Analytics.Api.Tests;

/// <summary>
/// Тесты консистентности справочника <see cref="CommodityCategory"/> после расширений
/// (ADR 010: 43 значения, Food переименован в «Прочая еда», группировка UI по полю Group;
/// ADR 022: 47 значений — добавлены Сухофрукты, Соусы, Приправы, Колбасные изделия,
/// GetGroup переведён на словарь «категория → группа»;
/// 48 значений — добавлены Конфеты (Sweets);
/// 49 значений — добавлены Консервы (CannedFood);
/// 52 значения — добавлены Товары для рукоделия (CraftSupplies), Мебель (Furniture),
/// Бытовая техника (HomeAppliances) — коды 48–50, без группы UI (плоский список);
/// 54 значения — добавлены Снеки (Snacks, код 51, группа «Продукты») и
/// Фитнес и спорт (FitnessAndSports, код 52, группа «Прочее»);
/// 55 значений — добавлена Бытовая химия (HouseholdChemicals, код 53, группа «Для дома»,
/// ADR 031); Furniture и HomeAppliances перенесены в группу «Для дома»;
/// 56 значений — добавлена Доставка (Delivery, код 54, группа «Транспорт», ADR 038)).
/// Assert делаются на источнике данных <see cref="CommodityCategoryHelper.GetAll()"/> —
/// именно его отдаёт эндпоинт GET /api/commodities/categories.
/// </summary>
public class CommodityCategoryTests
{
    [Fact]
    public void CommodityCategory_EnumCount_ShouldBe56()
    {
        Assert.Equal(56, Enum.GetValues<CommodityCategory>().Length);
    }

    [Fact]
    public void GetAll_ContainsEveryEnumMemberWithDisplayName()
    {
        // Защита от регрессии: пропуск записи в DisplayNames -> GetAll().Count < числа членов enum
        var all = CommodityCategoryHelper.GetAll();
        Assert.Equal(Enum.GetValues<CommodityCategory>().Length, all.Count);
        Assert.All(Enum.GetValues<CommodityCategory>(), category =>
            Assert.False(string.IsNullOrWhiteSpace(CommodityCategoryHelper.GetDisplayName(category)),
                $"{category} не имеет отображаемого имени"));
    }

    [Fact]
    public void Food_And_Other_ArePreserved()
    {
        Assert.Equal(1, (int)CommodityCategory.Food);
        Assert.Equal(255, (int)CommodityCategory.Other);
        Assert.Equal("Прочая еда", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Food));
        Assert.Equal("Не указана", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Undefined));
    }

    [Fact]
    public void NewCategories_HaveExpectedDisplayNames()
    {
        Assert.Equal("Напитки", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Beverages));
        Assert.Equal("ЖКХ и коммунальные услуги", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Utilities));
        Assert.Equal("Платные дороги", CommodityCategoryHelper.GetDisplayName(CommodityCategory.TollRoads));
        // Новые продуктовые категории (ADR 022): Сухофрукты, Соусы, Приправы, Колбасные изделия
        Assert.Equal("Сухофрукты", CommodityCategoryHelper.GetDisplayName(CommodityCategory.DriedFruits));
        Assert.Equal("Соусы", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Sauces));
        Assert.Equal("Приправы", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Spices));
        Assert.Equal("Колбасные изделия", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Sausages));
        Assert.Equal("Конфеты", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Sweets));
        Assert.Equal("Консервы", CommodityCategoryHelper.GetDisplayName(CommodityCategory.CannedFood));
        // Товары для рукоделия, Мебель, Бытовая техника (коды 48–50)
        Assert.Equal("Товары для рукоделия", CommodityCategoryHelper.GetDisplayName(CommodityCategory.CraftSupplies));
        Assert.Equal("Мебель", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Furniture));
        Assert.Equal("Бытовая техника", CommodityCategoryHelper.GetDisplayName(CommodityCategory.HomeAppliances));
        // Снеки и Фитнес и спорт (коды 51–52)
        Assert.Equal("Снеки", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Snacks));
        Assert.Equal("Фитнес и спорт", CommodityCategoryHelper.GetDisplayName(CommodityCategory.FitnessAndSports));
        // Бытовая химия (код 53, ADR 031)
        Assert.Equal("Бытовая химия", CommodityCategoryHelper.GetDisplayName(CommodityCategory.HouseholdChemicals));
        // Доставка (код 54, ADR 038)
        Assert.Equal("Доставка", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Delivery));
    }

    [Fact]
    public void GetGroup_ReturnsExpectedGroupsForNewCategories()
    {
        // Продукты: 18–30 + новые 42–47 (словарь, ADR 022)
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.Beverages));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.FastFood));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.DriedFruits));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.Sauces));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.Spices));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.Sausages));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.Sweets));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.CannedFood));
        Assert.Equal("Продукты", CommodityCategoryHelper.GetGroup(CommodityCategory.Snacks));
        // Транспорт: 31–37 + Доставка (NEW 54)
        Assert.Equal("Транспорт", CommodityCategoryHelper.GetGroup(CommodityCategory.TollRoads));
        Assert.Equal("Транспорт", CommodityCategoryHelper.GetGroup(CommodityCategory.Parking));
        Assert.Equal("Транспорт", CommodityCategoryHelper.GetGroup(CommodityCategory.Delivery));
        // Прочее: 38–41 + Фитнес и спорт (NEW 52)
        Assert.Equal("Прочее", CommodityCategoryHelper.GetGroup(CommodityCategory.Tobacco));
        Assert.Equal("Прочее", CommodityCategoryHelper.GetGroup(CommodityCategory.Entertainment));
        Assert.Equal("Прочее", CommodityCategoryHelper.GetGroup(CommodityCategory.FitnessAndSports));
        // Для дома: HomeGoods + перенесённые Furniture/HomeAppliances + новая Бытовая химия (ADR 031)
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.HomeGoods));
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.Furniture));
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.HomeAppliances));
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.HouseholdChemicals));
    }

    [Fact]
    public void NewFoodDetailCategories_HaveExpectedCodes()
    {
        Assert.Equal(42, (int)CommodityCategory.DriedFruits);
        Assert.Equal(43, (int)CommodityCategory.Sauces);
        Assert.Equal(44, (int)CommodityCategory.Spices);
        Assert.Equal(45, (int)CommodityCategory.Sausages);
        Assert.Equal(46, (int)CommodityCategory.Sweets);
        Assert.Equal(47, (int)CommodityCategory.CannedFood);
        Assert.Equal(255, (int)CommodityCategory.Other); // защита от переименования
    }

    [Fact]
    public void NewRetailCategories_HaveExpectedCodes_AndGroups()
    {
        // Товары для рукоделия, Мебель, Бытовая техника — коды 48–50.
        // CraftSupplies остаётся плоским (GetGroup == ""), Furniture и HomeAppliances
        // с ADR 031 переехали в группу «Для дома».
        Assert.Equal(48, (int)CommodityCategory.CraftSupplies);
        Assert.Equal(49, (int)CommodityCategory.Furniture);
        Assert.Equal(50, (int)CommodityCategory.HomeAppliances);
        Assert.Equal("", CommodityCategoryHelper.GetGroup(CommodityCategory.CraftSupplies));
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.Furniture));
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.HomeAppliances));
    }

    [Fact]
    public void HouseholdChemicalsCategory_HasExpectedCodeAndGroup()
    {
        // Бытовая химия — код 53, группа «Для дома» (ADR 031).
        Assert.Equal(53, (int)CommodityCategory.HouseholdChemicals);
        Assert.Equal("Бытовая химия", CommodityCategoryHelper.GetDisplayName(CommodityCategory.HouseholdChemicals));
        Assert.Equal("Для дома", CommodityCategoryHelper.GetGroup(CommodityCategory.HouseholdChemicals));
        Assert.Equal(255, (int)CommodityCategory.Other); // защита от переименования
    }

    [Fact]
    public void DeliveryCategory_HasExpectedCodeNameGroupAndParse()
    {
        // Доставка — код 54, группа «Транспорт» (ADR 038).
        Assert.Equal(54, (int)CommodityCategory.Delivery);
        Assert.Equal("Доставка", CommodityCategoryHelper.GetDisplayName(CommodityCategory.Delivery));
        Assert.Equal("Транспорт", CommodityCategoryHelper.GetGroup(CommodityCategory.Delivery));
        Assert.Equal(255, (int)CommodityCategory.Other); // защита от перенумерации

        var parsedOk = Enum.TryParse<CommodityCategory>("Delivery", out var parsed);
        Assert.True(parsedOk);
        Assert.True(Enum.IsDefined(parsed));
        Assert.Equal(CommodityCategory.Delivery, parsed);
    }

    [Fact]
    public void SnacksAndFitnessCategories_HaveExpectedCodes()
    {
        // Снеки (код 51, группа «Продукты»), Фитнес и спорт (код 52, группа «Прочее»).
        Assert.Equal(51, (int)CommodityCategory.Snacks);
        Assert.Equal(52, (int)CommodityCategory.FitnessAndSports);
        Assert.Equal(255, (int)CommodityCategory.Other); // защита от переименования
    }

    [Fact]
    public void Enum_Values_AreUnique()
    {
        // Защита от коллизий кодов при будущих расширениях (ADR 022, риски).
        var values = Enum.GetValues<CommodityCategory>();
        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Fact]
    public void ExistingCategoryCodes_ArePreserved()
    {
        // Спот-проверка неизменности ключевых кодов (только добавление, ADR 010/022).
        Assert.Equal(1, (int)CommodityCategory.Food);
        Assert.Equal(18, (int)CommodityCategory.Beverages);
        Assert.Equal(30, (int)CommodityCategory.FastFood);
        Assert.Equal(31, (int)CommodityCategory.TollRoads);
        Assert.Equal(37, (int)CommodityCategory.Parking);
        Assert.Equal(38, (int)CommodityCategory.Tobacco);
        Assert.Equal(41, (int)CommodityCategory.Entertainment);
    }

    [Fact]
    public void GetGroup_ReturnsEmptyStringForLegacyCategories()
    {
        // Часть legacy-категорий (0–17, кроме HomeGoods — ADR 031) и Other = 255
        // не относятся ни к одной группе —
        // они отображаются плоским списком без <optgroup> (решение D1 ADR 010).
        Assert.Equal("", CommodityCategoryHelper.GetGroup(CommodityCategory.Undefined));
        Assert.Equal("", CommodityCategoryHelper.GetGroup(CommodityCategory.Food));
        Assert.Equal("", CommodityCategoryHelper.GetGroup(CommodityCategory.Clothing));
        Assert.Equal("", CommodityCategoryHelper.GetGroup(CommodityCategory.Footwear));
        Assert.Equal("", CommodityCategoryHelper.GetGroup(CommodityCategory.Other));
    }
}
