using System.Text.RegularExpressions;
using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// The pseudo-classes for what a control, a media element or an editable area is like: <c>:indeterminate</c>,
/// <c>:default</c>, <c>:read-only</c>, <c>:in-range</c>, <c>:fullscreen</c> and their kind (HTML §4.16.3).
/// <para>
/// All of them used to be guessed to match every element. Bootstrap fills a checkbox that is
/// <c>:indeterminate</c>, so every unticked one was solid blue with a dash in it.
/// </para>
/// <para>Every expectation is Chromium's, asked with the same markup.</para>
/// </summary>
public sealed partial class CssSelectorMatcherFormStateTests
{
    [GeneratedRegex("""<(?<end>/)?(?<tag>[\w-]+)(?<attributes>(?:\s+[\w-]+(?:=(?:"[^"]*"|[^\s">]*))?)*)\s*>""")]
    private static partial Regex Tag();

    [GeneratedRegex("""(?<name>[\w-]+)(?:=(?:"(?<value>[^"]*)"|(?<value>[^\s">]*)))?""")]
    private static partial Regex Attribute();

    /// <summary>The elements of <paramref name="markup"/>, which closes each but an input and an img.</summary>
    private static List<DomElement> Read(string markup)
    {
        const string svg = "http://www.w3.org/2000/svg";
        var document = new DomDocument();
        var body = document.CreateElement("body");
        document.AppendChild(body);
        var elements = new List<DomElement>();
        var parent = body;
        foreach (Match tag in Tag().Matches(markup))
        {
            if (tag.Groups["end"].Success)
            {
                parent = parent.ParentElement!;
                continue;
            }

            var name = tag.Groups["tag"].Value;
            var element = name == "svg" || (parent.NamespaceUri == svg && parent.LocalName != "foreignObject")
                ? document.CreateElementNS(svg, name)
                : document.CreateElement(name);
            foreach (Match attribute in Attribute().Matches(tag.Groups["attributes"].Value))
                element.SetAttribute(attribute.Groups["name"].Value, attribute.Groups["value"].Value);
            parent.AppendChild(element);
            elements.Add(element);
            if (name is not ("input" or "img"))
                parent = element;
        }

        return elements;
    }

    /// <summary>The ids of the elements of <paramref name="markup"/> that match, in document order.</summary>
    private static string Matched(string selector, string markup, ICssSelectorStateProvider? states = null)
    {
        var matcher = new CssSelectorMatcher(states);
        return string.Join(' ', Read(markup).Where(element => element.HasAttribute("id") && matcher.Matches(element, selector)).Select(element => element.Id));
    }

    /// <summary>
    /// A radio button is indeterminate while none of its group is checked: those with its name, in the same
    /// form, or all in none. For a checkbox only a script says so.
    /// </summary>
    [Theory]
    [InlineData("a b", "<input type=radio id=a name=x><input type=radio id=b name=x>")]
    [InlineData("", "<input type=radio id=a name=x><input type=radio id=b name=x checked>")]
    [InlineData("", "<input type=radio id=a name=x><input type=radio id=b name=x checked disabled>")]
    [InlineData("", "<div><input type=radio id=a name=x></div><p><input type=RADIO id=b name=x checked></p>")]
    [InlineData("a", "<input type=radio id=a name=x><input type=radio id=b name=X checked>")]
    [InlineData("a", "<input type=radio id=a name=x><input type=checkbox id=b name=x checked>")]
    [InlineData("a", "<input type=radio id=a><input type=radio id=b checked>")]
    [InlineData("a", "<input type=radio id=a name><input type=radio id=b name checked>")]
    [InlineData("a", "<form><input type=radio id=a name=x></form><input type=radio id=b name=x checked>")]
    [InlineData("", "<form id=f><input type=radio id=a name=x></form><input type=radio id=b name=x checked form=f>")]
    [InlineData("c", "<form id=f></form><form id=g><input type=radio id=a name=x form=f><input type=radio id=c name=x></form><input type=radio id=b name=x checked form=f>")]
    [InlineData("a", "<form><input type=radio id=a name=x form=none><input type=radio id=b name=x checked></form>")]
    [InlineData("a", "<form><input type=radio id=a name=x form><input type=radio id=b name=x checked></form>")]
    [InlineData("", "<input type=radio id=a name=x form=none><input type=radio id=b name=x checked>")]
    [InlineData("", "<div id=f></div><input type=radio id=a name=x form=f><input type=radio id=b name=x checked>")]
    [InlineData("", "<input type=checkbox id=a><input type=checkbox id=b checked><input id=c><p id=d></p>")]
    [InlineData("a c", "<progress id=a></progress><progress id=b value></progress><progress id=c max=3></progress>")]
    public void Indeterminate(string expected, string markup) => Assert.Equal(expected, Matched(":indeterminate", markup));

