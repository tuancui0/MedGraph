using System.ComponentModel.DataAnnotations;

namespace MedGraph.Shared;

public class PageQuery
{
    public const int MaxPageSize = 100;

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; set; } = 20;

    /// <summary>Allow-listed field name; prefix with '-' for descending order.</summary>
    [StringLength(40)]
    public string? Sort { get; set; }

    [StringLength(200)]
    public string? Q { get; set; }

    public int Skip => (Page - 1) * PageSize;

    public (string Field, bool Descending) ParseSort(string fallback, params string[] allowed)
    {
        var raw = string.IsNullOrWhiteSpace(Sort) ? fallback : Sort.Trim();
        var descending = raw.StartsWith('-');
        var field = descending ? raw[1..] : raw;
        var match = allowed.FirstOrDefault(a => a.Equals(field, StringComparison.OrdinalIgnoreCase));
        return match is null
            ? throw AppException.Invalid("sort", $"Sort must be one of: {string.Join(", ", allowed)}.")
            : (match, descending);
    }
}

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}
