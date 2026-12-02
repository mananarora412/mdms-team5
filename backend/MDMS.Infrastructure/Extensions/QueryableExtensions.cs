using MDMS.Application.DTOs;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Extensions;

public static class QueryableExtensions
{
    /// <summary>
    /// Executes database-side count and Skip/Take pagination on an already filtered and deterministically ordered query.
    /// </summary>
    public static Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        PagedQuery pagedQuery,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pagedQuery);
        return query.ToPagedResultAsync(pagedQuery.Page, pagedQuery.PageSize, cancellationToken);
    }

    /// <summary>
    /// Executes database-side count and Skip/Take pagination on an already filtered and deterministically ordered query.
    /// </summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page), page, "Page must be at least 1.");
        }

        if (pageSize is < 1 or > PagedQuery.MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                pageSize,
                $"PageSize must be between 1 and {PagedQuery.MaxPageSize}.");
        }

        var totalCount = await query.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PagedResult<T>.Create([], page, pageSize, 0);
        }

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<T>.Create(items, page, pageSize, totalCount);
    }
}
