using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using NSubstitute;
using ReceiptCollector.Analytics.Api.Modules.Commodities;
using ReceiptCollector.Analytics.Api.Modules.Users;
using ReceiptCollector.Analytics.Application.Modules.Commodities.Contracts;
using ReceiptCollector.Analytics.Application.Modules.Commodities.Models;
using ReceiptCollector.Analytics.Domain.Modules.Commodities;
using ReceiptCollector.Analytics.Domain.Modules.Users;

namespace ReceiptCollector.Analytics.Api.Tests;

public class CommodityEndpointsTests
{
    private readonly ICommodityReadService _service = Substitute.For<ICommodityReadService>();
    private readonly ICommodityRepository _commodityRepository = Substitute.For<ICommodityRepository>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly ICommodityCategoryCache _cache = Substitute.For<ICommodityCategoryCache>();

    private static IReadOnlyCollection<CommodityItemDto> EmptyCommodities() => [];

    [Fact]
    public async Task GetAll_returns_bad_request_when_user_is_not_authenticated()
    {
        var httpContext = new DefaultHttpContext();

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, null, "молоко", CancellationToken.None);

        Assert.IsType<BadRequest<string>>(result);
        // search не влияет на 400-ветки: сервис не вызывается.
        await _service.DidNotReceiveWithAnyArgs().GetPageAsync(default, default, default, default, default, default);
    }

    [Theory]
    [InlineData("uncategorized", CommodityCategoryFilter.Uncategorized)]
    [InlineData("undefined", CommodityCategoryFilter.Undefined)]
    [InlineData("any", CommodityCategoryFilter.Any)]
    [InlineData("UNCATEGORIZED", CommodityCategoryFilter.Uncategorized)]
    [InlineData(null, CommodityCategoryFilter.Any)]
    [InlineData("", CommodityCategoryFilter.Any)]
    public async Task GetAll_parses_category_filter_and_passes_it_to_service(string? rawFilter, CommodityCategoryFilter expected)
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        _service.GetPageAsync(Arg.Any<Guid>(), 10, 0, expected, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((EmptyCommodities(), 0));

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, rawFilter, null, CancellationToken.None);

        Assert.IsType<Ok<IReadOnlyCollection<CommodityItemDto>>>(result);
        // Единый вызов чтения: страница и TotalCount из одного GetPageAsync (ADR-039, A3/FR-3).
        await _service.Received(1).GetPageAsync(
            Arg.Any<Guid>(), 10, 0, expected, Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("42")]
    [InlineData("food")]
    public async Task GetAll_returns_bad_request_for_invalid_category_filter(string rawFilter)
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, rawFilter, "молоко", CancellationToken.None);

        var badRequest = Assert.IsType<BadRequest<string>>(result);
        Assert.Contains("categoryFilter", badRequest.Value, StringComparison.OrdinalIgnoreCase);
        // search не влияет на 400-ветки: сервис не вызывается.
        await _service.DidNotReceiveWithAnyArgs().GetPageAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task GetAll_sets_x_total_count_header()
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        _service.GetPageAsync(Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Any, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((EmptyCommodities(), 7));

        await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, null, null, CancellationToken.None);

        Assert.Equal("7", httpContext.Response.Headers["X-Total-Count"]);
    }

    [Fact]
    public async Task GetAll_returns_bad_request_for_negative_offset()
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, -1, null, "молоко", CancellationToken.None);

        Assert.IsType<BadRequest<string>>(result);
        // search не влияет на 400-ветки: сервис не вызывается.
        await _service.DidNotReceiveWithAnyArgs().GetPageAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task GetAll_passes_search_to_service_without_modification()
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        _service.GetPageAsync(Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Any, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((EmptyCommodities(), 0));

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, null, "  молок  ", CancellationToken.None);

        Assert.IsType<Ok<IReadOnlyCollection<CommodityItemDto>>>(result);
        // search передаётся в сервис как есть (вместе с пробелами): трим/нормализация — только в сервисе
        // (ADR-039 п. 3). Эндпоинт вызван ровно один раз.
        await _service.Received(1).GetPageAsync(
            Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Any, "  молок  ", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task GetAll_without_search_keeps_previous_behavior(string? search)
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        _service.GetPageAsync(Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Any, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((EmptyCommodities(), 0));

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, null, search, CancellationToken.None);

        Assert.IsType<Ok<IReadOnlyCollection<CommodityItemDto>>>(result);
        // Сервис получает значение как есть (null / пустая строка); поведение прежнее (NFR-2).
        await _service.Received(1).GetPageAsync(
            Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Any, search, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAll_sets_x_total_count_from_total_count_not_page_size()
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        IReadOnlyCollection<CommodityItemDto> page =
        [
            new CommodityItemDto(
                Guid.NewGuid(),
                "Магнит",
                Guid.NewGuid(),
                DateTime.UtcNow,
                "Молоко 3,2%",
                1m,
                100m,
                100m,
                1,
                "Молочные продукты"),
        ];
        _service.GetPageAsync(Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Any, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((page, 7));

        await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, null, "молоко", CancellationToken.None);

        // X-Total-Count берётся из TotalCount (7), а не из размера страницы (1): иначе счётчик
        // «схлопнется» до размера страницы.
        Assert.Equal("7", httpContext.Response.Headers["X-Total-Count"]);
    }

    [Fact]
    public async Task GetAll_passes_search_and_category_filter_to_service_in_one_call()
    {
        using var _ = UserContext.SetUserId(Guid.NewGuid());
        var httpContext = new DefaultHttpContext();

        _service.GetPageAsync(Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Uncategorized, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((EmptyCommodities(), 0));

        var result = await CommodityEndpoints.GetAll(httpContext, _service, 10, 0, "uncategorized", "сыр", CancellationToken.None);

        Assert.IsType<Ok<IReadOnlyCollection<CommodityItemDto>>>(result);
        // search и categoryFilter уходят в сервис в одном вызове (пересечение условий, ADR-039 п. 1).
        await _service.Received(1).GetPageAsync(
            Arg.Any<Guid>(), 10, 0, CommodityCategoryFilter.Uncategorized, "сыр", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ListCategories_returns_key_equal_to_enum_name()
    {
        var result = CommodityEndpoints.ListCategories();

        var ok = Assert.IsType<Ok<List<CategoryDto>>>(result);
        var categories = ok.Value!;

        Assert.Contains(categories, c => c.Key == "Food" && c.Id == (int)CommodityCategory.Food);
        Assert.Contains(categories, c => c.Key == "Dairy" && c.Group == "Продукты");
        Assert.Contains(categories, c => c.Key == "Undefined" && c.Id == 0);
        // Новые продуктовые категории (ADR 022): коды 42–45 в группе «Продукты»
        Assert.Contains(categories, c => c.Key == "DriedFruits" && c.Id == 42 && c.Group == "Продукты");
        Assert.Contains(categories, c => c.Key == "Sausages" && c.Group == "Продукты");
        Assert.Contains(categories, c => c.Key == "Sweets" && c.Id == 46 && c.Group == "Продукты");
        Assert.Contains(categories, c => c.Key == "CannedFood" && c.Id == 47 && c.Group == "Продукты");
        // Товары для рукоделия остаётся плоским; Мебель и Бытовая техника с ADR 031 — в группе «Для дома»
        Assert.Contains(categories, c => c.Key == "CraftSupplies" && c.Id == 48 && c.Name == "Товары для рукоделия");
        Assert.Contains(categories, c => c.Key == "Furniture" && c.Id == 49 && c.Name == "Мебель" && c.Group == "Для дома");
        Assert.Contains(categories, c => c.Key == "HomeAppliances" && c.Id == 50 && c.Name == "Бытовая техника" && c.Group == "Для дома");
        // Снеки (код 51, группа «Продукты») и Фитнес и спорт (код 52, группа «Прочее»)
        Assert.Contains(categories, c => c.Key == "Snacks" && c.Id == 51 && c.Name == "Снеки" && c.Group == "Продукты");
        Assert.Contains(categories, c => c.Key == "FitnessAndSports" && c.Id == 52 && c.Name == "Фитнес и спорт" && c.Group == "Прочее");
        // Бытовая химия (код 53, группа «Для дома», ADR 031)
        Assert.Contains(categories, c => c.Key == "HouseholdChemicals" && c.Id == 53 && c.Name == "Бытовая химия" && c.Group == "Для дома");
        // Доставка (код 54, группа «Транспорт», ADR 038)
        Assert.Contains(categories, c => c.Key == "Delivery" && c.Id == 54 && c.Name == "Доставка" && c.Group == "Транспорт");
        Assert.All(categories, c => Assert.NotNull(c.Name));
        Assert.DoesNotContain(categories, c => string.IsNullOrWhiteSpace(c.Key));
    }

    [Fact]
    public async Task UpdateCategory_writes_category_to_cache()
    {
        var userId = Guid.NewGuid();
        var commodityId = Guid.NewGuid();
        var receiptId = Guid.NewGuid();
        using var _ = UserContext.SetUserId(userId);

        _userRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new User(userId, "admin", "ext", isAdmin: true));
        _commodityRepository.GetByIdAsync(commodityId, Arg.Any<CancellationToken>())
            .Returns(new Commodity(commodityId, receiptId, "АИ-95-К5", 1m, 100m, 0, 0m));

        var result = await CommodityEndpoints.UpdateCategory(
            commodityId,
            new UpdateCategoryRequest((int)CommodityCategory.Fuel),
            _commodityRepository,
            _userRepository,
            _cache,
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        await _commodityRepository.Received(1).UpdateCategoryAsync(commodityId, CommodityCategory.Fuel, Arg.Any<CancellationToken>());
        _cache.Received(1).TryAdd("аи-95-к5", CommodityCategory.Fuel); // FR-1.3, причина 1 из ADR 019
    }

    [Fact]
    public async Task UpdateCategory_does_not_write_undefined_to_cache()
    {
        var userId = Guid.NewGuid();
        var commodityId = Guid.NewGuid();
        var receiptId = Guid.NewGuid();
        using var _ = UserContext.SetUserId(userId);

        _userRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new User(userId, "admin", "ext", isAdmin: true));
        _commodityRepository.GetByIdAsync(commodityId, Arg.Any<CancellationToken>())
            .Returns(new Commodity(commodityId, receiptId, "АИ-95-К5", 1m, 100m, 0, 0m));

        var result = await CommodityEndpoints.UpdateCategory(
            commodityId,
            new UpdateCategoryRequest((int)CommodityCategory.Undefined),
            _commodityRepository,
            _userRepository,
            _cache,
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        await _commodityRepository.Received(1).UpdateCategoryAsync(commodityId, CommodityCategory.Undefined, Arg.Any<CancellationToken>());
        // Сброс в Undefined в кэш не пишется (инвариант 8).
        _cache.DidNotReceiveWithAnyArgs().TryAdd(default!, default);
    }

    [Fact]
    public async Task UpdateCategory_with_null_category_resets_to_null_without_cache_write()
    {
        var userId = Guid.NewGuid();
        var commodityId = Guid.NewGuid();
        var receiptId = Guid.NewGuid();
        using var _ = UserContext.SetUserId(userId);

        _userRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new User(userId, "admin", "ext", isAdmin: true));
        _commodityRepository.GetByIdAsync(commodityId, Arg.Any<CancellationToken>())
            .Returns(new Commodity(commodityId, receiptId, "АИ-95-К5", 1m, 100m, 0, 0m));

        var result = await CommodityEndpoints.UpdateCategory(
            commodityId,
            new UpdateCategoryRequest(null),
            _commodityRepository,
            _userRepository,
            _cache,
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        // null — сброс в category_id = NULL; в кэш не пишется.
        await _commodityRepository.Received(1).UpdateCategoryAsync(commodityId, null, Arg.Any<CancellationToken>());
        _cache.DidNotReceiveWithAnyArgs().TryAdd(default!, default);
    }

    [Fact]
    public async Task UpdateCategory_returns_forbidden_for_non_admin()
    {
        var userId = Guid.NewGuid();
        var commodityId = Guid.NewGuid();
        using var _ = UserContext.SetUserId(userId);

        _userRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new User(userId, "user", "ext", isAdmin: false));

        var result = await CommodityEndpoints.UpdateCategory(
            commodityId,
            new UpdateCategoryRequest((int)CommodityCategory.Fuel),
            _commodityRepository,
            _userRepository,
            _cache,
            CancellationToken.None);

        Assert.IsType<ForbidHttpResult>(result);
        await _commodityRepository.DidNotReceiveWithAnyArgs().UpdateCategoryAsync(default, default, default);
        _cache.DidNotReceiveWithAnyArgs().TryAdd(default!, default);
    }
}