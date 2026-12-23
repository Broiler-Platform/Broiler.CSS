using System.Runtime.CompilerServices;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>What a change to a document does to an engine that has styled it.</summary>
public sealed class CssStyleEngineInvalidationTests
{
    // A renderer builds an engine for each render tree of a document that changes, and drops it.
    [Fact]
    public void A_Document_Does_Not_Keep_Its_Engines_Alive()
    {
        var element = NewElement("div");
        var dropped = StyleOnce(element);

        Collect();

        Assert.False(dropped.TryGetTarget(out _));
        element.SetAttribute("class", "a");
        Assert.Equal("red", EngineWith(".a { color: red; }").GetComputedStyle(element).GetPropertyValue("color"));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<CssStyleEngine> StyleOnce(DomElement element)
        {
            var engine = EngineWith(".a { color: red; }");
            engine.GetComputedStyle(element);
            return new WeakReference<CssStyleEngine>(engine);
        }
    }

    [Fact]
    public void An_Engine_In_Use_Still_Hears_Of_Changes_After_A_Collection()
    {
        var element = NewElement("div");
        var engine = EngineWith("div { color: blue; } .a { color: red; }");
        Assert.Equal("blue", engine.GetComputedStyle(element).GetPropertyValue("color"));

        Collect();
        element.SetAttribute("class", "a");

        Assert.Equal("red", engine.GetComputedStyle(element).GetPropertyValue("color"));
    }

    // Everything a style can depend on. What the rules name is CascadeInvalidationSet's, and tested there.
    [Theory]
    [InlineData(".a { color: red; }", "div", "", "class=b a")]
    [InlineData(".a { color: red; }", "div", "class=a b", "class=b")]
    [InlineData("#a { color: red; }", "div", "id=a", "id=b")]
    [InlineData("[data-a] { color: red; }", "div", "", "data-a=")]
    [InlineData("a:link { color: red; }", "a", "", "href=#")]
    // The inline style, also where it reads another attribute.
    [InlineData("", "div", "", "style=color: red")]
    [InlineData("", "div", "style=width: attr(data-w type(<length>), 1px)", "data-w=5px")]
    // An attr() no text spells out: the custom property gives its name.
    [InlineData("div { --f: attr; width: var(--f)(data-w type(<length>), 1px); }", "div", "", "data-w=5px")]
    // The direction, which says where a line starts.
    [InlineData("div { margin-inline-start: 1px; }", "div", "", "dir=rtl")]
    // The font size and the colors that the renderer has from an attribute, and not from the cascade.
    [InlineData("font { line-height: 1.5em; }", "font", "", "size=5")]
    [InlineData("html { color: red; } div { border: 1px solid; }", "div", "", "color=blue")]
    [InlineData("div { color: red; border-style: solid; }", "div", "", "bordercolor=blue")]
    // What a form control is sized by.
    [InlineData("", "input", "type=text", "type=checkbox")]
    [InlineData("", "input", "type=submit", "value=a\nb")]
    [InlineData("", "select", "", "multiple=")]
    [InlineData("", "select", "", "size=4")]
    [InlineData("", "button", "text:a", "text:a\nb")]
    [InlineData("", "button", "text:a", "data:a\nb")]
    // An attribute in a namespace, whatever its prefix.
    [InlineData("div:lang(de) { color: red; }", "div", "", "{http://www.w3.org/XML/1998/namespace}x:lang=de")]
    // Text: whether there is any, its direction, and the value it is.
    [InlineData("div:empty { color: red; }", "div", "", "text:a")]
    [InlineData("div:empty { color: red; }", "div", "", "+text:a")]
    [InlineData("div:empty { color: red; }", "div", "text:a", "text:")]
    [InlineData("div:empty { color: red; }", "div", "text:a", "data:")]
    [InlineData("div:empty { color: red; }", "div", "+text:", "data:a")]
    [InlineData("div:dir(rtl) { color: red; }", "div", "dir=auto", "text:\u05D0")]
    [InlineData("textarea:placeholder-shown { color: red; }", "textarea", "placeholder=a", "text:b")]
    // An element, which can change what a selector matches anywhere.
    [InlineData("div:has(i) { color: red; }", "div", "", "+i")]
    [InlineData("html:has(i) body { color: red; }", "div", "", "+i")]
    // The root of an @scope and its limit, which no rule in it names.
    [InlineData("@scope (.a) { color: red; }", "div", "", "class=a")]
    [InlineData("@scope (.a) { :scope { color: red; } }", "div", "class=a", "class=b")]
    [InlineData("@scope (body) to ([data-a]) { div { color: red; } }", "div", "", "data-a=")]
    [InlineData("@scope (body) to (> .a) { div { color: red; } }", "div", "class=a", "class=")]
    [InlineData("div { @scope (&:empty) { color: red; } }", "div", "", "text:a")]
    public void A_Change_A_Style_Depends_On_Is_Followed(string css, string name, string before, string change)
    {
        var element = NewElement(name);
        if (before.Length > 0)
            Change(element, before);
        var engine = EngineInUse(css, element);
        var old = Styles(engine, element);

        Change(element, change);

        var expected = Styles(EngineWith(css), element);
        Assert.NotEqual(expected, old);
        Assert.Equal(expected, Styles(engine, element));
    }

