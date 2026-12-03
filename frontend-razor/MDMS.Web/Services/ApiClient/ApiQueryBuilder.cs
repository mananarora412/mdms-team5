using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;

namespace MDMS.Web.Services.ApiClient;

internal sealed class ApiQueryBuilder
{
    private readonly Dictionary<string, string?> _parameters = new(StringComparer.Ordinal);

    public ApiQueryBuilder Add(string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _parameters[key] = value.Trim();
        }

        return this;
    }

    public ApiQueryBuilder Add(string key, int? value)
    {
        if (value.HasValue)
        {
            _parameters[key] = value.Value.ToString(CultureInfo.InvariantCulture);
        }

        return this;
    }

    public ApiQueryBuilder Add(string key, bool? value)
    {
        if (value.HasValue)
        {
            _parameters[key] = value.Value ? "true" : "false";
        }

        return this;
    }

    public ApiQueryBuilder Add(string key, DateOnly? value)
    {
        if (value.HasValue)
        {
            _parameters[key] = value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return this;
    }

    public ApiQueryBuilder Add<TEnum>(string key, TEnum? value) where TEnum : struct, Enum
    {
        if (value.HasValue)
        {
            _parameters[key] = value.Value.ToString();
        }

        return this;
    }

    public ApiQueryBuilder AddPaged(PagedApiQuery? query)
    {
        if (query is null)
        {
            return this;
        }

        return Add("page", query.Page)
            .Add("pageSize", query.PageSize)
            .Add("search", query.Search)
            .Add("sortBy", query.SortBy)
            .Add("sortDir", query.SortDir);
    }

    public string BuildUri(string basePath)
    {
        return _parameters.Count > 0
            ? QueryHelpers.AddQueryString(basePath, _parameters)
            : basePath;
    }
}