    /// <summary>
    /// What a form starts with: its first submit button, disabled or not and wherever it is, and what the
    /// markup checks or selects.
    /// </summary>
    [Theory]
    [InlineData("a", "<form><button id=a></button><button id=b></button></form>")]
    [InlineData("a", "<form><button id=a disabled></button><button id=b></button></form>")]
    [InlineData("a", "<form><div><p><button id=a></button></p></div><button id=b></button></form>")]
    [InlineData("b", "<form><button type=button id=a></button><input type=submit id=b></form>")]
    [InlineData("b", "<form><button type=RESET id=a></button><button type=SUBMIT id=b></button></form>")]
    [InlineData("a", "<form><input type=image id=a><button id=b></button></form>")]
    [InlineData("a", "<form><button type=bogus id=a></button></form>")]
    [InlineData("a", "<form><button type id=a></button></form>")]
    [InlineData("b", "<form><button id=a commandfor=x command=show-popover></button><button id=b></button></form>")]
    [InlineData("a", "<form><button id=a type=submit commandfor=x command=show-popover></button><button id=b></button></form>")]
    [InlineData("a", "<form><button id=a popovertarget=x></button><button id=b></button></form>")]
    [InlineData("a", "<form id=f><button id=a></button></form><button id=b form=f></button>")]
    [InlineData("b", "<button id=b form=f></button><form id=f><button id=a></button></form>")]
    [InlineData("a b", "<form id=f></form><form id=g><button id=a form=f></button><button id=b></button></form>")]
    [InlineData("b", "<form><button id=a form=none></button><button id=b></button></form>")]
    [InlineData("b", "<form id=f><input type=submit id=a form><button id=b></button></form>")]
    [InlineData("", "<button id=a></button><input type=submit id=b>")]
    [InlineData("a c", "<input type=checkbox id=a checked><input type=checkbox id=b><input type=radio id=c checked><input type=text checked id=d>")]
    [InlineData("a", "<select id=s><option id=a selected></option><option id=b></option></select>")]
    public void Default(string expected, string markup) => Assert.Equal(expected, Matched(":default", markup));

    [Theory]
    [InlineData("", true)]
    [InlineData("type=text", true)]
    [InlineData("type=TEL", true)]
    [InlineData("type=password", true)]
    [InlineData("type=number", true)]
    [InlineData("type=datetime-local", true)]
    [InlineData("type=bogus", true)]
    [InlineData("readonly", false)]
    [InlineData("readonly=false", false)]
    [InlineData("disabled", false)]
    [InlineData("type=checkbox", false)]
    [InlineData("type=radio", false)]
    [InlineData("type=range", false)]
    [InlineData("type=color", false)]
    [InlineData("type=file", false)]
    [InlineData("type=hidden", false)]
    [InlineData("type=SUBMIT", false)]
    [InlineData("type=image", false)]
    [InlineData("type=reset", false)]
    [InlineData("type=button", false)]
    public void An_Input_Is_Read_Write_Or_Read_Only(string attributes, bool isReadWrite)
    {
        Assert.Equal(isReadWrite ? "a" : "", Matched(":read-write", $"<input id=a {attributes}>"));
        Assert.Equal(isReadWrite ? "" : "a", Matched(":read-only", $"<input id=a {attributes}>"));
    }

