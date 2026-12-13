using Microsoft.EntityFrameworkCore;
using ReceiptCollector.Analytics.Application.Modules.Commodities.Models;
using ReceiptCollector.Analytics.Domain.Modules.Merchants;
using ReceiptCollector.Analytics.Infrastructure.Modules.Commodities;
using ReceiptCollector.Analytics.Infrastructure.Persistence.Postgres;
using Testcontainers.PostgreSql;

namespace ReceiptCollector.Analytics.Api.Tests.Infrastructure;

/// <summary>
/// Поиск товаров по названию на реальном PostgreSQL (ADR-039, задача 03 плана commodities-name-filter):
/// подстрочный регистронезависимый <c>ILIKE</c> с экранированием спецсимволов, комбинация с фильтром
/// категории, согласованность страницы и <c>TotalCount</c> (фильтр до <c>COUNT/SKIP/TAKE</c>), скоуп
/// пользователя, trim/пробельный запрос, обрезка длинного терма до 200 символов, детерминированный
/// порядок. Реальный PostgreSQL — <c>ILike</c> не транслируется EF InMemory (прецедент —
/// <see cref="MerchantRepositoryPageTests"/>).
/// </summary>
public sealed class CommodityReadServiceSearchTests : IAsyncLifetime
{
    // Единая дата покупки для сидирования: timestamp with time zone, Kind = Utc.
    private static readonly DateTime PurchasedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlContainer _postgresContainer;
    private string _connectionString = string.Empty;

    public CommodityReadServiceSearchTests()
    {
        _postgresContainer = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithCleanUp(true)
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _postgresContainer.StartAsync().ConfigureAwait(false);
        _connectionString = _postgresContainer.GetConnectionString();

        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync().ConfigureAwait(false);
    }

    public async Task DisposeAsync()
    {
        await _postgresContainer.DisposeAsync().ConfigureAwait(false);
    }

    [Fact]
    public async Task GetPageAsync_Search_MatchesSubstringCaseInsensitiveCyrillic()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Продукты",
        [
            new CommoditySpec("Хлеб Бородинский"),
            new CommoditySpec("Молоко 3,2%"),
            new CommoditySpec("Колбаса Московская")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Подстрока без учёта регистра на кириллице: «хлеб» находит «Хлеб Бородинский».
        var (bread, breadTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "хлеб", cancellationToken: CancellationToken.None);
        Assert.Equal("Хлеб Бородинский", Assert.Single(bread).Name);
        Assert.Equal(1, breadTotal);

        // Верхний регистр запроса находит название в нижнем: «МОЛОКО» → «Молоко 3,2%».
        var (milk, milkTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "МОЛОКО", cancellationToken: CancellationToken.None);
        Assert.Equal("Молоко 3,2%", Assert.Single(milk).Name);
        Assert.Equal(1, milkTotal);

        // Нерелевантные названия не попадают в выдачу (проверяется Assert.Single выше:
        // «Колбаса Московская» не совпадает ни с одним из запросов).
    }

    [Fact]
    public async Task GetPageAsync_Search_AppliesFilterBeforeCountAndPagination()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        // Три совпадения по «молоко»; одинаковый PurchasedAt → порядок детерминирован Name ASC:
        // «Молоко 1», «Молоко 2», «Молоко 3».
        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec("Молоко 1"),
            new CommoditySpec("Молоко 2"),
            new CommoditySpec("Молоко 3")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Страница из одного элемента (offset 1) при трёх совпадениях: TotalCount — по всему
        // отфильтрованному набору до Skip/Take (FR-3), элемент — вторая строка порядка.
        var (items, total) = await service.GetPageAsync(
            userId, 1, 1, CommodityCategoryFilter.Any, "молоко", cancellationToken: CancellationToken.None);

