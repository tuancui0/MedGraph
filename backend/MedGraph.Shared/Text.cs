using System.Globalization;
using System.Text;

namespace MedGraph.Shared;

public static class TextNormalizer
{
    /// <summary>Lower-cases, removes diacritics and collapses whitespace. Used for matching and search.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { pendingSpace = builder.Length > 0; continue; }
            if (pendingSpace) { builder.Append(' '); pendingSpace = false; }
            // 'đ' has no decomposition, so map it explicitly.
            var lower = char.ToLowerInvariant(c);
            builder.Append(lower == 'đ' ? 'd' : lower);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>URL-safe identifier made of a-z, 0-9 and single hyphens.</summary>
    public static string Slugify(string value, int maxLength = 120)
    {
        var builder = new StringBuilder();
        foreach (var c in Normalize(value))
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }
        var slug = builder.ToString().Trim('-');
        if (slug.Length > maxLength) slug = slug[..maxLength].TrimEnd('-');
        return slug.Length > 0 ? slug : "item-" + Guid.CreateVersion7().ToString("N")[^8..];
    }
}
