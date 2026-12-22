using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// <c>pointer-events</c> is inherited, and takes a few keywords and nothing else.
/// <para>
/// REGRESSION GUARD: the engine did not inherit it and knew no initial value for it. What is in an element with
/// <c>pointer-events: none</c> had no value, an <c>initial</c> was dropped, and a <c>bogus</c> won over a valid
/// declaration.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes.</remarks>
public sealed class CssStyleEnginePointerEventsTests
{
    private const string None = "pointer-events: none";

    /// <summary>
    /// What the element is in, from the outside in. A <c>!</c> marks what has the style that it is to inherit, and a
    /// <c>=</c> what is told to inherit. <c>#</c> goes into the shadow tree of the element before it, and <c>&lt;</c>
    /// back to the host, whose children are in the slots of that tree.
    /// </summary>
    private static readonly string[] Places =
    [
        "div!", "div! p", "div! p=",
        // In a component, and in one of its slots for want of anything else.
        "x-c! #", "x-c! # p", "x-c! # p=", "div! x-c #", "div! x-c # x-c #", "x-c! # slot", "x-c # slot!",
        // From the page in a slot, and in one that is in the slot of another component itself.
        "x-c! # slot <", "x-c # div! slot <", "x-c # slot! <", "x-c # slot! < p=", "x-c # x-c # slot! < slot <",
    ];

    [Theory]
    [InlineData("", "none")]
    [InlineData("pointer-events: initial", "auto")]
    [InlineData("pointer-events: bogus", "none")]
    // One that is dropped leaves what is declared before it.
    [InlineData("pointer-events: fill; pointer-events: bogus", "fill")]
    [InlineData("pointer-events: fill; pointer-events: none none !important", "fill")]
    [InlineData("pointer-events: fill; -webkit-pointer-events: none", "fill")]
    [InlineData("pointer-events: inherit", "none")]
    [InlineData("pointer-events: unset", "none")]
    [InlineData("pointer-events: revert", "none")]
    [InlineData("pointer-events: revert-layer", "none")]
    [InlineData("pointer-events: fill; pointer-events: var(--none)", "none")]
    [InlineData("pointer-events: fill; pointer-events: var(--none, bogus)", "none")]
    [InlineData("pointer-events: var(--none, initial)", "auto")]
    [InlineData("pointer-events: var(--none, bounding-box)", "bounding-box")]
    [InlineData("all: initial", "auto")]
    [InlineData("pointer-events: fill; all: unset", "none")]
    [InlineData("pointer-events: fill; all: inherit", "none")]
    public void It_Is_Inherited(string own, string expected)
    {
        foreach (var place in Places)
        {
            foreach (var isInline in new[] { true, false })
            {
                var (element, engine) = Build(place, None, own, isInline);
                Assert.Equal((place, expected), (place, engine.GetComputedStyle(element).GetPropertyValue("pointer-events")));
                Assert.Equal((place, expected), (place, engine.GetSparseComputedStyle(element).GetValueOrDefault("pointer-events")));
                Assert.Equal((place, expected), (place, ForHtmlBridge(engine, element)));

                // The renderer inherits what is not there.
                Assert.Equal((place, expected), (place, engine.GetCascadedStyle(element, includeInlineStyle: true).GetValueOrDefault("pointer-events", "none")));
            }
        }
    }

    /// <summary>
    /// With nothing declared further up a script gets the initial value. For HtmlBridge the property is absent then, and
    /// its hit test goes on with what the element is in, unless the element itself says <c>initial</c>.
    /// </summary>
    [Theory]
    [InlineData("", null)]
    [InlineData("pointer-events: bogus", null)]
    [InlineData("pointer-events: inherit", null)]
    [InlineData("pointer-events: unset", null)]
    [InlineData("pointer-events: revert", null)]
    [InlineData("pointer-events: revert-layer", null)]
    [InlineData("pointer-events: var(--none)", null)]
    [InlineData("pointer-events: fill; all: unset", null)]
    [InlineData("pointer-events: fill; all: inherit", null)]
    [InlineData("pointer-events: initial", "auto")]
    [InlineData("pointer-events: inherit; pointer-events: var(--none, initial)", "auto")]
    [InlineData("all: initial", "auto")]
    public void With_Nothing_To_Inherit_It_Is_Absent_For_HtmlBridge(string own, string? expected)
    {
        foreach (var isInline in new[] { true, false })
        {
            foreach (var place in Places)
            {
                var (element, engine) = Build(place, "", own, isInline);
                Assert.Equal((place, "auto"), (place, engine.GetComputedStyle(element).GetPropertyValue("pointer-events")));
                Assert.Equal((place, expected), (place, ForHtmlBridge(engine, element)));
            }

            // HtmlBridge has an engine for each tree, and does not tell it which tree that is. So the one for a shadow
            // tree does not see that the host has a value, which the element inherits.
            foreach (var place in new[] { "x-c! #", "x-c! # p", "x-c! # p=", "div! x-c # slot" })
            {
                var (element, engine) = Build(place, None, own, isInline, withTrees: false);
                Assert.Equal((place, expected), (place, ForHtmlBridge(engine, element)));
            }
        }
    }

