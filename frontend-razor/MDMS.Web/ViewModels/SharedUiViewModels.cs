namespace MDMS.Web.ViewModels;

public sealed record PageHeaderViewModel(
    string Title,
    string? Subtitle = null,
    string? Eyebrow = null,
    string? ActionLabel = null,
    string? ActionUrl = null,
    string? ActionDialogTarget = null);

public sealed record StatCardViewModel(
    string Label,
    string Value,
    string? Hint = null,
    string? Url = null,
    string? Icon = null,
    string? Unit = null,
    string? Tone = null);

public sealed record StatusBadgeViewModel(string Label)
{
    public string Variant => Label.Trim().ToLowerInvariant() switch
    {
        "active" or "online" or "paid" or "resolved" or "acknowledged" or "success" or "succeeded" => "success",
        "pending" or "warning" or "open" or "high" or "maintenance" or "pendingverification" or "capturedunapplied" => "warning",
        "overdue" or "critical" or "tamper" or "failed" => "danger",
        "info" or "processing" or "denied" or "medium" or "created" => "info",
        _ => "neutral",
    };

    public bool IsPulsing => Label.Trim().ToLowerInvariant() is "critical" or "tamper" or "capturedunapplied";
}

public sealed record DataTableColumnViewModel(
    string Key,
    string Label,
    bool Sortable = false,
    string? SortUrl = null,
    string? SortDirection = null);

public sealed record DataTableCellViewModel(string Text, string? Status = null);

public sealed record DataTableActionViewModel(
    string Label,
    string Url,
    string? Variant = null,
    string? DialogTarget = null,
    IReadOnlyDictionary<string, string>? DataAttributes = null,
    string? Icon = null,
    bool SeparatorBefore = false);

public sealed record DataTableRowViewModel(
    string Key,
    IReadOnlyDictionary<string, DataTableCellViewModel> Cells,
    IReadOnlyList<DataTableActionViewModel>? Actions = null);

public sealed class DataTableViewModel
{
    public string Caption { get; init; } = "Data table";
    public IReadOnlyList<DataTableColumnViewModel> Columns { get; init; } = [];
    public IReadOnlyList<DataTableRowViewModel> Rows { get; init; } = [];
    public bool IsLoading { get; init; }
    public bool Selectable { get; init; }
    public string? SearchAction { get; init; }
    public string? SearchValue { get; init; }
    public string SearchPlaceholder { get; init; } = "Search records";
    public IReadOnlyDictionary<string, string>? HiddenInputs { get; init; }
    public string EmptyTitle { get; init; } = "No records found";
    public string EmptyDescription { get; init; } = "There are no records to display.";
    public PaginationViewModel? Pagination { get; init; }
}

public sealed record PaginationLinkViewModel(int Page, string Url, bool IsCurrent = false, bool IsEllipsis = false);

public sealed record PaginationViewModel(
    int CurrentPage,
    int PageSize,
    int TotalRecords,
    IReadOnlyList<PaginationLinkViewModel> Links,
    string? PreviousUrl,
    string? NextUrl);

public sealed record FormFieldViewModel(
    string Name,
    string Label,
    string Value = "",
    string InputType = "text",
    string? Placeholder = null,
    string? HelpText = null,
    string? ErrorMessage = null,
    bool Required = false,
    bool Disabled = false);

public sealed record SelectOptionViewModel(string Value, string Label, bool Selected = false);

public sealed record SelectFieldViewModel(
    string Name,
    string Label,
    IReadOnlyList<SelectOptionViewModel> Options,
    string? HelpText = null,
    string? ErrorMessage = null,
    bool Required = false,
    bool Disabled = false);

public sealed record ToggleFieldViewModel(
    string Name,
    string Label,
    bool IsChecked,
    string? HelpText = null,
    bool Disabled = false);

public sealed record ModalViewModel(
    string Id,
    string Title,
    string Body,
    string ConfirmLabel = "Continue",
    string CancelLabel = "Cancel",
    string ConfirmVariant = "primary");

public sealed record TabItemViewModel(string Key, string Label, string Url, bool IsActive = false, string? PermissionKey = null);

public sealed record TabsViewModel(string Label, IReadOnlyList<TabItemViewModel> Tabs);

public sealed record TimeRangeToggleViewModel(
    string Name,
    string SelectedRange = "Week",
    IReadOnlyList<string>? Ranges = null)
{
    public IReadOnlyList<string> Options => Ranges ?? ["Day", "Week", "Month", "Year"];
}

public sealed record ChartDatasetViewModel(
    string Label,
    IReadOnlyList<decimal> Data,
    int? ColorIndex = null,
    string? ColorToken = null,
    bool Fill = false,
    IReadOnlyList<string>? PointColorTokens = null);

public sealed record ChartConfigViewModel(
    string Type,
    IReadOnlyList<string> Labels,
    IReadOnlyList<ChartDatasetViewModel> Datasets,
    string? Unit = null,
    bool Stacked = false,
    bool ShowLegend = true);

public sealed record ChartCardViewModel(
    string CanvasId,
    string Title,
    string? Subtitle = null,
    string? AccessibleDescription = null,
    TimeRangeToggleViewModel? TimeRange = null,
    ChartConfigViewModel? Chart = null);

public sealed record EmptyStateViewModel(
    string Title,
    string Description,
    string? ActionLabel = null,
    string? ActionUrl = null);

public sealed record ErrorStateViewModel(
    string Title,
    string Message,
    string? RetryLabel = null,
    string? RetryUrl = null);

public sealed record AsyncTableRegionViewModel(
    DataTableViewModel? Table,
    ErrorStateViewModel? Error = null,
    string? BadgeText = null,
    bool HasActiveFilters = false,
    string? ResetUrl = null);

public sealed record SkeletonViewModel(int Rows = 3, int Columns = 2);
