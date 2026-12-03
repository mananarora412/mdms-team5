using System.ComponentModel.DataAnnotations;
using MDMS.Application.DTOs;

namespace MDMS.Tests;

public class PagedQueryAndResultTests
{
    [Fact]
    public void PagedResult_Create_ComputesPagingMetadata()
    {
        var result = PagedResult<string>.Create(["a", "b"], page: 2, pageSize: 2, totalCount: 5);

        Assert.Equal(2, result.Page);
        Assert.Equal(2, result.PageSize);
        Assert.Equal(5, result.TotalCount);
        Assert.Equal(3, result.TotalPages);
        Assert.True(result.HasPrevious);
        Assert.True(result.HasNext);
    }

    [Fact]
    public void PagedResult_Create_EmptyResult_HasZeroTotalPages()
    {
        var result = PagedResult<string>.Create([], page: 1, pageSize: 10, totalCount: 0);

        Assert.Equal(0, result.TotalPages);
        Assert.False(result.HasPrevious);
        Assert.False(result.HasNext);
    }

    [Fact]
    public void PagedQuery_ValidDefaults_PassesValidation()
    {
        var query = new PagedQuery { Page = 1, PageSize = 10, SortDir = "asc" };
        var results = ValidateModel(query);

        Assert.Empty(results);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public void PagedQuery_OutOfRangePaging_FailsValidation(int page, int pageSize)
    {
        var query = new PagedQuery { Page = page, PageSize = pageSize };
        var results = ValidateModel(query);

        Assert.NotEmpty(results);
    }

    [Fact]
    public void PagedQuery_InvalidSortDir_FailsValidation()
    {
        var query = new PagedQuery { SortDir = "sideways" };
        var results = ValidateModel(query);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(PagedQuery.SortDir)));
    }

    private static List<ValidationResult> ValidateModel(object model)
    {
        var context = new ValidationContext(model);
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return results;
    }
}
