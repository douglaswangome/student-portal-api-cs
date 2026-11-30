using student_portal_api_cs.Services.BusinessCentral;

namespace student_portal_api_cs.Models;

/// <summary>Everything the student list page needs.</summary>
public sealed class StudentListViewModel
{
    public string? Query { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;

    public int Total { get; set; }
    public IReadOnlyList<StudentDto> Items { get; set; } = [];

    /// <summary>A gentle hint, for example "type at least 2 characters".</summary>
    public string? Hint { get; set; }

    /// <summary>Set when Business Central could not be reached. The page then shows this instead of a table.</summary>
    public string? ErrorMessage { get; set; }

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
    public int FirstShown => Total == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int LastShown => Math.Min(Page * PageSize, Total);
}

public sealed class StudentDetailsViewModel
{
    public required StudentDto Student { get; init; }

    /// <summary>True right after registering: the page then plays its small "registered" moment.</summary>
    public bool JustRegistered { get; init; }
}

/// <summary>Input for the pager partial (_Pager.cshtml).</summary>
public sealed record PagerModel(int Page, int TotalPages, string? Query, int PageSize);