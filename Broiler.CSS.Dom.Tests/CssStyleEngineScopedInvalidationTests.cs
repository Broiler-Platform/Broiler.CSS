using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// After a change of a <c>class</c> or a <c>style</c> the engine keeps the styles that it does not reach, and no other.
/// </summary>
public sealed class CssStyleEngineScopedInvalidationTests
{
    // Each sheet lets a change reach further than the element in some way of its own.
    [Theory]
    [InlineData(".a { color: red } .b { color: blue; font-size: 1.5em } .c { line-height: 2em; letter-spacing: 1em }")]
    [InlineData(".a .b { color: red } .a > .c { width: 1px } .b + .c { width: 2px } .a ~ .b { height: 3px } .c ~ * .a { height: 4px }")]
    [InlineData(":nth-child(2 of .a) { color: red } :nth-last-child(1 of .b) p { color: blue } :not(.c) > .a { width: 1px }")]
    [InlineData(".a { --x: 1px; --y: red } .b { --x: 2em } p { width: var(--x, 3px); color: var(--y, green) } .c { border: var(--x) solid var(--y) }")]
    [InlineData(".a { container-type: size; width: 100px; height: 50px } .b { container-type: inline-size; width: 300px } @container (width > 200px) { p { color: red } } @container (width < 200px) { .c { color: blue } }")]
    [InlineData(".a { --t: 1 } .b { --t: 2 } @container style(--t: 1) { p { color: red } } @container style(--t: 2) { p { color: blue } }")]
    [InlineData("@scope (.a) to (.c) { .b { color: red } :scope { width: 1px } } @scope (.b + .a) { p { height: 1px } }")]
    [InlineData(".a:has(.b) { color: red } p:has(+ .c) { width: 1px } .c { height: 1px }")]
    [InlineData("[style] { height: 1px } [style*=red] + p { width: 1px } [class~=a] p { opacity: .5 } [class^=b] ~ p { opacity: .2 }")]
    [InlineData("p:has([style*=red]) { width: 1px } .a { color: green }")]
    [InlineData(".a { color-scheme: dark } .b { color-scheme: light } p { color: light-dark(black, white); border: 1px solid }")]
    [InlineData(".a { writing-mode: vertical-rl } .b { direction: rtl } p { margin-inline-start: 1px; inline-size: 5px }")]
    [InlineData(".a::before { content: 'x'; color: red } .b p::before { content: 'y'; width: 2em } .c { font-size: 30px }")]
    [InlineData(".a { all: unset } .b { color: inherit; border: inherit } .c { border: 2px solid red; border-spacing: 3px }")]
    [InlineData("p { content: attr(class); width: 1rem } .a { font-size: larger } .b { font: 20px monospace } .c { font-family: serif }")]
    public void Every_Style_Is_That_Of_A_New_Engine_After_Each_Change(string css)
    {
        // A deep tree for what reaches up and down, and a wide one for the siblings.
        CompareAfterChanges(css, breadth: 4);
        CompareAfterChanges(css, breadth: 14);
    }

    private static void CompareAfterChanges(string css, int breadth)
    {
        var random = new Random(12345);
        var elements = NewTree(random, count: 20, breadth);
        var engine = EngineWith(css);
        
        // Mostly none, as with many of them one that comes or goes makes no difference to :has(.b).
        string[] classes = ["", "", "", "", "unnamed", "a", "b", "c", "a b", "a c"];
        string[] styles =
        [
            "", "color: red", "font-size: 2em", "--x: 7px", "--t: 1", "width: 150px; container-type: size; height: 9px",
            "direction: rtl", "color-scheme: dark", "border: 1em solid",
        ];

        for (var step = 0; step < 80; step++)
        {
            var element = elements[random.Next(elements.Count)];
            if (random.Next(2) == 0)
                element.SetAttribute("class", classes[random.Next(classes.Length)]);
            else
                element.SetAttribute("style", styles[random.Next(styles.Length)]);

            // Some of the time only a few are asked for, and what was kept from before is asked for later.
            var asked = random.Next(3) == 0 ? elements.Where(_ => random.Next(8) == 0) : elements;
            var fresh = EngineWith(css);
            foreach (var each in asked)
                Assert.Equal(Styles(fresh, each), Styles(engine, each));
        }
    }

