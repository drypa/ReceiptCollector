using Microsoft.EntityFrameworkCore;
using ReceiptCollector.Analytics.Application.Modules.Commodities.Contracts;
using ReceiptCollector.Analytics.Application.Modules.Commodities.Models;
using ReceiptCollector.Analytics.Infrastructure.Persistence.Postgres;

namespace ReceiptCollector.Analytics.Infrastructure.Modules.Commodities;

internal sealed class CommodityReadService : ICommodityReadService
{
    // Верхняя граница осмысленного поискового терма (ADR-039, C2): commodities.name — varchar(256),
    // терм длиннее не может дать совпадений. Обрезка без ошибки; клиент ограничивает ввод maxLength.
    private const int MaxSearchTermLength = 200;

    private readonly ReceiptDbContext _dbContext;

    public CommodityReadService(ReceiptDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<(IReadOnlyCollection<CommodityItemDto> Items, int TotalCount)> GetPageAsync(
        Guid userId,
        int limit,
        int offset,
        CommodityCategoryFilter categoryFilter = CommodityCategoryFilter.Any,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildFilteredQuery(userId, categoryFilter, NormalizeSearchTerm(search));

        // COUNT — по тому же отфильтрованному запросу и до Skip/Take: иначе получили бы размер
        // страницы вместо общего числа (ADR-039, A3/FR-3). Include на COUNT не влияет — EF его не транслирует.
        var totalCount = await query
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        var items = await query
            .OrderByDescending(c => c.Receipt.PurchasedAt)
            .ThenBy(c => c.Name)
            // Третий ключ (ADR-039 п. 1): детерминированный порядок при совпадении PurchasedAt/Name,
            // иначе страницы могут «плавать» между запросами.
            .ThenBy(c => c.Id)
            .Skip(offset)
            .Take(limit)
            .Select(c => new CommodityItemDto(
                c.Id,
                c.Receipt.Merchant.Name,
                c.ReceiptId,
                c.Receipt.PurchasedAt,
                c.Name,
                c.Quantity,
                c.UnitPrice,
                c.Quantity * c.UnitPrice,
                c.CategoryId,
                c.CategoryName))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return (items, totalCount);
    }

    private IQueryable<CommodityEntity> BuildFilteredQuery(
        Guid userId,
        CommodityCategoryFilter categoryFilter,
        string? searchTerm)
    {
        var query = ApplyFilter(
            _dbContext.Commodities
                .AsNoTracking()
                .Include(c => c.Receipt)
                .ThenInclude(r => r.Merchant)
                .Where(c => c.Receipt.UserId == userId),
            categoryFilter);

        // NFR-2: при null/пустом/пробельном терме предикат по имени не добавляется —
        // SQL без ILIKE остаётся прежним.
        if (searchTerm is not null)
        {
            var pattern = BuildLikePattern(searchTerm);

            // Спецсимволы трактуются литерально (ADR-039, B2): экранированный терм + escape-символ
            // из одного обратного слэша. Запрос параметризован Npgsql — инъекций нет.
            query = query.Where(c => EF.Functions.ILike(c.Name, pattern, escapeCharacter: "\\"));
        }

        return query;
    }

    /// <summary>
    /// <c>null</c>, если терма нет или он состоит только из пробелов; иначе <c>Trim</c> и обрезка
    /// до <see cref="MaxSearchTermLength"/> символов (ADR-039, C2) — без исключений.
    /// </summary>
    private static string? NormalizeSearchTerm(string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        return trimmed.Length <= MaxSearchTermLength
            ? trimmed
            : trimmed[..MaxSearchTermLength];
    }

    /// <summary>
    /// LIKE-паттерн подстрочного поиска: <c>%</c> + экранированный терм + <c>%</c>.
    /// Порядок экранирования обязателен (ADR-039, B2): сначала <c>\</c>, затем <c>%</c>, затем <c>_</c>,
    /// иначе обратный слэш экранирует сам себя повторно.
    /// </summary>
    private static string BuildLikePattern(string term)
    {
        var escaped = term
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

        return $"%{escaped}%";
    }

    private static IQueryable<CommodityEntity> ApplyFilter(
        IQueryable<CommodityEntity> query,
        CommodityCategoryFilter categoryFilter)
    {
        return categoryFilter switch
        {
            CommodityCategoryFilter.Uncategorized => query.Where(c => c.CategoryId == null),
            // «Не указана» = строки без содержательной категории: NULL (миграция и сбросы
            // пишут NULL, не 0 — ADR-009 п. 8) или легаси-0. Совпадает с определением
            // кандидата в остальном коде (кэш-инициализация, разрешительные проверки,
            // счётчик кнопки на странице «Товары»).
            CommodityCategoryFilter.Undefined => query.Where(c => c.CategoryId == null || c.CategoryId == 0),
            _ => query
        };
    }
}