        Assert.Equal(3, total);
        Assert.Equal("Молоко 2", Assert.Single(items).Name);
    }

    [Fact]
    public async Task GetPageAsync_Search_CombinesWithCategoryFilter()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec("Сыр Российский", CategoryId: null),
            new CommoditySpec("Сыр Гауда", CategoryId: 0),
            new CommoditySpec("Сыр Чеддер", CategoryId: 23),
            new CommoditySpec("Колбаса", CategoryId: null)
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Any: пересечение не сужает — все три товара с «сыр» в названии.
        var (anyItems, anyTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "сыр", cancellationToken: CancellationToken.None);
        Assert.Equal(3, anyTotal);
        Assert.Equal(3, anyItems.Count);
        Assert.Contains(anyItems, i => i.Name == "Сыр Российский");
        Assert.Contains(anyItems, i => i.Name == "Сыр Гауда");
        Assert.Contains(anyItems, i => i.Name == "Сыр Чеддер");
        Assert.DoesNotContain(anyItems, i => i.Name == "Колбаса");

        // Uncategorized: только CategoryId IS NULL И имя содержит терм.
        var (uncategorizedItems, uncategorizedTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Uncategorized, "сыр", cancellationToken: CancellationToken.None);
        Assert.Equal(1, uncategorizedTotal);
        var uncategorized = Assert.Single(uncategorizedItems);
        Assert.Equal("Сыр Российский", uncategorized.Name);
        Assert.Null(uncategorized.CategoryId);

        // Undefined: CategoryId IS NULL ИЛИ == 0 (легаси) И имя содержит терм.
        var (undefinedItems, undefinedTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Undefined, "сыр", cancellationToken: CancellationToken.None);
        Assert.Equal(2, undefinedTotal);
        Assert.Equal(2, undefinedItems.Count);
        Assert.Contains(undefinedItems, i => i.Name == "Сыр Российский" && i.CategoryId == null);
        Assert.Contains(undefinedItems, i => i.Name == "Сыр Гауда" && i.CategoryId == 0);
        Assert.DoesNotContain(undefinedItems, i => i.Name == "Сыр Чеддер");
    }

    [Fact]
    public async Task GetPageAsync_Search_NoMatch_ReturnsEmptyPageAndZeroTotal()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec("Хлеб Бородинский"),
            new CommoditySpec("Молоко 3,2%")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Пустой результат — штатное состояние: пустая страница, нулевой счётчик, без исключения.
        var (items, total) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "несуществующий", cancellationToken: CancellationToken.None);

        Assert.Empty(items);
        Assert.Equal(0, total);
    }

    [Fact]
    public async Task GetPageAsync_Search_ScopedToUser_ExcludesOtherUsersCommodities()
    {
        await ClearDatabaseAsync();
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        // У обоих пользователей товар с одинаковым названием.
        await SeedAsync(
            new ReceiptSpec(user1, PurchasedAt, "Магазин 1",
            [
                new CommoditySpec("Хлеб Бородинский")
            ]),
            new ReceiptSpec(user2, PurchasedAt, "Магазин 2",
            [
                new CommoditySpec("Хлеб Бородинский")
            ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Скоуп c.Receipt.UserId == userId сохраняется: чужой товар с тем же названием не находится.
        var (items, total) = await service.GetPageAsync(
            user1, 10, 0, CommodityCategoryFilter.Any, "хлеб", cancellationToken: CancellationToken.None);

        Assert.Equal("Хлеб Бородинский", Assert.Single(items).Name);
        Assert.Equal(1, total);
    }

    [Fact]
    public async Task GetPageAsync_Search_TrimAndWhitespace_TreatedAsNoFilter()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec("Хлеб Бородинский"),
            new CommoditySpec("Молоко 3,2%")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Терм с пробелами тримится и находит совпадение.
        var (trimmedItems, trimmedTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "  хлеб  ", cancellationToken: CancellationToken.None);
        Assert.Equal("Хлеб Бородинский", Assert.Single(trimmedItems).Name);
        Assert.Equal(1, trimmedTotal);

        // Запрос из пробелов и null дают одинаковый результат: полный список под фильтром категории.
        var (whitespaceItems, whitespaceTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "   ", cancellationToken: CancellationToken.None);
        var (nullItems, nullTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, null, cancellationToken: CancellationToken.None);

        Assert.Equal(2, whitespaceTotal);
        Assert.Equal(nullTotal, whitespaceTotal);
        Assert.Equal(nullItems.Select(i => i.Id), whitespaceItems.Select(i => i.Id));
    }

    [Fact]
    public async Task GetPageAsync_Search_TreatsSpecialCharactersLiterally()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        // В БД есть названия с '%' и с '_' и название без спецсимволов — без экранирования
        // маски LIKE активны и запросы вернули бы все товары (тест упал бы).
        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec("Специи 100%"),
            new CommoditySpec("Мука_высший"),
            new CommoditySpec("Сахар")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // '%' трактуются литерально: находится только название с символом '%', а не все товары.
        var (percentItems, percentTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "%", cancellationToken: CancellationToken.None);
        Assert.Equal("Специи 100%", Assert.Single(percentItems).Name);
        Assert.Equal(1, percentTotal);

        // '_' трактуются литерально: находится только название с символом '_'.
        var (underscoreItems, underscoreTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "_", cancellationToken: CancellationToken.None);
        Assert.Equal("Мука_высший", Assert.Single(underscoreItems).Name);
        Assert.Equal(1, underscoreTotal);

        // Висящий '\' в конце запроса не даёт исключения провайдера; ожидаемо пустой результат
        // (ни одно название не содержит обратный слэш).
        var (backslashItems, backslashTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "\\", cancellationToken: CancellationToken.None);
        Assert.Empty(backslashItems);
        Assert.Equal(0, backslashTotal);
    }

    [Fact]
    public async Task GetPageAsync_Search_LongTerm_TruncatedTo200Characters()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        // Название — ровно 200 символов (varchar(256) позволяет); запрос — 300 символов,
        // первые 200 которых совпадают с названием.
        var longName = new string('т', 200);
        var query = longName + new string('е', 100);

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec(longName),
            new CommoditySpec("Сахар")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Терм обрезается сервером до 200 символов: товар найден, исключения нет.
        var (items, total) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, query, cancellationToken: CancellationToken.None);

        Assert.Equal(longName, Assert.Single(items).Name);
        Assert.Equal(1, total);
    }

    [Fact]
    public async Task GetPageAsync_Search_DeterministicOrder_WithTieBreakerOnId()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        // Шесть товаров с одинаковыми PurchasedAt и Name, разные Id. Сид намеренно в обратном
        // порядке Id: без третьего ключа сортировки (ThenBy(Id)) порядок связанных строк
        // недетерминирован, и совпадение всего набора с возрастанием Id маловероятно (1/6!),
        // поэтому при удалении ThenBy(Id) тест падает.
        Guid[] ids =
        [
            Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Guid.Parse("00000000-0000-0000-0000-000000000002"),
            Guid.Parse("00000000-0000-0000-0000-000000000003"),
            Guid.Parse("00000000-0000-0000-0000-000000000004"),
            Guid.Parse("00000000-0000-0000-0000-000000000005"),
            Guid.Parse("00000000-0000-0000-0000-000000000006")
        ];

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
            ids.Reverse().Select(id => new CommoditySpec("Одинаковое", Id: id)).ToArray()));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Полный список: порядок по возрастанию Id (третий ключ сортировки, ADR-039 п. 1).
        var (allItems, allTotal) = await service.GetPageAsync(
            userId, 20, 0, CommodityCategoryFilter.Any, null, cancellationToken: CancellationToken.None);
        Assert.Equal(6, allTotal);
        Assert.Equal(ids, allItems.Select(i => i.Id).ToArray());

        // Страницы limit = 2 не пересекаются и вместе дают все 6 строк.
        var (page1, _) = await service.GetPageAsync(
            userId, 2, 0, CommodityCategoryFilter.Any, null, cancellationToken: CancellationToken.None);
        var (page2, _) = await service.GetPageAsync(
            userId, 2, 2, CommodityCategoryFilter.Any, null, cancellationToken: CancellationToken.None);
        var (page3, _) = await service.GetPageAsync(
            userId, 2, 4, CommodityCategoryFilter.Any, null, cancellationToken: CancellationToken.None);

        Assert.Equal(ids[0..2], page1.Select(i => i.Id).ToArray());
        Assert.Equal(ids[2..4], page2.Select(i => i.Id).ToArray());
        Assert.Equal(ids[4..6], page3.Select(i => i.Id).ToArray());
        Assert.Empty(page1.Select(i => i.Id).Intersect(page2.Select(i => i.Id)));
        Assert.Empty(page2.Select(i => i.Id).Intersect(page3.Select(i => i.Id)));
    }

    [Fact]
    public async Task GetPageAsync_Search_EmptyName_NotMatchedBySearch_ButPresentWithoutSearch()
    {
        await ClearDatabaseAsync();
        var userId = Guid.NewGuid();

        await SeedAsync(new ReceiptSpec(userId, PurchasedAt, "Магазин",
        [
            new CommoditySpec("Хлеб Бородинский"),
            new CommoditySpec("")
        ]));

        await using var context = CreateContext();
        var service = new CommodityReadService(context);

        // Пустое имя не матчится непустым поиском.
        var (searchItems, searchTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, "хлеб", cancellationToken: CancellationToken.None);
        Assert.Equal("Хлеб Бородинский", Assert.Single(searchItems).Name);
        Assert.Equal(1, searchTotal);

        // Пустое имя не ломает выборку без поиска: товар возвращается в общем списке.
        var (allItems, allTotal) = await service.GetPageAsync(
            userId, 10, 0, CommodityCategoryFilter.Any, null, cancellationToken: CancellationToken.None);
        Assert.Equal(2, allTotal);
        Assert.Contains(allItems, i => i.Name == "");
    }

    private ReceiptDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ReceiptDbContext>()
            .UseNpgsql(_connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new ReceiptDbContext(options);
    }

    private async Task SeedAsync(params ReceiptSpec[] seeds)
    {
        await using var context = CreateContext();

        foreach (var seed in seeds)
        {
            var merchant = CreateMerchant(seed.MerchantName);
            var receipt = CreateReceipt(seed.UserId, seed.PurchasedAt, merchant.Id);

            context.Merchants.Add(merchant);
            context.Receipts.Add(receipt);

            foreach (var spec in seed.Commodities)
            {
                context.Commodities.Add(CreateCommodity(receipt.Id, spec.Name, spec.CategoryId, spec.Id));
            }
        }

        await context.SaveChangesAsync();
    }

    private static MerchantEntity CreateMerchant(string name, Guid? id = null)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Category = MerchantCategory.Undefined
        };

    private static ReceiptEntity CreateReceipt(Guid userId, DateTime purchasedAt, Guid merchantId, Guid? id = null)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            UserId = userId,
            MerchantId = merchantId,
            ExternalId = $"external-{Guid.NewGuid():N}",
            TotalAmount = 0m,
            // timestamp with time zone: Npgsql 8 требует Kind = Utc (иначе исключение при записи).
            PurchasedAt = AsUtc(purchasedAt)
        };

    private static CommodityEntity CreateCommodity(Guid receiptId, string name, int? categoryId = null, Guid? id = null)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            ReceiptId = receiptId,
            Name = name,
            Quantity = 1m,
            UnitPrice = 100m,
            Nds = 0,
            NdsSum = 0m,
            CategoryId = categoryId,
            CategoryName = categoryId is null ? null : "Категория"
        };

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private async Task ClearDatabaseAsync()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync(
            """
            TRUNCATE TABLE
                "commodities",
                "receipts",
                "precategorized_commodities",
                "categorization_decisions",
                "commodity_category_keywords",
                "merchants",
                "users",
                "user_auth_links"
            RESTART IDENTITY CASCADE;
            """);
    }

    private sealed record CommoditySpec(string Name, int? CategoryId = null, Guid? Id = null);

    private sealed record ReceiptSpec(Guid UserId, DateTime PurchasedAt, string MerchantName, CommoditySpec[] Commodities);
}