    [Theory]
    [InlineData(".a { color: red }", "class", "a", true, true)]
    [InlineData(".a { color: red }", "style", "color: red", false, true)]
    [InlineData("[style] { color: red }", "style", "color: red", true, true)]
    [InlineData(".a + p { color: red }", "class", "a", true, true)]
    // It could be about anything around the element.
    [InlineData("p:has(.a) { color: red }", "class", "a", true, false)]
    [InlineData("p:has(.a) { color: red }", "style", "color: red", false, true)]
    [InlineData("p:has([style]) { color: red }", "style", "color: red", true, false)]
    // A form anywhere can have the controls that name its id.
    [InlineData("#a { color: red }", "id", "a", true, false)]
    public void Only_The_Styles_In_Reach_Are_Forgotten(
        string css, string attribute, string value, bool reachesSibling, bool keepsOthers)
    {
        var (parent, changed, inside, sibling, other) = NewFamily();
        var engine = EngineInUse(css, changed);
        DomElement[] all = [parent, changed, inside, sibling, other];
        var before = all.ToDictionary(each => each, each => engine.GetComputedStyle(each));

        changed.SetAttribute(attribute, value);

        Assert.False(IsKept(changed));
        Assert.False(IsKept(inside));
        Assert.Equal(!reachesSibling, IsKept(sibling));
        Assert.Equal(keepsOthers, IsKept(other));

        bool IsKept(DomElement each) => ReferenceEquals(before[each], engine.GetComputedStyle(each));
    }

    [Fact]
    public void An_Element_Further_Up_That_Has_The_Changed_One_Is_Restyled()
    {
        var (parent, changed, inside, _, _) = NewFamily();
        var engine = EngineInUse("p:has(.a) { width: 1px }", changed);
        Assert.Equal("auto", engine.GetComputedStyle(parent).GetPropertyValue("width"));

        inside.SetAttribute("class", "a");

        Assert.Equal("1px", engine.GetComputedStyle(parent).GetPropertyValue("width"));
    }

    // A host that keeps the styles it has been given, and drops those that it is told of.
    [Theory]
    [InlineData(".a { color: red } .b p { width: 1px } .a + p { height: 2px } :nth-child(2 of .b) { color: blue }")]
    [InlineData(".a:has(.b) { color: red } p { width: inherit } [style] p { height: 3px }")]
    public void What_A_Host_Keeps_Stays_Right_By_What_It_Is_Told(string css)
    {
        var random = new Random(54321);
        var elements = NewTree(random, count: 20, breadth: 6);
        var engine = EngineWith(css);
        var kept = new Dictionary<DomElement, string>();
        engine.StylesCleared += cleared =>
        {
            foreach (var element in cleared ?? [.. kept.Keys])
                kept.Remove(element);
        };
        string[] classes = ["", "", "", "a", "b", "a b"];
        string[] styles = ["", "color: green", "width: 5px"];
        var reused = 0;

        for (var step = 0; step < 150; step++)
        {
            var fresh = EngineWith(css);
            foreach (var element in elements)
            {
                if (kept.TryGetValue(element, out var style))
                    reused++;
                else
                    kept[element] = style = Text(engine.GetComputedStyle(element).AsMap());
                Assert.Equal(Text(fresh.GetComputedStyle(element).AsMap()), style);
            }

            var changed = elements[random.Next(elements.Count)];
            if (random.Next(2) == 0)
                changed.SetAttribute("class", classes[random.Next(classes.Length)]);
            else
                changed.SetAttribute("style", styles[random.Next(styles.Length)]);
        }

        Assert.True(reused > 500, $"Only {reused} styles were still there.");
    }