    [Theory]
    [InlineData("aria-expanded=true")]
    [InlineData("data-state=open")]
    [InlineData("class=js-ready")]
    [InlineData("id=section-2")]
    [InlineData("value=5")]
    [InlineData("type=a")]
    [InlineData("text:b")]
    [InlineData("data:b")]
    [InlineData("+text:b")]
    public void A_Change_No_Style_Depends_On_Leaves_The_Cached_Styles(string change)
    {
        var element = NewElement("div");
        Change(element, "text:a");
        Change(element, "class=b");
        var engine = EngineInUse(
            "div { color: blue; } .a, #a, [data-a], div:empty, div:not([class]), [class*=a-] { color: red; }", element);
        var computed = engine.GetComputedStyle(element);
        var cascaded = engine.GetCascadedStyle(element);

        Change(element, change);

        Assert.Same(computed, engine.GetComputedStyle(element));
        Assert.Same(cascaded, engine.GetCascadedStyle(element));
    }

    // The option's text is its value where it has no value attribute, and so the select's.
    [Fact]
    public void The_Text_Of_An_Option_Is_Followed()
    {
        var select = NewElement("select");
        select.SetAttribute("required", "");
        var option = select.OwnerDocument.CreateElement("option");
        option.SetAttribute("selected", "");
        select.AppendChild(option);
        var engine = EngineInUse("select:invalid { color: red; }", select);
        Assert.Equal("red", engine.GetComputedStyle(select).GetPropertyValue("color"));

        Change(option, "text:a");

        Assert.NotEqual("red", engine.GetComputedStyle(select).GetPropertyValue("color"));
    }

    // Which changes matter is asked of the sheets there are now.
    [Fact]
    public void A_Sheet_Added_Later_Decides_As_Well()
    {
        var element = NewElement("div");
        var engine = EngineInUse(".a { color: red; }", element);
        Change(element, "data-b=1");

        engine.AddStyleSheet(new CssParser().ParseStyleSheet("[data-b='2'] { color: green; }"));
        engine.GetComputedStyle(element);
        Change(element, "data-c=1");
        engine.GetComputedStyle(element);
        Change(element, "data-b=2");

        Assert.Equal("green", engine.GetComputedStyle(element).GetPropertyValue("color"));
    }

    /// <summary>
    /// An engine that has styled <paramref name="element"/> and has met a change since its sheet was
    /// registered: it clears its styles for the first one without asking what that was.
    /// </summary>
    private static CssStyleEngine EngineInUse(string css, DomElement element)
    {
        var engine = EngineWith(css);
        engine.GetComputedStyle(element);
        Change(element, "data-first=change");
        Styles(engine, element);
        return engine;
    }

    private static string Styles(CssStyleEngine engine, DomElement element) => string.Join("; ",
        engine.GetComputedStyle(element).Properties.Concat(engine.GetComputedStyle(element.ParentElement!).Properties)
            .Concat(engine.GetCascadedStyle(element, includeInlineStyle: true)).Select(static entry => $"{entry.Key}: {entry.Value}"));

    /// <summary>
    /// <c>name=value</c> or <c>{namespace}name=value</c> sets an attribute, <c>text:</c> the element's
    /// text and <c>data:</c> that of its text node; <c>+text:</c> adds a text node and <c>+i</c> an element.
    /// </summary>
    private static void Change(DomElement element, string change)
    {
        if (change.StartsWith("text:"))
            element.TextContent = change["text:".Length..];
        else if (change.StartsWith("data:"))
            element.ChildNodes.OfType<DomText>().First().Data = change["data:".Length..];
        else if (change.StartsWith("+text:"))
            element.AppendChild(element.OwnerDocument.CreateTextNode(change["+text:".Length..]));
        else if (change.StartsWith('+'))
            element.AppendChild(element.OwnerDocument.CreateElement(change[1..]));
        else if (change.StartsWith('{') && change.IndexOf('}') is var end && change.IndexOf('=', end) is var equals)
            element.SetAttributeNS(change[1..end], change[(end + 1)..equals], change[(equals + 1)..]);
        else
            element.SetAttribute(change[..change.IndexOf('=')], change[(change.IndexOf('=') + 1)..]);
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static CssStyleEngine EngineWith(string css)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }

    /// <summary>An element in the body of a new document.</summary>
    private static DomElement NewElement(string name)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        var element = document.CreateElement(name);
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(element);
        return element;
    }
}