    /// <summary>Whatever the user can edit is read-write. An element of SVG or MathML is neither.</summary>
    [Theory]
    [InlineData("a", "b c d", "<textarea id=a></textarea><textarea id=b readonly></textarea><textarea id=c disabled></textarea><p id=d></p>")]
    [InlineData("b", "a c", "<fieldset id=a disabled><legend><input id=b></legend><input id=c></fieldset>")]
    [InlineData("a b", "", "<div id=a contenteditable><p id=b></p></div>")]
    [InlineData("a b", "", "<div id=a contenteditable=TRUE><p id=b></p></div>")]
    [InlineData("a b", "", "<div id=a contenteditable=plaintext-only><p id=b></p></div>")]
    [InlineData("a", "b c", "<div id=a contenteditable><div id=b contenteditable=false><p id=c></p></div></div>")]
    [InlineData("a b c", "", "<div id=a contenteditable><div id=b contenteditable=bogus><p id=c></p></div></div>")]
    [InlineData("", "a b", "<div id=a contenteditable=bogus><p id=b></p></div>")]
    [InlineData("a b e", "c d f", "<div id=a contenteditable><button id=b></button><input id=c readonly><input id=d type=checkbox><input id=e><textarea id=f disabled></textarea></div>")]
    [InlineData("a", "d", "<div id=a contenteditable><svg id=b><foreignObject id=c><p id=d></p></foreignObject></svg></div>")]
    [InlineData("", "", "<svg id=a contenteditable></svg>")]
    public void Read_Write_And_Read_Only(string readWrite, string readOnly, string markup)
    {
        Assert.Equal(readWrite, Matched(":read-write", markup));
        Assert.Equal(readOnly, Matched(":read-only", markup));
    }

    /// <summary>
    /// A field is in range or out of it only if it has limits, or no value. What is out of range is invalid.
    /// </summary>
    [Theory]
    [InlineData("in", "type=number value=5 min=1 max=9")]
    [InlineData("out", "type=number value=0 min=1")]
    [InlineData("out", "type=number value=10 max=9")]
    [InlineData("out", "type=NUMBER value=1e2 max=9")]
    [InlineData("out", "type=number value=.5 min=1")]
    [InlineData("out", "type=number value=5 min=9 max=1")]
    [InlineData("in", "type=number value=-0 min=0")]
    [InlineData("-", "type=number value=5")]
    [InlineData("-", "type=number value=5 min=abc")]
    [InlineData("-", "type=number value=5 min=+6")]
    [InlineData("-", "type=number value=5 min=6.")]
    [InlineData("-", "type=number value=5 min=\" 6\"")]
    [InlineData("in", "type=number")]
    [InlineData("in", "type=number value=abc min=1")]
    [InlineData("in", "type=number value=1e999 max=5")]
    [InlineData("in", "type=range value=9 max=5")]
    [InlineData("in", "type=range")]
    [InlineData("out", "type=date value=2026-01-05 min=2026-01-06")]
    [InlineData("in", "type=date value=2026-01-05 min=2026-01-05")]
    [InlineData("in", "type=date value=2026-1-5 min=2026-01-06")]
    [InlineData("in", "type=date value=2026-02-30 min=2026-03-01")]
    [InlineData("-", "type=date value=2026-01-05 min=x")]
    [InlineData("out", "type=month value=2026-01 max=2025-12")]
    [InlineData("in", "type=month value=2026-13 min=2027-01")]
    [InlineData("out", "type=week value=2026-W53 max=2026-W10")]
    [InlineData("out", "type=week value=2027-W01 max=2026-W53")]
    [InlineData("in", "type=week value=2025-W53 max=2025-W10")]
    [InlineData("in", "type=week value=2026-w01 min=2026-W02")]
    [InlineData("in", "type=week value=0000-W01 min=2026-W02")]
    [InlineData("out", "type=time value=10:00 min=11:00")]
    [InlineData("out", "type=time value=10:00:00.5 min=10:00:00.6")]
    [InlineData("in", "type=time value=24:00 min=1:00")]
    [InlineData("in", "type=time value=23:00 min=22:00 max=02:00")]
    [InlineData("in", "type=time value=01:00 min=22:00 max=02:00")]
    [InlineData("out", "type=time value=12:00 min=22:00 max=02:00")]
    [InlineData("out", "type=datetime-local value=2026-01-05T10:00 min=2026-01-05T11:00")]
    [InlineData("out", "type=datetime-local value=\"2026-01-05 10:00\" min=2026-01-05T11:00")]
    [InlineData("in", "type=datetime-local value=2026-01-05t10:00 min=2026-01-05T11:00")]
    [InlineData("-", "type=text value=5 min=9")]
    [InlineData("-", "value=5 min=9")]
    [InlineData("- barred", "type=number value=5 min=6 readonly")]
    [InlineData("- barred", "type=number value=5 min=6 disabled")]
    public void In_And_Out_Of_Range(string expected, string attributes)
    {
        var markup = $"<input id=a {attributes}>";
        Assert.Equal(expected == "in" ? "a" : "", Matched(":in-range", markup));
        Assert.Equal(expected == "out" ? "a" : "", Matched(":out-of-range", markup));
        Assert.Equal(expected == "out" ? "a" : "", Matched(":invalid", markup));
        Assert.Equal(expected is "in" or "-" ? "a" : "", Matched(":valid", markup));
    }

