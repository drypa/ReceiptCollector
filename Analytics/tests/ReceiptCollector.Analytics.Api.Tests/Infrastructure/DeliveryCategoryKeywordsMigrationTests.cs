using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ReceiptCollector.Analytics.Domain.Modules.Commodities;
using ReceiptCollector.Analytics.Infrastructure.Persistence.Postgres;
using Testcontainers.PostgreSql;

namespace ReceiptCollector.Analytics.Api.Tests.Infrastructure;

/// <summary>
/// Тесты миграции-сида ключевых слов категории «Доставка» (ADR-038 п. 3, задача 02).
/// Скрипт <c>20261212120000_add_delivery_category_keywords.sql</c> обязан быть строго
/// аддитивным: один <c>INSERT ... ON CONFLICT DO NOTHING</c> с 32 строками
/// (7 boost Delivery + 25 exclude Other/Taxi/Carsharing/Telecommunication), без DDL и без
/// изменения существующих строк. Postgres-тесты применяют РЕАЛЬНЫЙ файл скрипта из репозитория
/// (копируется в output тестовой сборки, см. csproj) к схеме из EF-модели одним
/// Npgsql-сеансом — как это делает <c>MigrationRunner</c>.
/// <para>
/// Задача 03: тесты матчинга на этом же реальном сиде (ADR-038 п. 2) — четыре референсных
/// названия, «Доставка на такси», дефисный «пункт-выдачи» и регрессия обычных строк такси.
/// </para>
/// </summary>
public sealed class DeliveryCategoryKeywordsMigrationTests : IAsyncLifetime
{
    private const string MigrationScriptFileName = "20261212120000_add_delivery_category_keywords.sql";

    /// <summary>Итог таблицы ADR-038 п. 3: 7 boost + 25 exclude = 32 строки.</summary>
    private const int ExpectedRowCount = 32;

    private const int ExpectedBoostRowCount = 7;
    private const int ExpectedExcludeRowCount = 25;

    private const string SeedBeginMarker = "-- seed:begin";
    private const string SeedEndMarker = "-- seed:end";

    private readonly PostgreSqlContainer _postgresContainer;
    private string _connectionString = string.Empty;

    public DeliveryCategoryKeywordsMigrationTests()
    {
        _postgresContainer = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithCleanUp(true)
            .Build();
    }