    [Theory]
    [InlineData("class", "a", "p p p")]
    [InlineData("style", "color: red", "p p")]
    [InlineData("id", "a", "all")]
    [InlineData("class", "unnamed", "nothing")]
    [InlineData("title", "a", "nothing")]
    public void A_Host_Is_Told_What_Has_Been_Cleared(string attribute, string value, string told)
    {
        var (parent, changed, inside, sibling, _) = NewFamily();
        parent.RemoveChild(sibling);
        var engine = EngineInUse(".a, #a { color: red }", changed);
        engine.GetComputedStyle(inside);
        var heard = "nothing";
        engine.StylesCleared += cleared =>
        {
            heard = cleared is null ? "all" : string.Join(' ', cleared.Select(element => element.LocalName));
            Assert.Equal("red", engine.GetComputedStyle(changed).GetPropertyValue("color"));
        };

        changed.SetAttribute(attribute, value);

        Assert.Equal(told, heard);
    }

    // Going through the elements in reach is paid for by the results that have been stored.
    [Fact]
    public void A_Change_That_Reaches_More_Than_Has_Been_Styled_Clears_Everything()
    {
        var (_, changed, _, _, other) = NewFamily();
        for (var i = 0; i < 200; i++)
            changed.AppendChild(changed.OwnerDocument!.CreateElement("p"));
        var engine = EngineInUse(".a { color: red }", changed);
        var before = engine.GetComputedStyle(other);

        changed.SetAttribute("class", "a");

        Assert.NotSame(before, engine.GetComputedStyle(other));
        Assert.Equal("red", engine.GetComputedStyle(changed).GetPropertyValue("color"));
    }

    [Fact]
    public void In_A_Page_With_Shadow_Trees_A_Change_Clears_Everything()
    {
        var (_, changed, _, _, other) = NewFamily();
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(".a { color: red }"), changed.OwnerDocument!);
        MeetAChange(engine, changed);
        var before = engine.GetComputedStyle(other);

        changed.SetAttribute("class", "a");

        Assert.NotSame(before, engine.GetComputedStyle(other));
    }

    private static string Styles(CssStyleEngine engine, DomElement element) => string.Join("\n",
        Text(engine.GetComputedStyle(element).AsMap()),
        engine.GetComputedStyle(element).GetPropertyValue("margin-inline-start"),
        engine.GetComputedStyle(element).GetPropertyValue("border-spacing"),
        Text(engine.GetComputedStyle(element, pseudoElement: "::before").AsMap()),
        Text(engine.GetCascadedStyle(element, includeInlineStyle: true)),
        Text(engine.GetCascadedStyle(element, "::before")),
        Text(engine.GetSparseComputedStyle(element, sparseInheritance: true)),
        Text(engine.GetCascadedDeclaredValues(element)));

    private static string Text(IEnumerable<KeyValuePair<string, string>> properties) =>
        string.Join("; ", properties.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => $"{entry.Key}: {entry.Value}"));

    private static List<DomElement> NewTree(Random random, int count, int breadth)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        List<DomElement> elements = [html];
        while (elements.Count < count)
        {
            var element = document.CreateElement("p");
            elements[random.Next(Math.Max(0, elements.Count - breadth), elements.Count)].AppendChild(element);
            elements.Add(element);
        }

        return elements;
    }

    private static (DomElement Parent, DomElement Changed, DomElement Inside, DomElement Sibling, DomElement Other) NewFamily()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var parent = Append(html);
        var changed = Append(parent);
        return (parent, changed, Append(changed), Append(parent), Append(html));

        DomElement Append(DomElement to)
        {
            var element = document.CreateElement("p");
            to.AppendChild(element);
            return element;
        }
    }

    private static CssStyleEngine EngineInUse(string css, DomElement element)
    {
        var engine = EngineWith(css);
        MeetAChange(engine, element);
        return engine;
    }

    // The first change since the sheets were registered clears everything unasked.
    private static void MeetAChange(CssStyleEngine engine, DomElement element)
    {
        engine.GetComputedStyle(element);
        element.SetAttribute("data-first", "1");
    }

    private static CssStyleEngine EngineWith(string css)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(css));
        return engine;
    }
}