    /// <summary>A type that HTML does not know is <c>text</c>, and any other but <c>number</c> has no placeholder.</summary>
    [Theory]
    [InlineData("a", "", "bogus", "datetime", "Text", "search", "url", "tel", "email", "password", "number")]
    [InlineData("", "hidden", "date", "month", "week", "time", "DateTime-Local", "range", "color", "checkbox", "radio", "file", "submit", "image", "reset", "button")]
    public void A_Text_Field_Shows_A_Placeholder(string expected, params string[] types)
    {
        foreach (var type in types)
            Assert.Equal(expected, Matched(":placeholder-shown", $"<input id=a type=\"{type}\" placeholder=x>"));
    }

    /// <summary>A number or a date that cannot be read as one is no value, so the field is empty.</summary>
    [Theory]
    [InlineData(":invalid", "a", "<input id=a type=number value=abc required>")]
    [InlineData(":invalid", "a", "<input id=a type=date value=2026-02-30 required>")]
    [InlineData(":invalid", "", "<input id=a type=number value=5 required>")]
    [InlineData(":placeholder-shown", "a", "<input id=a type=number value=abc placeholder=x>")]
    [InlineData(":placeholder-shown", "", "<input id=a type=number value=5 placeholder=x>")]
    public void An_Unreadable_Value_Is_None(string selector, string expected, string markup) =>
        Assert.Equal(expected, Matched(selector, markup));

    /// <summary>A live value is what the user has typed so far, and may not be a number yet.</summary>
    [Theory]
    [InlineData("1e", true)]
    [InlineData("12", true)]
    [InlineData("5", false)]
    [InlineData("", false)]
    public void A_Live_Value_Is_Judged_As_It_Is(string value, bool isInvalid) =>
        Assert.Equal(isInvalid ? "a" : "", Matched(":invalid", "<input id=a type=number value=1 max=9>", new States { Value = value }));

    [Theory]
    [InlineData(":paused", "a b", "<video id=a></video><audio id=b autoplay></audio><p id=c></p>")]
    [InlineData(":muted", "a", "<video id=a muted></video><audio id=b></audio><p id=c muted></p>")]
    public void Media(string selector, string expected, string markup) => Assert.Equal(expected, Matched(selector, markup));

    /// <summary>What only a script, a user or a playing video brings about is not so, and its opposite is.</summary>
    [Theory]
    [InlineData(":fullscreen")]
    [InlineData(":-webkit-full-screen")]
    [InlineData(":-webkit-full-screen-ancestor")]
    [InlineData(":picture-in-picture")]
    [InlineData(":playing")]
    [InlineData(":seeking")]
    [InlineData(":buffering")]
    [InlineData(":stalled")]
    [InlineData(":volume-locked")]
    [InlineData(":current")]
    [InlineData(":past")]
    [InlineData(":future")]
    [InlineData(":state(open)")]
    [InlineData(":-webkit-drag")]
    [InlineData(":-webkit-full-page-media")]
    [InlineData(":-internal-autofill-selected")]
    public void What_Nothing_Here_Is(string selector)
    {
        const string markup = "<video id=a></video><input id=b><x-switch id=c></x-switch>";

        Assert.Equal("", Matched(selector, markup));
        Assert.Equal("a b c", Matched($":not({selector})", markup));
    }

    /// <summary>The specs name these, and no browser knows them, so a selector with one is invalid.</summary>
    [Theory]
    [InlineData(":blank")]
    [InlineData(":local-link")]
    [InlineData(":closed")]
    [InlineData(":nth-col(1)")]
    [InlineData(":nth-last-col(1)")]
    public void What_No_Browser_Knows(string selector)
    {
        const string markup = "<input id=a><a id=b href></a><details id=c></details>";

        Assert.Equal("", Matched(selector, markup));
        Assert.Equal("", Matched($":not({selector})", markup));
    }

    private sealed class States : ICssSelectorStateProvider
    {
        public Dictionary<string, CssElementState> ById { get; } = [];

        public string? Value { get; init; }

        public string? CheckedId { get; init; }

        public bool? IsChecked(DomElement element) => CheckedId is null ? null : element.Id == CheckedId;

        public CssElementState GetElementState(DomElement element) =>
            element.Id is { } id && ById.TryGetValue(id, out var state) ? state : CssElementState.None;

        public string? GetValue(DomElement element) => Value;
    }