    /// <summary>
    /// Инварианты 3 и 4 плана: скрипт не создаёт/не меняет схему и не изменяет существующие
    /// данные. Проверяются именно SQL-инструкции (комментарии отбрасываются): в скрипте нет
    /// DDL и destructive-DML, единственная инструкция — INSERT.
    /// </summary>
    [Fact]
    public async Task Script_contains_only_insert_statements()
    {
        var script = await ReadMigrationScriptAsync();
        var statements = StripComments(script);

        foreach (var forbidden in new[] { "CREATE", "ALTER", "DROP", "UPDATE", "DELETE", "TRUNCATE" })
        {
            Assert.DoesNotContain(forbidden, statements, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Single(Regex.Matches(statements, @"\bINSERT\s+INTO\b", RegexOptions.IgnoreCase).Cast<Match>());
        Assert.Contains("ON CONFLICT DO NOTHING", statements, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Состав и распределение строк по таблице ADR-038 п. 3: всего 32, boost 7 (все — Delivery 54),
    /// exclude 25 (Other 255 — 7, Taxi 35 — 6, Carsharing 36 — 6, Telecommunication 39 — 6),
    /// строк других категорий и типов списка нет.
    /// </summary>
    [Fact]
    public async Task Migration_inserts_delivery_boost_and_excludes_for_target_categories()
    {
        await ExecuteScriptAsync(await ReadMigrationScriptAsync());

        await using var context = CreateContext();

        Assert.Equal(ExpectedRowCount, await context.CommodityCategoryKeywords.CountAsync());
        Assert.Equal(
            ExpectedBoostRowCount,
            await context.CommodityCategoryKeywords.CountAsync(k => k.ListType == "boost"));
        Assert.Equal(
            ExpectedExcludeRowCount,
            await context.CommodityCategoryKeywords.CountAsync(k => k.ListType == "exclude"));

        // Все boost — только у Delivery (54).
        Assert.Equal(
            ExpectedBoostRowCount,
            await context.CommodityCategoryKeywords.CountAsync(
                k => k.ListType == "boost" && k.CategoryId == (int)CommodityCategory.Delivery));

        // Exclude распределены ровно по четырём категориям-целям.
        var excludesByCategory = await context.CommodityCategoryKeywords
            .Where(k => k.ListType == "exclude")
            .GroupBy(k => k.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToListAsync();

        Assert.Equal(4, excludesByCategory.Count);
        Assert.Equal(7, excludesByCategory.Single(x => x.CategoryId == (int)CommodityCategory.Other).Count);
        Assert.Equal(6, excludesByCategory.Single(x => x.CategoryId == (int)CommodityCategory.Taxi).Count);
        Assert.Equal(6, excludesByCategory.Single(x => x.CategoryId == (int)CommodityCategory.Carsharing).Count);
        Assert.Equal(
            6,
            excludesByCategory.Single(x => x.CategoryId == (int)CommodityCategory.Telecommunication).Count);

        // Никаких строк других категорий/типов: множество пар (category_id, list_type) закрыто.
        var pairs = await context.CommodityCategoryKeywords
            .Select(k => new { k.CategoryId, k.ListType })
            .Distinct()
            .ToListAsync();

        Assert.Equal(
            new[]
            {
                ((int)CommodityCategory.Delivery, "boost"),
                ((int)CommodityCategory.Other, "exclude"),
                ((int)CommodityCategory.Taxi, "exclude"),
                ((int)CommodityCategory.Carsharing, "exclude"),
                ((int)CommodityCategory.Telecommunication, "exclude"),
            }.OrderBy(p => p.Item1).ThenBy(p => p.Item2, StringComparer.Ordinal),
            pairs.Select(p => (p.CategoryId, p.ListType))
                .OrderBy(p => p.Item1)
                .ThenBy(p => p.Item2, StringComparer.Ordinal));
    }

    /// <summary>
    /// Точечные проверки слов из таблицы ADR-038 п. 3 и запрет «улучшать» сид словом «такси»
    /// (решение 7 покрыто существующими токенами доставки).
    /// </summary>
    [Fact]
    public async Task Migration_seed_words_match_adr_table()
    {
        await ExecuteScriptAsync(await ReadMigrationScriptAsync());

        await using var context = CreateContext();

        Assert.True(await ExistsAsync(context, CommodityCategory.Delivery, "boost", "доставк"));
        Assert.True(await ExistsAsync(context, CommodityCategory.Delivery, "boost", "пункт выдач"));
        Assert.True(await ExistsAsync(context, CommodityCategory.Delivery, "boost", "почтовое отправлен"));
        Assert.True(await ExistsAsync(context, CommodityCategory.Other, "exclude", "доставк"));
        Assert.True(await ExistsAsync(context, CommodityCategory.Taxi, "exclude", "курьер"));
        Assert.True(await ExistsAsync(context, CommodityCategory.Carsharing, "exclude", "доставк"));
        Assert.True(await ExistsAsync(context, CommodityCategory.Telecommunication, "exclude", "почтомат"));

        // Слова «такси» в сиде нет: «Доставка на такси» различается признаками доставки.
        Assert.False(await ExistsAsync(context, CommodityCategory.Delivery, "boost", "такси"));

        var words = await context.CommodityCategoryKeywords
            .Select(k => k.Word)
            .ToListAsync();
        Assert.DoesNotContain(words, w => w.Contains("такси", StringComparison.OrdinalIgnoreCase));

        // Полный boost-список Delivery — ровно 7 слов таблицы ADR-038 п. 3.
        var deliveryBoosts = await context.CommodityCategoryKeywords
            .Where(k => k.CategoryId == (int)CommodityCategory.Delivery && k.ListType == "boost")
            .Select(k => k.NormalizedWord)
            .ToListAsync();

        var expectedDeliveryBoosts = new[]
        {
            "доставк",
            "курьер",
            "пункт выдач",
            "пвз",
            "постамат",
            "почтомат",
            "почтовое отправлен",
        };

        Assert.Equal(
            expectedDeliveryBoosts.OrderBy(w => w, StringComparer.Ordinal),
            deliveryBoosts.OrderBy(w => w, StringComparer.Ordinal));
    }

    /// <summary>
    /// ADR-035 B1: повторное выполнение блока сида не падает и не меняет состав — защита
    /// <c>ON CONFLICT DO NOTHING</c>; дубликатов в таблице нет.
    /// </summary>
    [Fact]
    public async Task Migration_is_idempotent_on_replay()
    {
        var script = await ReadMigrationScriptAsync();
        await ExecuteScriptAsync(script);

        await using (var context = CreateContext())
        {
            Assert.Equal(ExpectedRowCount, await context.CommodityCategoryKeywords.CountAsync());
        }

        var seedBlock = ExtractSeedBlock(script);
        await ExecuteScriptAsync(seedBlock);
        await ExecuteScriptAsync(seedBlock);

        await using (var context = CreateContext())
        {
            Assert.Equal(ExpectedRowCount, await context.CommodityCategoryKeywords.CountAsync());

            var duplicates = await context.CommodityCategoryKeywords
                .GroupBy(k => new { k.CategoryId, k.ListType, k.NormalizedWord })
                .Select(g => new { g.Key, Count = g.Count() })
                .Where(x => x.Count > 1)
                .ToListAsync();

            Assert.Empty(duplicates);
        }
    }

    /// <summary>
    /// Скрипт строго аддитивен: существующая «пользовательская» строка другой категории
    /// остаётся на месте и не изменяется.
    /// </summary>
    [Fact]
    public async Task Script_does_not_touch_existing_seed_rows()
    {
        var existingId = Guid.NewGuid();

        await using (var context = CreateContext())
        {
            context.CommodityCategoryKeywords.Add(new CommodityCategoryKeywordEntity
            {
                Id = existingId,
                CategoryId = (int)CommodityCategory.HouseholdChemicals,
                ListType = "boost",
                Word = "губка",
                NormalizedWord = "губка",
            });
            await context.SaveChangesAsync();
        }

        await ExecuteScriptAsync(await ReadMigrationScriptAsync());

        await using (var context = CreateContext())
        {
            var existing = await context.CommodityCategoryKeywords.SingleAsync(k => k.Id == existingId);

            Assert.Equal((int)CommodityCategory.HouseholdChemicals, existing.CategoryId);
            Assert.Equal("boost", existing.ListType);
            Assert.Equal("губка", existing.Word);
            Assert.Equal("губка", existing.NormalizedWord);

            Assert.Equal(ExpectedRowCount + 1, await context.CommodityCategoryKeywords.CountAsync());
        }
    }

    // ===== Матчинг на реальном сиде (задача 03, ADR-038 п. 2) =====

    /// <summary>
    /// Критерий приёмки: четыре референсных названия получают boost <c>Delivery</c> и exclude
    /// конкурентов (<c>Taxi</c>/<c>Carsharing</c>/<c>Other</c>/<c>Telecommunication</c>), но не
    /// получают boost этих конкурирующих категорий.
    /// </summary>
    [Theory]
    [InlineData("Курьерская доставка")]
    [InlineData("Доставка транспортной компанией")]
    [InlineData("Доставка товара клиенту")]
    [InlineData("Доставка товара в пункт-выдачи")]
    public async Task Reference_names_boost_delivery_and_exclude_competitors(string productName)
    {
        var hints = await GetHintsForSeedAsync(productName);

        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Delivery && h.ListType == KeywordListType.Boost);
        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Taxi && h.ListType == KeywordListType.Exclude);
        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Carsharing && h.ListType == KeywordListType.Exclude);
        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Other && h.ListType == KeywordListType.Exclude);
        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Telecommunication && h.ListType == KeywordListType.Exclude);

        Assert.DoesNotContain(
            hints,
            h => (h.Category is CommodityCategory.Taxi
                    or CommodityCategory.Carsharing
                    or CommodityCategory.Other
                    or CommodityCategory.Telecommunication)
                && h.ListType == KeywordListType.Boost);
    }

