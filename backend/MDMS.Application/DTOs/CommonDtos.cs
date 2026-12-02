using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasPrevious,
    bool HasNext)
{
    public static PagedResult<T> Create(
        IReadOnlyList<T> items,
        int page,
        int pageSize,
        int totalCount)
    {
        var totalPages = totalCount <= 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResult<T>(
            Items: items,
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages,
            HasPrevious: totalPages > 0 && page > 1,
            HasNext: page < totalPages);
    }
}

public sealed record ScopedReadResult<T>(T? Value, string? NotFoundMessage)
{
    public static ScopedReadResult<T> Ok(T value) => new(value, null);
    public static ScopedReadResult<T> NotFound(string message) => new(default, message);
}

public record PagedQuery : IValidatableObject
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;

    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = DefaultPage;

    [Range(1, MaxPageSize, ErrorMessage = "PageSize must be between 1 and 100.")]
    public int PageSize { get; init; } = DefaultPageSize;

    [StringLength(100, ErrorMessage = "Search term cannot exceed 100 characters.")]
    public string? Search { get; init; }

    public string? SortBy { get; init; }

    public string? SortDir { get; init; }

    public string? NormalizedSearch => string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(SortDir) &&
            !string.Equals(SortDir.Trim(), "asc", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(SortDir.Trim(), "desc", StringComparison.OrdinalIgnoreCase))
        {
            yield return new ValidationResult(
                "SortDir must be 'asc' or 'desc'.",
                [nameof(SortDir)]);
        }
    }
}
