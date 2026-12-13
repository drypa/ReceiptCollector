using ReceiptCollector.Analytics.Application.Modules.Commodities.Models;

namespace ReceiptCollector.Analytics.Application.Modules.Commodities.Contracts;

/// <summary>
/// Чтение страницы товаров пользователя (ADR-039, A3). Единый метод возвращает и страницу,
/// и общее количество по одному и тому же предикату — согласованность выборки и счётчика
/// (FR-3) гарантируется структурно, а не «по договорённости» между двумя вызовами.
/// </summary>
public interface ICommodityReadService
{
    /// <summary>
    /// Постраничное чтение товаров пользователя с фильтрами (форма кортежа — как у
    /// <c>IMerchantRepository.GetPageAsync</c>, ADR-037).
    /// </summary>
    /// <param name="userId">Владелец товаров: скоуп <c>c.Receipt.UserId == userId</c> сохраняется всегда.</param>
    /// <param name="limit">Размер страницы (проверяется вызывающей стороной).</param>
    /// <param name="offset">Смещение страницы (проверяется вызывающей стороной).</param>
    /// <param name="categoryFilter">Существующий фильтр по категории, семантика не меняется.</param>
    /// <param name="search">
    /// Необязательный терм поиска по <c>commodities.name</c>: подстрока без учёта регистра,
    /// спецсимволы трактуются литерально. Нормализация (<c>Trim</c>, отсечение пустого,
    /// обрезка до 200 символов) выполняется сервисом; <c>null</c>/пусто/пробелы — без фильтра.
    /// Терм не логируется (ADR-039 п. 9).
    /// </param>
    /// <param name="cancellationToken">Токен отмены (всегда последний параметр).</param>
    Task<(IReadOnlyCollection<CommodityItemDto> Items, int TotalCount)> GetPageAsync(
        Guid userId,
        int limit,
        int offset,
        CommodityCategoryFilter categoryFilter = CommodityCategoryFilter.Any,
        string? search = null,
        CancellationToken cancellationToken = default);
}