    /// <summary>
    /// Решение заказчика 7 (ADR-038 п. 2): «Доставка на такси» — это <c>Delivery</c>, не
    /// <c>Taxi</c>. Признак <c>доставк</c> даёт boost Delivery и exclude Taxi; boost Taxi
    /// не появляется (сид словом «такси» не расширялся).
    /// </summary>
    [Fact]
    public async Task Delivery_by_taxi_is_delivery_not_taxi()
    {
        var hints = await GetHintsForSeedAsync("Доставка на такси");

        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Delivery && h.ListType == KeywordListType.Boost);
        Assert.Contains(
            hints,
            h => h.Category == CommodityCategory.Taxi && h.ListType == KeywordListType.Exclude);
        Assert.DoesNotContain(
            hints,
            h => (h.Category == CommodityCategory.Taxi || h.Category == CommodityCategory.Carsharing)
                && h.ListType == KeywordListType.Boost);
    }

    /// <summary>
    /// Зафиксированный компромисс ADR-038 п. 3: `пункт выдач` (с пробелом) не матчится на
    /// дефисное «пункт-выдачи»; подсказку такому названию даёт только `доставк`. Вариант с
    /// пробелом («пункт выдачи») по-прежнему матчится — поведение не менялось.
    /// </summary>
    [Fact]
    public async Task Point_hyphen_is_not_matched()
    {
        const string hyphenName = "Доставка товара в пункт-выдачи";

        Assert.Contains("пункт-выдачи", CommodityNameNormalizer.NormalizeName(hyphenName));

        var hyphenHints = await GetHintsForSeedAsync(hyphenName);

        Assert.DoesNotContain(hyphenHints, h => h.NormalizedWord == "пункт выдач");
        Assert.Contains(
            hyphenHints,
            h => h.Category == CommodityCategory.Delivery
                && h.ListType == KeywordListType.Boost
                && h.NormalizedWord == "доставк");

        var spacedHints = await GetHintsForSeedAsync("Доставка товара в пункт выдачи");

        Assert.Contains(
            spacedHints,
            h => h.Category == CommodityCategory.Delivery
                && h.ListType == KeywordListType.Boost
                && h.NormalizedWord == "пункт выдач");
    }

    /// <summary>
    /// Регрессия разграничения Taxi (ADR-038 п. 2, план проверки п. 4): обычные строки такси без
    /// признаков доставки не получают подсказок от сида Delivery — ни boost, ни exclude.
    /// </summary>
    [Theory]
    [InlineData("Такси")]
    [InlineData("Поездка Яндекс Такси")]
    [InlineData("Яндекс Go Такси")]
    public async Task Plain_taxi_strings_are_not_affected(string productName)
    {
        var hints = await GetHintsForSeedAsync(productName);

        Assert.Empty(hints);
    }

    // ===== Инфраструктура =====

    public async Task InitializeAsync()
    {
        await _postgresContainer.StartAsync(CancellationToken.None);
        _connectionString = _postgresContainer.GetConnectionString();

        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _postgresContainer.DisposeAsync();
    }

    private ReceiptDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<ReceiptDbContext>()
            .UseNpgsql(_connectionString)
            .UseSnakeCaseNamingConvention();

        return new ReceiptDbContext(builder.Options);
    }

    private async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(CancellationToken.None);
        return connection;
    }

    private static Task<bool> ExistsAsync(
        ReceiptDbContext context,
        CommodityCategory category,
        string listType,
        string normalizedWord)
        => context.CommodityCategoryKeywords.AnyAsync(k =>
            k.CategoryId == (int)category &&
            k.ListType == listType &&
            k.NormalizedWord == normalizedWord);

    /// <summary>
    /// Применяет реальный сид и возвращает подсказки матчера для названия товара: снимок
    /// строится из строк таблицы (как в проде — полное чтение), название нормализуется
    /// <see cref="CommodityNameNormalizer.NormalizeName"/> (ADR-034) до вызова матчера.
    /// </summary>
    private async Task<IReadOnlyList<CommodityCategoryKeyword>> GetHintsForSeedAsync(string productName)
    {
        await ExecuteScriptAsync(await ReadMigrationScriptAsync());

        var snapshot = await ReadSnapshotAsync();

        return CategoryKeywordMatcher.GetHints(snapshot, CommodityNameNormalizer.NormalizeName(productName));
    }

    private async Task<CommodityCategoryKeywordSnapshot> ReadSnapshotAsync()
    {
        await using var context = CreateContext();

        var entities = await context.CommodityCategoryKeywords
            .AsNoTracking()
            .ToListAsync(CancellationToken.None);

        var keywords = entities
            .Select(entity => new CommodityCategoryKeyword(
                entity.Id,
                (CommodityCategory)entity.CategoryId,
                ParseListType(entity.ListType),
                entity.Word,
                entity.NormalizedWord))
            .ToArray();

        return new CommodityCategoryKeywordSnapshot(keywords);
    }

    private static KeywordListType ParseListType(string listType)
        => listType switch
        {
            KeywordListTypeNames.Boost => KeywordListType.Boost,
            KeywordListTypeNames.Exclude => KeywordListType.Exclude,
            _ => throw new InvalidOperationException($"Unknown keyword list type '{listType}'."),
        };

    private static async Task<string> ReadMigrationScriptAsync()
    {
        var scriptPath = Path.Combine(AppContext.BaseDirectory, "Scripts", MigrationScriptFileName);
        return await File.ReadAllTextAsync(scriptPath);
    }

    private async Task ExecuteScriptAsync(string script)
    {
        // Скрипт выполняется целиком одним Npgsql-сеансом — как это делает MigrationRunner
        // (транзакция на скрипт и учёт в migration_scripts_history — свойства раннера).
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(script, connection);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    /// <summary>
    /// Вырезает блок сида между маркерами <c>-- seed:begin</c> / <c>-- seed:end</c>
    /// (маркеры нужны тесту идемпотентности и не влияют на выполнение скрипта).
    /// </summary>
    private static string ExtractSeedBlock(string script)
    {
        var begin = script.IndexOf(SeedBeginMarker, StringComparison.Ordinal);
        var end = script.IndexOf(SeedEndMarker, StringComparison.Ordinal);

        Assert.True(begin >= 0 && end > begin, "В скрипте миграции должны быть маркеры -- seed:begin/-- seed:end.");

        return script[(begin + SeedBeginMarker.Length)..end];
    }

    /// <summary>
    /// Отбрасывает строки-комментарии: проверка «только INSERT» относится к исполняемым
    /// инструкциями, а не к пояснениям в заголовке скрипта.
    /// </summary>
    private static string StripComments(string script)
        => string.Join(
            '\n',
            script.Split('\n')
                .Select(line => line.TrimStart().StartsWith("--", StringComparison.Ordinal)
                    ? string.Empty
                    : line));
}
