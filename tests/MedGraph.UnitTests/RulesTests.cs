using MedGraph.Modules.References.Application;
using MedGraph.Shared;

namespace MedGraph.UnitTests;

public class TextTests
{
    [Theory]
    [InlineData("  Hello   WORLD ", "hello world")]
    [InlineData("Đặc biệt", "dac biet")]
    [InlineData("naïve café", "naive cafe")]
    [InlineData(null, "")]
    public void Normalize_folds_case_marks_and_spacing(string? input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Normalize(input));

    [Theory]
    [InlineData("Hello, World!", "hello-world")]
    [InlineData("--A / B--", "a-b")]
    public void Slugify_produces_url_safe_text(string input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Slugify(input));

    [Fact]
    public void Slugify_never_returns_an_empty_slug() => Assert.StartsWith("item-", TextNormalizer.Slugify("???"));
}

public class IsbnTests
{
    // Check-digit arithmetic only; these strings do not describe any particular book.
    [Theory]
    [InlineData("0000000000", true)]
    [InlineData("978-0-00-000000-2", true)]
    [InlineData("9780000000003", false)]
    [InlineData("0000000001", false)]
    [InlineData("123", false)]
    public void Check_digit_is_verified(string isbn, bool valid) =>
        Assert.Equal(valid, ReferenceRequestValidator.BeAnIsbn(isbn));
}

public class PagingTests
{
    [Fact]
    public void Sort_is_allow_listed()
    {
        Assert.Equal(("name", true), new PageQuery { Sort = "-NAME" }.ParseSort("order", "order", "name"));
        Assert.Equal(("order", false), new PageQuery().ParseSort("order", "order"));
        Assert.Throws<AppException>(() => new PageQuery { Sort = "password" }.ParseSort("order", "order"));
    }
}
