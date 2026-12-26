namespace Broiler.CSS.Dom.Tests;

public sealed class CssInlineDeclarationCacheTests
{
    [Fact]
    public void Text_Is_Admitted_On_A_Second_Encounter()
    {
        var cache = new CssInlineDeclarationCache();
        var text = "color: red; margin: 3px";

        var first = cache.GetOrCheck(text);
        var second = cache.GetOrCheck(new string(text.AsSpan()));
        var third = cache.GetOrCheck(new string(text.AsSpan()));

        Assert.NotSame(first, second);
        Assert.Same(second, third);
    }

    [Fact]
    public void Recent_Hits_Use_Exact_Text_And_Still_Find_Previously_Admitted_Styles()
    {
        var cache = new CssInlineDeclarationCache();
        const string upper = "--name: RED";
        const string lower = "--name: red";
        cache.GetOrCheck(upper);
        var admittedUpper = cache.GetOrCheck(upper);
        var firstLower = cache.GetOrCheck(lower);
        var admittedLower = cache.GetOrCheck(lower);

        Assert.Equal("red", Assert.Single(admittedLower).Value);
        Assert.NotSame(firstLower, admittedLower);
        Assert.Same(admittedLower, cache.GetOrCheck(new string(lower.AsSpan())));
        Assert.Same(admittedUpper, cache.GetOrCheck(new string(upper.AsSpan())));
        Assert.Same(admittedLower, cache.GetOrCheck(lower));
    }

    [Fact]
    public void A_Stream_Of_Unique_Styles_Does_Not_Evict_A_Repeated_Style()
    {
        var cache = new CssInlineDeclarationCache();
        const string repeated = "color: red";
        cache.GetOrCheck(repeated);
        var admitted = cache.GetOrCheck(repeated);

        for (var i = 0; i < 5000; i++)
            cache.GetOrCheck($"width: {i}px");

        Assert.Same(admitted, cache.GetOrCheck(repeated));
    }

    [Fact]
    public void Admission_And_Validation_Are_Separate_For_Each_Document_Mode()
    {
        var cache = new CssInlineDeclarationCache();
        const string text = "width: 12";
        var previousMode = CssDocumentMode.QuirksMode;
        try
        {
            CssDocumentMode.QuirksMode = false;
            var firstStandard = cache.GetOrCheck(text);
            var secondStandard = cache.GetOrCheck(text);
            Assert.NotSame(firstStandard, secondStandard);
            Assert.False(Assert.Single(secondStandard).IsValid);

            CssDocumentMode.QuirksMode = true;
            var firstQuirks = cache.GetOrCheck(text);
            var secondQuirks = cache.GetOrCheck(text);
            Assert.NotSame(firstQuirks, secondQuirks);
            Assert.True(Assert.Single(secondQuirks).IsValid);
            Assert.Same(secondQuirks, cache.GetOrCheck(text));

            CssDocumentMode.QuirksMode = false;
            Assert.Same(secondStandard, cache.GetOrCheck(text));
        }
        finally
        {
            CssDocumentMode.QuirksMode = previousMode;
        }
    }
}
