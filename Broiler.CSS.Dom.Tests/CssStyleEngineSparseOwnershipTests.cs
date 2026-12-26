using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <see cref="CssStyleEngine.GetSparseComputedStyle"/> documents its result as a fresh,
/// caller-owned map. With <c>sparseInheritance</c> it returned the engine's cached sparse map
/// itself — the map descendants inherit from — so a caller editing the map it had been told it
/// owned changed every later answer for that element and for everything below it. A null element
/// returned one static empty map shared by every null query.
/// </summary>
public sealed class CssStyleEngineSparseOwnershipTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetSparseComputedStyle_Returns_A_Fresh_Caller_Owned_Map(bool sparseInheritance)
    {
        var (engine, parent, child) = Build();

        var first = engine.GetSparseComputedStyle(parent, sparseInheritance: sparseInheritance);
        var second = engine.GetSparseComputedStyle(parent, sparseInheritance: sparseInheritance);
        Assert.NotSame(first, second);
        Assert.Equal("purple", first["COLOR"]);
        Assert.Equal("4px", first["--SIZE"]);
        Assert.Equal("", first["--invalid"]);

        var owned = Assert.IsAssignableFrom<IDictionary<string, string>>(first);
        owned["color"] = "tampered";
        owned.Remove("margin-left");
        owned["--size"] = "99px";
        owned.Remove("--invalid");

        var again = engine.GetSparseComputedStyle(parent, sparseInheritance: sparseInheritance);
        Assert.Equal("purple", again["color"]);
        Assert.Equal("3px", again["margin-left"]);
        Assert.Equal("4px", again["--size"]);
        Assert.Equal("", again["--invalid"]);
        var childSparse = engine.GetSparseComputedStyle(child, sparseInheritance: sparseInheritance);
        Assert.Equal("purple", childSparse["color"]);
        Assert.Equal("4px", childSparse["--size"]);

        var childComputed = engine.GetComputedStyle(child);
        Assert.Equal("4px", childComputed.GetPropertyValue("--size"));
        var custom = childComputed.Properties.Where(property => property.Key.StartsWith("--", StringComparison.Ordinal))
            .ToDictionary();
        Assert.Equal("4px", custom["--size"]);
        Assert.Equal("", custom["--invalid"]);
    }

    [Fact]
    public void GetSparseComputedStyle_For_A_Null_Element_Returns_A_Fresh_Empty_Map()
    {
        var engine = new CssStyleEngine();

        var owned = Assert.IsAssignableFrom<IDictionary<string, string>>(engine.GetSparseComputedStyle(null!));
        owned["color"] = "red";

        Assert.Empty(engine.GetSparseComputedStyle(null!));
        Assert.Empty(engine.GetCascadedStyle(null!));
    }

    [Fact]
    public void Inherited_Custom_Properties_With_Attr_Are_Resolved_On_Each_Element()
    {
        var (engine, parent, child) = Build();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(".p { --length: attr(data-w type(<length>), 1px); }"));
        parent.SetAttribute("data-w", "2px");
        child.SetAttribute("data-w", "3px");

        Assert.Equal("2px", engine.GetComputedStyle(parent).GetPropertyValue("--length"));
        Assert.Equal("3px", engine.GetComputedStyle(child).GetPropertyValue("--length"));
        Assert.Equal("3px", engine.GetSparseComputedStyle(child, sparseInheritance: true)["--length"]);

        child.SetAttribute("data-w", "5px");
        Assert.Equal("5px", engine.GetComputedStyle(child).GetPropertyValue("--length"));
    }

    private static (CssStyleEngine Engine, DomElement Parent, DomElement Child) Build()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        var parent = document.CreateElement("div");
        parent.ClassName = "p";
        var child = document.CreateElement("span");
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(parent);
        parent.AppendChild(child);

        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(".p { color: purple; margin-left: 3px; --size: 4px; --invalid: initial }"));
        return (engine, parent, child);
    }
}