    /// <summary>
    /// What a script sets, as the host reports it, and as it writes it into the markup it hands a renderer. An
    /// indeterminate checkbox is not <c>:checked</c>, even a ticked one, and on another element the property
    /// says nothing.
    /// </summary>
    [Fact]
    public void What_A_Script_Sets()
    {
        const string markup =
            "<input type=checkbox id=a><input type=checkbox id=b checked><input type=checkbox id=c checked><input id=d>" +
            "<input type=radio id=e checked><div id=f></div><dialog id=g></dialog>";
        var states = new States();
        foreach (var id in new[] { "a", "b", "d", "e" })
            states.ById[id] = CssElementState.Indeterminate;
        states.ById["f"] = CssElementState.Fullscreen | CssElementState.Modal;
        states.ById["g"] = CssElementState.Modal;

        var carried = Regex.Replace(markup, " id=(.)", match => states.ById.TryGetValue(match.Groups[1].Value, out var state)
            ? $"{match.Value} {CssElementStateMarkup.AttributeName}=\"{CssElementStateMarkup.Format(state)}\""
            : match.Value);

        foreach (var (selector, expected) in new[]
        {
            (":indeterminate", "a b"), (":checked", "c e"), (":default", "b c e"),
            (":fullscreen", "f"), (":-webkit-full-screen", "f"), (":modal", "f g"),
        })
        {
            Assert.Equal(expected, Matched(selector, markup, states));
            Assert.Equal(expected, Matched(selector, carried));
        }
    }

    /// <summary>The checkedness that counts for a radio group is the live one, and for <c>:default</c> the markup's.</summary>
    [Fact]
    public void What_The_User_Checked()
    {
        const string markup = "<input type=radio id=a name=x><input type=radio id=b name=x><input type=radio id=c name=y checked>";
        var states = new States { CheckedId = "b" };

        Assert.Equal("c", Matched(":indeterminate", markup, states));
        Assert.Equal("b", Matched(":checked", markup, states));
        Assert.Equal("c", Matched(":default", markup, states));
    }

    /// <summary>A shadow tree has radio groups and forms of its own, and is not edited with what is around it.</summary>
    [Fact]
    public void A_Shadow_Tree_Is_On_Its_Own()
    {
        var elements = Read("<div contenteditable><x-h></x-h></div><form id=f><x-g></x-g><button></button></form><input type=radio name=x>");
        var document = elements[0].OwnerDocument!;
        DomElement InShadowOf(DomElement host, string tag)
        {
            var element = document.CreateElement(tag);
            (host.InternalShadowRoot ?? host.AttachShadow(DomShadowRootMode.Open)).AppendChild(element);
            return element;
        }

        var paragraph = InShadowOf(elements[1], "p");
        var button = InShadowOf(elements[3], "button");
        var radio = InShadowOf(elements[3], "input");
        radio.SetAttribute("type", "radio");
        radio.SetAttribute("name", "x");
        radio.SetAttribute("checked", "");
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(elements[1], ":read-write"));
        Assert.True(matcher.Matches(paragraph, ":read-only"));
        Assert.False(matcher.Matches(button, ":default"));
        Assert.True(matcher.Matches(elements[4], ":default"));
        button.SetAttribute("form", "f");
        Assert.False(matcher.Matches(button, ":default"));
        InShadowOf(elements[3], "form").SetAttribute("id", "f");
        Assert.True(matcher.Matches(button, ":default"));
        Assert.True(matcher.Matches(elements[5], ":indeterminate"));
    }

    /// <summary>The rule from Bootstrap 5 that brought it up, and that the engine sees a script tick a box.</summary>
    [Fact]
    public void An_Unticked_Checkbox_Is_Not_Drawn_As_Indeterminate()
    {
        var checkbox = Assert.Single(Read("<input type=checkbox class=form-check-input>"));
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(
            ".form-check-input { background-color: white } .form-check-input:checked { background-color: green } " +
            ".form-check-input[type=checkbox]:indeterminate { background-color: blue }"));
        string? Background() => engine.GetCascadedStyle(checkbox).GetValueOrDefault("background-color");

        Assert.Equal("white", Background());
        checkbox.SetAttribute("checked", "");
        checkbox.SetAttribute("title", "x");
        Assert.Equal("green", Background());
        checkbox.SetAttribute(CssElementStateMarkup.AttributeName, CssElementStateMarkup.Format(CssElementState.Indeterminate)!);
        Assert.Equal("blue", Background());
    }
}
