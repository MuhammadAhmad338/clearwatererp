namespace ClearwaterERP.Api.DTOs;

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

/// <summary>Base for list queries bound from the query string (?page=2&amp;pageSize=50).</summary>
public abstract class PagedQuery
{
    public const int MaxPageSize = 200;

    private int _page = 1;
    private int _pageSize = 50;

    public int Page { get => _page; set => _page = Math.Max(1, value); }
    public int PageSize { get => _pageSize; set => _pageSize = Math.Clamp(value, 1, MaxPageSize); }

    public int Skip => (Page - 1) * PageSize;
}