    /// <summary>
    /// In SVG an attribute can set it too, and that wins over what is inherited. The engine does not read it, and
    /// HtmlBridge does where the property is absent. So the inherited value is not there for HtmlBridge, on the element
    /// and on what is in it.
    /// </summary>
    [Theory]
    [InlineData("", null)]
    [InlineData("pointer-events: bogus", null)]
    [InlineData("pointer-events: fill", "fill")]
    [InlineData("pointer-events: initial", "auto")]
    // Such a declaration wins over the attribute, but for the last one, which goes back to it.
    [InlineData("pointer-events: inherit", "none")]
    [InlineData("pointer-events: unset", "none")]
    [InlineData("pointer-events: revert", "none")]
    [InlineData("pointer-events: revert-layer", null)]
    public void What_An_Svg_Element_Inherits_Is_Absent_For_HtmlBridge(string own, string? expected)
    {
        var (group, engine) = Build("div", "", None, isInline: true, name: "g", ns: DomNamespaces.Svg);
        var shape = Add(group, "foreignObject", own, DomNamespaces.Svg);
        var inside = Add(shape, "b");

        Assert.Equal("none", ForHtmlBridge(engine, group));
        foreach (var element in new[] { shape, inside })
        {
            Assert.Equal(expected ?? "none", engine.GetComputedStyle(element).GetPropertyValue("pointer-events"));
            Assert.Equal(expected, ForHtmlBridge(engine, element));
        }
    }

    /// <summary>What HtmlBridge gets, or null where the property is absent.</summary>
    private static string? ForHtmlBridge(CssStyleEngine engine, DomElement element) =>
        engine.GetSparseComputedStyle(element, sparseInheritance: true).GetValueOrDefault("pointer-events");

    /// <summary>
    /// An element in one of the <see cref="Places"/> that has the declarations <paramref name="own"/>, in its
    /// <c>style</c> attribute or in a style sheet, and an engine with the sheets of all the trees.
    /// </summary>
    /// <param name="around">The style of what is marked with a <c>!</c>.</param>
    /// <param name="withTrees">Whether the engine is told which tree each sheet belongs to.</param>
    private static (DomElement Element, CssStyleEngine Engine) Build(
        string place, string around, string own, bool isInline, bool withTrees = true, string name = "b", string? ns = null)
    {
        var document = new DomDocument();
        var trees = new List<DomNode> { document };
        DomNode parent = Add(document, "html");
        foreach (var step in place.Split(' '))
        {
            if (step == "#")
                trees.Add(parent = ((DomElement)parent).AttachShadow(DomShadowRootMode.Open));
            else if (step == "<")
                parent = Assert.IsType<DomShadowRoot>(parent.GetRootNode()).Host!;
            else
                parent = Add(parent, step.TrimEnd('!', '='), step[^1] switch { '!' => around, '=' => "pointer-events: inherit", _ => "" });
        }

        var element = Add(parent, name, isInline ? own : "", ns);
        var engine = new CssStyleEngine();
        foreach (var tree in trees)
        {
            var sheet = new CssParser().ParseStyleSheet(isInline ? "" : $"{name} {{ {own} }}");
            if (withTrees)
                engine.AddStyleSheet(sheet, tree);
            else
                engine.AddStyleSheet(sheet);
        }

        return (element, engine);
    }

    private static DomElement Add(DomNode parent, string name, string style = "", string? ns = null)
    {
        var document = parent as DomDocument ?? parent.OwnerDocument!;
        var element = ns is null ? document.CreateElement(name) : document.CreateElementNS(ns, name);
        if (style.Length > 0)
            element.SetAttribute("style", style);
        parent.AppendChild(element);
        return element;
    }
}
