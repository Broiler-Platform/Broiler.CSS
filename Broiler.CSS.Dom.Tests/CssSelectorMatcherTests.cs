using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

public sealed class CssSelectorMatcherTests
{
    [Fact]
    public void Matches_Compound_Combinator_And_Attribute_Selectors()
    {
        var tree = CreateTree();
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(
            tree.First,
            "#host > p.item[data-state='active']:first-child"));
        Assert.True(matcher.Matches(tree.Note, "p.item > span.note"));
        Assert.True(matcher.Matches(tree.Second, "p + p"));
        Assert.True(matcher.Matches(tree.Second, "#host p:last-child"));
        Assert.False(matcher.Matches(tree.Second, "p:first-child"));
    }

    [Theory]
    [InlineData(":first-child")]
    [InlineData(":last-child")]
    [InlineData(":only-child")]
    [InlineData(":nth-child(1)")]
    [InlineData(":nth-last-child(1)")]
    [InlineData(":first-of-type")]
    [InlineData(":last-of-type")]
    [InlineData(":only-of-type")]
    [InlineData(":nth-of-type(1)")]
    [InlineData(":nth-last-of-type(1)")]
    public void Root_Element_Is_Not_A_Child_Of_Its_Document(string selector)
    {
        // Acid3 test 35: the root's parent is the document, and the root matches no
        // child-indexed pseudo-class, as in Chromium and Firefox.
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);
        var matcher = new CssSelectorMatcher();

        Assert.False(matcher.Matches(html, selector));
        Assert.True(matcher.Matches(html, ":root"));
        Assert.True(matcher.Matches(body, selector));
    }

    [Fact]
    public void Element_In_A_Fragment_Keeps_Its_Siblings()
    {
        var document = new DomDocument();
        var fragment = document.CreateDocumentFragment();
        var first = document.CreateElement("p");
        var second = document.CreateElement("p");
        fragment.AppendChild(first);
        fragment.AppendChild(second);
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(first, ":first-child"));
        Assert.False(matcher.Matches(second, ":first-child"));
        Assert.True(matcher.Matches(second, ":last-child"));
    }

    // HTML §4.16.2: on an HTML element, `type` and the other listed attributes match their values
    // ASCII case-insensitively; other attributes do not. Selectors 4's `i` and `s` flags override.
    [Theory]
    [InlineData("input[type=\"hidden\"]", "HIDDEN", true)]
    [InlineData("input[type=hidden]", "hIdDeN", true)]
    [InlineData("input[type^=\"hid\"]", "HiDden", true)]
    [InlineData("input[type=\"hidden\" s]", "HIDDEN", false)]
    [InlineData("input[name=\"q\"]", "Q", false)]
    [InlineData("input[name=\"q\" i]", "Q", true)]
    [InlineData("input[name=q I]", "Q", true)]
    [InlineData("input[name~=\"b\" i]", "a B c", true)]
    [InlineData("input[name~=b]", " a\tb\nc ", true)]
    [InlineData("input[name~=b]", "a B c", false)]
    [InlineData("input[name~=b]", "ab bc", false)]
    [InlineData("input[name~=\"a b\"]", "a b", false)]
    [InlineData("input[name~=\"\"]", "a b", false)]
    public void Attribute_Values_Match_Case_Insensitively_Where_Html_Says(string selector, string value, bool expected)
    {
        var document = new DomDocument();
        var input = document.CreateElement("input");
        document.AppendChild(input);
        var attribute = selector.Contains("[type", StringComparison.Ordinal) ? "type" : "name";
        input.SetAttribute(attribute, value);

        Assert.Equal(expected, new CssSelectorMatcher().Matches(input, selector));
    }

    [Fact]
    public void Case_Insensitive_Attribute_List_Applies_Only_To_Html_Elements()
    {
        var document = new DomDocument();
        var element = document.CreateElementNS("http://www.w3.org/2000/svg", "a");
        document.AppendChild(element);
        element.SetAttribute("type", "HIDDEN");

        Assert.False(new CssSelectorMatcher().Matches(element, "[type=\"hidden\"]"));
        Assert.True(new CssSelectorMatcher().Matches(element, "[type=\"hidden\" i]"));
    }

    // An attribute was looked up through a LINQ query, and an element's name in an array of names
    // through a closure, on every test of an attribute selector or a form-state pseudo-class. The
    // lambda that ~= split its value with cost every operator a closure as well.
    [Theory]
    [InlineData("[type]")]
    [InlineData("[TYPE=checkbox]")]
    [InlineData("[type^=check]")]
    [InlineData("[type~=checkbox]")]
    [InlineData(":not([hidden])")]
    [InlineData(":checked")]
    [InlineData(":disabled")]
    [InlineData(":not(:any-link)")]
    public void Attribute_And_Name_Tests_Allocate_Nothing(string selector)
    {
        var document = new DomDocument();
        var input = document.CreateElement("input");
        document.AppendChild(input);
        input.SetAttribute("type", "checkbox");
        input.SetAttribute("checked", "");
        input.SetAttribute("disabled", "");
        var matcher = new CssSelectorMatcher();

        // What a match allocates whatever the selector, so that only the test under it is measured.
        var baseline = selector.StartsWith(":not", StringComparison.Ordinal) ? "input:not(a)" : "input";
        Assert.Equal(Allocated(baseline), Allocated("input" + selector));

        long Allocated(string tested)
        {
            Assert.True(matcher.Matches(input, tested));
            var before = GC.GetAllocatedBytesForCurrentThread();
            matcher.Matches(input, tested);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    // An element has one id, so a compound with two different ones matches nothing. The same one twice is
    // that one, which is how a style sheet makes a rule more specific. The matcher kept only the last.
    [Theory]
    [InlineData("#other#featured", false)]
    [InlineData("#featured#other", false)]
    [InlineData("#other.item#featured", false)]
    [InlineData("p#other:first-child#featured", false)]
    [InlineData(":is(#other#featured)", false)]
    [InlineData(":not(#other#featured)", true)]
    [InlineData("#featured#featured", true)]
    [InlineData("#featured.item#featured", true)]
    [InlineData(@"#featured#\66 eatured", true)]
    public void Every_Id_Of_A_Compound_Has_To_Match(string selector, bool expected)
    {
        var tree = CreateTree();
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.TryMatch(tree.First, selector, out var matches));
        Assert.Equal(expected, matches);
        Assert.Equal(expected, matcher.Matches(tree.Note, selector + " > .note"));
    }

    [Fact]
    public void Matches_Level_Four_Functional_Pseudo_Classes()
    {
        var tree = CreateTree();
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(tree.First, "p:has(> span.note)"));
        Assert.True(matcher.Matches(tree.First, "p:is(.item, #missing)"));
        Assert.True(matcher.Matches(tree.First, "p:where(.item)"));
        Assert.True(matcher.Matches(tree.First, "p:not(.missing)"));
        Assert.True(matcher.Matches(tree.First, "p:nth-child(1 of .item)"));
        Assert.True(matcher.Matches(tree.Second, "p:nth-last-child(1)"));
    }

    [Fact]
    public void Matches_Not_With_Nested_Attribute_Selector()
    {
        // Regression: a nested attribute selector inside :not() (or :is()/:where()) must be
        // evaluated as part of the pseudo, not hoisted to a top-level positive filter.
        // Previously the attribute strip ran before pseudo extraction, so `p:not([data-state])`
        // was mis-parsed as "p AND has [data-state]" — inverting it. This inversion is what hid
        // OPEN <dialog>s under the UA rule `dialog:not([open]){display:none}`.
        var tree = CreateTree();
        var matcher = new CssSelectorMatcher();

        // tree.First HAS data-state; tree.Second does not.
        Assert.False(matcher.Matches(tree.First, "p:not([data-state])"));
        Assert.True(matcher.Matches(tree.Second, "p:not([data-state])"));

        // The positive attribute-presence direction still works.
        Assert.True(matcher.Matches(tree.First, "p[data-state]"));
        Assert.False(matcher.Matches(tree.Second, "p[data-state]"));

        // :is() with a nested attribute selector.
        Assert.True(matcher.Matches(tree.First, "p:is([data-state], .missing)"));
        Assert.False(matcher.Matches(tree.Second, "p:is([data-state], .missing)"));

        // Empty-value boolean attribute (the `<dialog open="">` shape): presence matches, and
        // :not() correctly excludes it.
        var document = new DomDocument();
        var root = document.CreateElement("body");
        document.AppendChild(root);
        var dialog = document.CreateElement("dialog");
        dialog.SetAttribute("open", "");
        root.AppendChild(dialog);
        Assert.True(matcher.Matches(dialog, "dialog[open]"));
        Assert.False(matcher.Matches(dialog, "dialog:not([open])"));

        var closed = document.CreateElement("dialog");
        root.AppendChild(closed);
        Assert.False(matcher.Matches(closed, "dialog[open]"));
        Assert.True(matcher.Matches(closed, "dialog:not([open])"));
    }

    /// <summary>
    /// A bracket or a colon in the value of an attribute is text. The scan for pseudo-classes counted the one
    /// and stopped at the other: after <c>[title="["]</c> it found none, and in <c>[title="]:x"]</c> it found
    /// <c>:x</c>. The value need not be in double quotes, and may hold the other quote or an escaped one.
    /// </summary>
    [Theory]
    [InlineData("[title=\"[\"]:first-child", "[", true)]
    [InlineData("[title=\"[\"]:last-child", "[", false)]
    [InlineData("[title=\"[\"]:first-child", "]", false)]
    [InlineData("[title=\"]:x\"]", "]:x", true)]
    [InlineData("[title=\"]:x\"]", "]", false)]
    [InlineData("[title=\"]:x\"]:first-child", "]:x", true)]
    [InlineData("[title=\"]:x\"]:last-child", "]:x", false)]
    [InlineData(":not([title=\"]:x\"])", "]:x", false)]
    [InlineData(":not([title=\"]:x\"])", "]:y", true)]
    [InlineData(":is([title=\"]:x\"], b)", "]:x", true)]
    [InlineData("a[title=\"]:not(b\"][title]:not(b)", "]:not(b", true)]
    [InlineData("[title=']:x']", "]:x", true)]
    [InlineData("[title='\"]:x']", "\"]:x", true)]
    [InlineData(@"[title=""\""]:x""]", "\"]:x", true)]
    [InlineData(@"[title=""]\\""]:last-child", @"]\", false)]
    [InlineData("[title*=\"]\"]:first-child", "a]b", true)]
    // The scan that reads `div*` as `div *` counted brackets too, and put a space in these values.
    [InlineData("[title=\"']a*\"]", "']a*", true)]
    [InlineData("[title=\"]a*\"]", "]a *", false)]
    [InlineData(":not([title=']:x*'])", "]:x*", false)]
    public void A_Bracket_Or_A_Colon_In_An_Attribute_Value_Is_Text(string selector, string title, bool expected)
    {
        var link = CreateLink(title);

        Assert.True(new CssSelectorMatcher().TryMatch(link, selector, out var matches));
        Assert.Equal(expected, matches);
        Assert.Equal(expected, IsStyledBy(selector, link));
        Assert.Empty(CssSelectorMatcher.DescribeGaps(selector));
    }

    /// <summary>
    /// A <c>/*</c> in the value of an attribute is text. The parser removed it as a comment, and what was left
    /// of <c>[title="a/*b"]</c>, <c>[title="a</c>, happened to match every <c>a</c>.
    /// </summary>
    [Theory]
    [InlineData("[title=\"a/*b\"]", "a/*b", true)]
    [InlineData("[title=\"a/*b\"]", "a", false)]
    [InlineData("[title=\"a/*b*/c\"]", "a/*b*/c", true)]
    [InlineData("[title=\"a/*b*/c\"]", "ac", false)]
    [InlineData(":not([title=\"a/*b*/c\"])", "a/*b*/c", false)]
    [InlineData(":not([title=\"a/*b*/c\"])", "ac", true)]
    [InlineData("a/* c */[title=\"a/*b\"]/* ] */:first-child", "a/*b", true)]
    public void A_Comment_Mark_In_An_Attribute_Value_Is_Text(string selector, string title, bool expected) =>
        Assert.Equal(expected, IsStyledBy(selector, CreateLink(title)));

    // The link of <section><a title="{title}"></a><p></p></section>.
    private static DomElement CreateLink(string title)
    {
        var document = new DomDocument();
        var section = document.CreateElement("section");
        var link = document.CreateElement("a");
        link.SetAttribute("title", title);
        document.AppendChild(section);
        section.AppendChild(link);
        section.AppendChild(document.CreateElement("p"));
        return link;
    }

    // By a property that is not inherited, as a :not() can match the parent too.
    private static bool IsStyledBy(string selector, DomElement element)
    {
        var engine = new CssStyleEngine();
        engine.AddStyleSheet(new CssParser().ParseStyleSheet(selector + " { opacity: 0; }"));
        return engine.GetComputedStyle(element).GetPropertyValue("opacity") == "0";
    }

    /// <summary>
    /// Outside its brackets a quote is no string, so one in a comment, which the matcher is handed when a
    /// script asks, does not hide the pseudo-class after it.
    /// </summary>
    [Fact]
    public void A_Quote_Outside_Brackets_Hides_No_Pseudo_Class()
    {
        var link = CreateLink("t");
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(link, "a/*'*/:first-child"));
        Assert.False(matcher.Matches(link, "a/*'*/:last-child"));
    }

    [Fact]
    public void Unknown_PseudoClass_Invalidates_Selector_But_Recognized_Ones_Stay_Lenient()
    {
        var tree = CreateTree();
        var matcher = new CssSelectorMatcher();

        // An unrecognized pseudo-class is an invalid selector; per the Selectors
        // spec the whole rule must be ignored, so it must not match anything.
        // (Previously it matched every element — the WPT "invalid selector is
        // ignored" idiom `:bogus { background: red }` painted red everywhere.)
        Assert.False(matcher.Matches(tree.First, ":unknownpseudo"));
        Assert.False(matcher.Matches(tree.First, "p:unknownpseudo"));
        Assert.False(matcher.Matches(tree.First, "p.item:totally-made-up"));

        // Recognized-but-unmodeled pseudo-classes stay lenient (match as before),
        // so this is a strict narrowing that only rejects genuinely invalid names.
        Assert.True(matcher.Matches(tree.First, "p:defined"));

        // Vendor-prefixed pseudo-classes are extensions, not typos — kept lenient.
        Assert.True(matcher.Matches(tree.First, "p:-webkit-anything"));
    }

    [Fact]
    public void Matches_Root_Scope_Empty_Language_And_Form_State()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        html.SetAttribute("lang", "en-US");
        var body = document.CreateElement("body");
        var empty = document.CreateElement("div");
        var checkbox = document.CreateElement("input");
        checkbox.SetAttribute("type", "checkbox");
        document.AppendChild(html);
        html.AppendChild(body);
        body.AppendChild(empty);
        body.AppendChild(checkbox);

        var matcher = new CssSelectorMatcher(new CheckedStateProvider(checkbox));

        Assert.True(matcher.Matches(html, ":root"));
        Assert.False(matcher.Matches(body, ":root"));
        Assert.True(matcher.Matches(body, ":not(:root)"));
        Assert.True(matcher.Matches(empty, ":scope:empty:lang(en)", empty));
        Assert.True(matcher.Matches(empty, ":lang(en-*-US)"));
        Assert.True(matcher.Matches(checkbox, "input:enabled:checked"));
    }

    // :scope is the scoping root wherever it is, and no other element's: `:has(:scope)` asks for one that has the
    // root in it. It was the element itself there, which is never in itself. In `of S` there was no root at all.
    [Theory]
    [InlineData(":scope > .inner", true)]
    [InlineData(".inner:not(:scope)", true)]
    [InlineData(".inner:is(:scope > *, p)", true)]
    [InlineData(".outer:has(:scope) .inner", true)]
    [InlineData(".outer:has(> :scope > .inner) *", true)]
    [InlineData(".inner:has(:scope)", false)]
    [InlineData(".outer:has(:is(:scope > .outer)) .inner", false)]
    [InlineData(".inner:nth-child(1 of :not(:scope))", true)]
    [InlineData(":nth-child(1 of :scope) > .inner", true)]
    [InlineData(".inner:nth-child(1 of :scope)", false)]
    public void Scope_Is_The_Scoping_Root_Wherever_It_Is(string selector, bool expected)
    {
        var (outer, scope, inner) = NestedElements();
        Assert.Equal("outer", outer.ClassName);

        Assert.Equal(expected, new CssSelectorMatcher().Matches(inner, selector, scope));
    }

    // Where the parser leaves a `&` there is no style rule around it, and it is another :scope (CSS Nesting 1
    // §"nest-selector"). It was passed over, and `& > .inner` asked for a parent of any kind.
    [Theory]
    [InlineData("& > .inner", true)]
    [InlineData(".outer > & > *", true)]
    [InlineData(".inner:not(&)", true)]
    [InlineData(".outer:has(> &) .inner", true)]
    [InlineData("&", false)]
    [InlineData(".inner&", false)]
    [InlineData("& & > .inner", false)]
    [InlineData(".inner:is(&, p)", false)]
    public void A_Nesting_Selector_Outside_Of_A_Style_Rule_Is_The_Scoping_Root(string selector, bool expected)
    {
        var (_, scope, inner) = NestedElements();

        Assert.True(new CssSelectorMatcher().TryMatch(inner, selector, out var matches, scope));
        Assert.Equal(expected, matches);
    }

    [Theory]
    [InlineData("&", true)]
    [InlineData("&&.scope:not(.inner)", true)]
    [InlineData("div&", true)]
    [InlineData("*&", true)]
    // No type selector comes behind it: `&-primary` is Sass.
    [InlineData("&div", false)]
    [InlineData("&*", false)]
    [InlineData("&-primary", false)]
    public void A_Nesting_Selector_Can_Be_A_Part_Of_A_Compound(string selector, bool expected)
    {
        var (outer, scope, _) = NestedElements();

        Assert.Equal(expected, new CssSelectorMatcher().Matches(scope, selector, scope));
        Assert.False(new CssSelectorMatcher().Matches(outer, selector, scope));
    }

    // Selectors 4 §"the-scope-pseudo"
    [Fact]
    public void Without_A_Scoping_Root_Scope_Is_The_Root_Element()
    {
        var (outer, scope, inner) = NestedElements();
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(outer, ":scope"));
        Assert.False(matcher.Matches(scope, ":scope"));
        Assert.True(matcher.Matches(inner, ":scope > :not(:scope) > .inner"));
        Assert.True(matcher.Matches(outer, ".outer:has(:is(:scope > .scope))"));
        Assert.True(matcher.Matches(outer, "&"));
        Assert.False(matcher.Matches(scope, "&"));
    }

    private static (DomElement Outer, DomElement Scope, DomElement Inner) NestedElements()
    {
        var document = new DomDocument();
        var elements = Array.ConvertAll(new[] { "outer", "scope", "inner" }, name =>
        {
            var element = document.CreateElement("div");
            element.ClassName = name;
            return element;
        });
        document.AppendChild(elements[0]);
        elements[0].AppendChild(elements[1]);
        elements[1].AppendChild(elements[2]);
        return (elements[0], elements[1], elements[2]);
    }

    // The user-action pseudo-classes match what the state provider reports of the element itself, and
    // nothing at all without one: a still render has nothing hovered, pressed or focused.
    [Fact]
    public void Matches_User_Action_Pseudo_Classes_From_The_State_Provider()
    {
        var tree = CreateTree();
        var host = tree.First.ParentElement!;
        var matcher = new CssSelectorMatcher(new UserActionStateProvider(new Dictionary<DomElement, CssUserActionState>
        {
            [host] = CssUserActionState.Hover | CssUserActionState.FocusWithin,
            [tree.First] = CssUserActionState.Hover | CssUserActionState.Active | CssUserActionState.FocusWithin,
            [tree.Note] = CssUserActionState.Hover | CssUserActionState.Active | CssUserActionState.Focus |
                          CssUserActionState.FocusVisible | CssUserActionState.FocusWithin,
        }));

        Assert.True(matcher.Matches(tree.Note, "#host:hover .note:focus"));
        Assert.True(matcher.Matches(tree.Note, "span:focus-visible"));
        Assert.True(matcher.Matches(tree.First, "p:active:focus-within"));
        Assert.False(matcher.Matches(tree.First, ":focus"));
        Assert.False(matcher.Matches(tree.First, ":focus-visible"));
        Assert.False(matcher.Matches(tree.Second, ":hover"));
        Assert.True(matcher.Matches(tree.Second, "p:not(:hover)"));
        Assert.True(matcher.TryMatch(tree.Note, ":hover", out var hovered) && hovered);
        Assert.True(matcher.TryMatch(tree.Second, ":active", out var active) && !active);

        var still = new CssSelectorMatcher();
        Assert.False(still.Matches(tree.Note, ":hover"));
        Assert.False(still.Matches(tree.Note, ":focus-within"));
        Assert.False(new CssSelectorMatcher(new CheckedStateProvider(tree.Note)).Matches(tree.Note, ":focus"));
    }

    // A matcher with no provider -- the renderer's, handed a page as markup -- reads the state the
    // markup carries; one with a provider asks the provider alone, so a page cannot claim a state.
    // A pseudo-class can cost a walk over all siblings or descendants, or a call to the host, and it
    // was tested before the type and the classes that rule most elements out.
    [Theory]
    [InlineData("p:hover", 1)]
    [InlineData(".item:hover", 1)]
    [InlineData("p[data-state='active']:hover", 1)]
    [InlineData("span:hover", 0)]
    [InlineData("#other:hover", 0)]
    [InlineData(".missing:hover", 0)]
    [InlineData("p[data-state='idle']:hover", 0)]
    public void Pseudo_Classes_Are_Tested_Only_Where_The_Rest_Of_The_Compound_Matches(string selector, int questions)
    {
        var tree = CreateTree();
        var provider = new CountingUserActionStateProvider();

        Assert.False(new CssSelectorMatcher(provider).Matches(tree.First, selector));
        Assert.Equal(questions, provider.Questions);
    }

    [Fact]
    public void Matches_User_Action_State_Carried_In_Markup_Only_Without_A_Provider()
    {
        var tree = CreateTree();
        tree.First.SetAttribute(CssUserActionStateMarkup.AttributeName, "hover  focus-within\tbogus");
        tree.Note.SetAttribute(CssUserActionStateMarkup.AttributeName, CssUserActionStateMarkup.Format(
            CssUserActionState.Hover | CssUserActionState.Focus | CssUserActionState.FocusVisible | CssUserActionState.FocusWithin)!);

        var renderer = new CssSelectorMatcher();
        Assert.True(renderer.Matches(tree.First, "p:hover:focus-within"));
        Assert.False(renderer.Matches(tree.First, ":focus"));
        Assert.True(renderer.Matches(tree.Note, ".note:focus:focus-visible"));
        Assert.False(renderer.Matches(tree.Second, ":hover"));
        Assert.Equal("hover focus focus-visible focus-within", tree.Note.GetAttribute(CssUserActionStateMarkup.AttributeName));
        Assert.Null(CssUserActionStateMarkup.Format(CssUserActionState.None));

        var live = new CssSelectorMatcher(new UserActionStateProvider([]));
        Assert.False(live.Matches(tree.First, ":hover"));
        Assert.False(live.Matches(tree.Note, ":focus"));
    }

    [Fact]
    public void Has_Matches_Nth_Child_And_Nested_Functions()
    {
        var document = new DomDocument();
        var target = document.CreateElement("div");
        target.Id = "target";
        document.AppendChild(target);
        for (var index = 0; index < 3; index++)
        {
            var item = document.CreateElement("div");
            item.ClassName = "item";
            target.AppendChild(item);
        }

        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(target, "#target:has(.item:nth-child(3))"));
        Assert.True(matcher.Matches(target, "#target:has(:is(.item + .item + .item))"));
    }

    [Fact]
    public void Nth_Child_Of_Selector_Requires_The_Element_To_Match_The_Filter()
    {
        // Regression for the WPT test css/selectors/nth-last-child-of-tagname.html.
        // `:nth-child(An+B of S)` only matches elements that themselves match S. The
        // element's position was looked up in the *filtered* sibling list without
        // checking that the lookup succeeded, so a non-matching element got index -1;
        // the from-the-end branch then computed `count - (-1)` = count + 1, a positive
        // position that could satisfy the An+B test. With `odd` that made every
        // non-matching element with an even filtered-sibling count match — including
        // <html>, whose lime background propagated to the canvas and painted the whole
        // page (0.1% pixel match against the reference).
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var body = document.CreateElement("body");
        html.AppendChild(body);

        DomElement Append(string name)
        {
            var element = document.CreateElement(name);
            body.AppendChild(element);
            return element;
        }

        // The reftest's body, in order: p p webkit p webkit webkit p p fast p p.
        var intro = Append("p");
        Append("p");
        var firstWebkit = Append("webkit");
        Append("p");
        var greenWebkit = Append("webkit");
        var lastWebkit = Append("webkit");
        Append("p");
        Append("p");
        var greenFast = Append("fast");
        Append("p");
        var lastParagraph = Append("p");

        var matcher = new CssSelectorMatcher();
        const string Selector = ":nth-last-child(odd of webkit, fast)";

        // Only the 1st and 3rd elements counting back through {webkit, fast} match.
        Assert.True(matcher.Matches(greenFast, Selector));
        Assert.True(matcher.Matches(greenWebkit, Selector));
        Assert.False(matcher.Matches(lastWebkit, Selector));
        Assert.False(matcher.Matches(firstWebkit, Selector));

        // Elements outside the `of` selector list never match, at any depth.
        Assert.False(matcher.Matches(html, Selector));
        Assert.False(matcher.Matches(body, Selector));
        Assert.False(matcher.Matches(intro, Selector));
        Assert.False(matcher.Matches(lastParagraph, Selector));

        // The forward-counting form keeps the same rule.
        Assert.True(matcher.Matches(firstWebkit, ":nth-child(1 of webkit, fast)"));
        Assert.True(matcher.Matches(greenWebkit, ":nth-child(2 of webkit, fast)"));
        Assert.False(matcher.Matches(html, ":nth-child(1 of webkit, fast)"));
        Assert.False(matcher.Matches(intro, ":nth-child(1 of webkit, fast)"));
    }

    [Theory]
    [InlineData("nth-child", false)]
    [InlineData("nth-last-child", true)]
    public void Reused_Nth_Of_List_Follows_Scope_And_Sibling_Changes(string pseudo, bool fromEnd)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("section");
        document.AppendChild(parent);
        var left = document.CreateElement("div");
        var target = document.CreateElement("div");
        var right = document.CreateElement("div");
        left.ClassName = right.ClassName = "pick";
        parent.AppendChild(left);
        parent.AppendChild(document.CreateComment("gap"));
        parent.AppendChild(target);
        parent.AppendChild(document.CreateTextNode("gap"));
        parent.AppendChild(right);

        var matcher = new CssSelectorMatcher();
        var selector = $":{pseudo}(2 of :is(:scope, .pick))";
        Assert.True(matcher.Matches(target, selector, target));
        Assert.False(matcher.Matches(target, selector, left));

        var countedSibling = fromEnd ? right : left;
        countedSibling.ClassName = "other";
        Assert.False(matcher.Matches(target, selector, target));
        countedSibling.ClassName = "pick";
        Assert.True(matcher.Matches(target, selector, target));

        var extra = document.CreateElement("div");
        extra.ClassName = "pick";
        parent.InsertBefore(extra, fromEnd ? null : left);
        Assert.False(matcher.Matches(target, selector, target));
    }

    // Each child-indexed pseudo-class against its definition, from either end, over siblings of several
    // types with text and comments between them.
    [Theory]
    [InlineData("odd", 2, 1)]
    [InlineData("EVEN", 2, 0)]
    [InlineData("3", 0, 3)]
    [InlineData("n", 1, 0)]
    [InlineData("2n + 1", 2, 1)]
    [InlineData("3n-1", 3, -1)]
    [InlineData("-n+2", -1, 2)]
    [InlineData("+n+4", 1, 4)]
    [InlineData("0n+2", 0, 2)]
    [InlineData("-2n+5", -2, 5)]
    public void Child_Indexed_Pseudo_Classes_Follow_Their_Definitions(string argument, int a, int b)
    {
        var document = new DomDocument();
        var parent = document.CreateElement("section");
        document.AppendChild(parent);
        foreach (var node in "text p div comment p p span text div p comment".Split(' '))
        {
            parent.AppendChild(node switch
            {
                "text" => document.CreateTextNode("x"),
                "comment" => document.CreateComment("x"),
                _ => document.CreateElement(node),
            });
        }

        var matcher = new CssSelectorMatcher();
        var siblings = parent.ChildElements.ToList();
        Assert.Equal(7, siblings.Count);
        foreach (var element in siblings)
        {
            Check(element, "child", siblings);
            Check(element, "of-type", siblings.FindAll(sibling => sibling.LocalName == element.LocalName));
        }

        void Check(DomElement element, string suffix, List<DomElement> counted)
        {
            var position = counted.IndexOf(element) + 1;
            var positionFromEnd = counted.Count - counted.IndexOf(element);
            Assert.Equal(position == 1, matcher.Matches(element, $":first-{suffix}"));
            Assert.Equal(positionFromEnd == 1, matcher.Matches(element, $":last-{suffix}"));
            Assert.Equal(counted.Count == 1, matcher.Matches(element, $":only-{suffix}"));
            Assert.Equal(IsListed(position), matcher.Matches(element, $":nth-{suffix}({argument})"));
            Assert.Equal(IsListed(positionFromEnd), matcher.Matches(element, $":nth-last-{suffix}({argument})"));
        }

        bool IsListed(int position) => Enumerable.Range(0, 10).Any(n => a * n + b == position);
    }

    [Theory]
    [InlineData(":nth-child(n-2147483647)", true)]
    [InlineData(":nth-child(-n+2147483647)", true)]
    [InlineData(":nth-child(-n-2147483647)", false)]    // threw an OverflowException
    [InlineData(":nth-child(foo)", false)]
    [InlineData(":nth-child()", false)]
    [InlineData(":nth-child", false)]
    public void Nth_Child_Answers_For_Any_Argument(string selector, bool expected) =>
        Assert.Equal(expected, new CssSelectorMatcher().Matches(CreateTree().First, selector));

    [Fact]
    public void Subsequent_Sibling_Combinator_Looks_At_Every_Sibling_On_Its_Side()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("section");
        document.AppendChild(parent);
        var first = document.CreateElement("p");
        first.ClassName = "first";
        var middle = document.CreateElement("div");
        var last = document.CreateElement("p");
        last.ClassName = "last";
        parent.AppendChild(document.CreateTextNode("x"));
        parent.AppendChild(first);
        parent.AppendChild(document.CreateTextNode("x"));
        parent.AppendChild(middle);
        parent.AppendChild(document.CreateComment("x"));
        parent.AppendChild(last);
        var matcher = new CssSelectorMatcher();

        Assert.True(matcher.Matches(last, ".first ~ p"));
        Assert.True(matcher.Matches(last, "div ~ p"));
        Assert.True(matcher.Matches(last, ".first ~ div ~ p"));
        Assert.False(matcher.Matches(last, "div ~ .first ~ p"));
        Assert.False(matcher.Matches(last, ".last ~ p"));
        Assert.False(matcher.Matches(first, "p ~ p"));
        Assert.False(matcher.Matches(parent, "* ~ section"));

        Assert.True(matcher.Matches(first, "p:has(~ .last)"));
        Assert.True(matcher.Matches(first, "p:has(~ div ~ p)"));
        Assert.False(matcher.Matches(first, "p:has(~ .first)"));
        Assert.False(matcher.Matches(last, "p:has(~ *)"));
    }

    [Theory]
    [InlineData(":has(> :hover)", false)]
    [InlineData(":has(:hover)", true)]
    public void Has_Keeps_The_Current_Level_Snapshot_When_State_Changes_The_Tree(string selector, bool nested)
    {
        var document = new DomDocument();
        var target = document.CreateElement("div");
        document.AppendChild(target);
        var parent = target;
        if (nested)
        {
            parent = document.CreateElement("section");
            target.AppendChild(parent);
        }

        var first = document.CreateElement("span");
        var last = document.CreateElement("span");
        parent.AppendChild(first);
        for (var i = 0; i < 10; i++)
            parent.AppendChild(document.CreateComment("gap"));
        parent.AppendChild(last);

        var matcher = new CssSelectorMatcher(new CallbackUserActionStateProvider(candidate =>
        {
            if (ReferenceEquals(candidate, first))
                last.Remove();

            return ReferenceEquals(candidate, last) ? CssUserActionState.Hover : CssUserActionState.None;
        }));

        Assert.True(matcher.Matches(target, selector));
        Assert.Null(last.ParentNode);
        Assert.False(matcher.Matches(target, selector));
    }

    [Fact]
    public void Has_Following_Sibling_Handles_A_List_That_Shrinks_During_Matching()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        document.AppendChild(parent);
        var target = document.CreateElement("span");
        var middle = document.CreateElement("span");
        var last = document.CreateElement("span");
        parent.AppendChild(target);
        parent.AppendChild(middle);
        parent.AppendChild(last);

        var matcher = new CssSelectorMatcher(new CallbackUserActionStateProvider(candidate =>
        {
            if (ReferenceEquals(candidate, last))
            {
                middle.Remove();
                last.Remove();
            }

            return CssUserActionState.None;
        }));

        Assert.False(matcher.Matches(target, ":has(~ :hover)"));
    }

    private sealed class CallbackUserActionStateProvider(Func<DomElement, CssUserActionState> read)
        : ICssSelectorStateProvider
    {
        public CssUserActionState GetUserActionState(DomElement element) => read(element);
    }

    // Each of these listed all the siblings of the element it was tested on, some twice: styling a table
    // of 1,000 rows listed them for every cell.
    [Theory]
    [InlineData(":first-child")]
    [InlineData(":last-child")]
    [InlineData(":only-child")]
    [InlineData(":nth-child(odd)")]
    [InlineData(":nth-last-child(odd)")]
    [InlineData(":first-of-type")]
    [InlineData(":last-of-type")]
    [InlineData(":only-of-type")]
    [InlineData(":nth-of-type(odd)")]
    [InlineData(":nth-last-of-type(odd)")]
    public void Child_Indexed_Pseudo_Classes_Do_Not_List_The_Siblings(string selector)
    {
        const int siblings = 4000;
        var document = new DomDocument();
        var list = document.CreateElement("ul");
        document.AppendChild(list);
        for (var index = 0; index < siblings; index++)
            list.AppendChild(document.CreateElement("li"));
        var middle = (DomElement)list.ChildNodes[siblings / 2];
        var matcher = new CssSelectorMatcher();
        matcher.Matches(middle, selector);

        var before = GC.GetAllocatedBytesForCurrentThread();
        matcher.Matches(middle, selector);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // A list of them takes 8 bytes for each.
        Assert.InRange(allocated, 0, siblings);
    }

    [Fact]
    public void Specificity_Is_Owned_By_The_Css_Kernel()
    {
        Assert.Equal(
            new CssSpecificity(1, 1, 1),
            CssSelectorParser.CalculateSpecificity("p:nth-child(2 of #featured, .card)"));
    }

    private static TestTree CreateTree()
    {
        var document = new DomDocument();
        var host = document.CreateElement("div");
        host.Id = "host";
        var first = document.CreateElement("p");
        first.Id = "featured";
        first.ClassName = "item card";
        first.SetAttribute("data-state", "active");
        var note = document.CreateElement("span");
        note.ClassName = "note";
        var second = document.CreateElement("p");
        second.ClassName = "item";

        document.AppendChild(host);
        host.AppendChild(first);
        first.AppendChild(note);
        host.AppendChild(second);
        return new TestTree(first, note, second);
    }

    private sealed record TestTree(DomElement First, DomElement Note, DomElement Second);

    private sealed class CheckedStateProvider(DomElement checkedElement) : ICssSelectorStateProvider
    {
        public bool? IsChecked(DomElement element) =>
            ReferenceEquals(element, checkedElement);
    }

    // :target is the element the provider, or without one the markup, reports as its document's target.
    [Fact]
    public void Matches_Target_From_The_State_Provider_Or_The_Markup()
    {
        var tree = CreateTree();
        var live = new CssSelectorMatcher(new ElementStateProvider { States = { [tree.Note] = CssElementState.Target } });
        Assert.True(live.Matches(tree.Note, "span:target"));
        Assert.False(live.Matches(tree.First, ":target"));
        Assert.False(live.Matches(tree.Note, ":target-within"));

        tree.Second.SetAttribute(CssElementStateMarkup.AttributeName, "target");
        Assert.True(new CssSelectorMatcher().Matches(tree.Second, ":target"));
        Assert.False(live.Matches(tree.Second, ":target"));
        Assert.False(new CssSelectorMatcher().Matches(tree.First, ":target"));
    }

    // :popover-open and :modal are states only a script or the user puts an element in, as the provider,
    // or without one the markup, reports them. Both matched every element, so a closed popover was never
    // [popover]:not(:popover-open) -- the rule that hides it -- and every element was :modal.
    [Fact]
    public void Matches_Popover_Open_And_Modal_From_The_State_Provider_Or_The_Markup()
    {
        var document = new DomDocument();
        var body = document.CreateElement("body");
        var shown = document.CreateElement("div");
        shown.SetAttribute("popover", "");
        var closed = document.CreateElement("div");
        closed.SetAttribute("popover", "");
        var modal = document.CreateElement("dialog");
        modal.SetAttribute("open", "");
        var open = document.CreateElement("dialog");
        open.SetAttribute("open", "");
        document.AppendChild(body);
        body.AppendChild(shown);
        body.AppendChild(closed);
        body.AppendChild(modal);
        body.AppendChild(open);

        var live = new CssSelectorMatcher(new ElementStateProvider
        {
            States = { [shown] = CssElementState.PopoverOpen, [modal] = CssElementState.Modal },
        });
        Assert.True(live.Matches(shown, "[popover]:popover-open"));
        Assert.True(live.Matches(closed, "[popover]:not(:popover-open)"));
        Assert.False(live.Matches(body, ":popover-open"));
        Assert.True(live.Matches(modal, "dialog:modal"));
        Assert.False(live.Matches(open, ":modal"));
        Assert.False(live.Matches(body, ":modal"));

        closed.SetAttribute(CssElementStateMarkup.AttributeName, "popover-open");
        open.SetAttribute(CssElementStateMarkup.AttributeName, "modal");
        var still = new CssSelectorMatcher();
        Assert.True(still.Matches(closed, ":popover-open"));
        Assert.True(still.Matches(open, ":modal"));
        Assert.False(still.Matches(shown, ":popover-open"));
        Assert.False(still.Matches(body, ":modal"));

        Assert.Equal("popover-open modal", CssElementStateMarkup.Format(CssElementState.PopoverOpen | CssElementState.Modal));
        Assert.Equal(CssElementState.PopoverOpen | CssElementState.Modal, CssElementStateMarkup.Parse("modal popover-open"));
    }

    // :valid and :invalid judge the value the provider reports -- what the user typed or a script set
    // -- and its checkedness, rather than the markup's.
    [Fact]
    public void Judges_Validity_On_The_Live_Value()
    {
        var (document, form) = NewForm();
        var email = Control(document, form, "input", ("type", "email"), ("value", "a@b.c"));
        var notes = Control(document, form, "textarea", ("required", ""));
        var choice = Control(document, form, "select", ("required", ""));
        var empty = document.CreateElement("option");
        empty.SetAttribute("value", "");
        empty.SetAttribute("selected", "");
        choice.AppendChild(empty);
        var agree = Control(document, form, "input", ("type", "checkbox"), ("required", ""));

        var still = new CssSelectorMatcher();
        Assert.True(still.Matches(email, ":valid"));
        Assert.True(still.Matches(notes, ":invalid"));
        Assert.True(still.Matches(choice, ":invalid"));
        Assert.True(still.Matches(agree, ":invalid"));

        var live = new CssSelectorMatcher(new ElementStateProvider
        {
            Values = { [email] = "nope", [notes] = "typed", [choice] = "x" },
            Checked = { [agree] = true },
        });
        Assert.True(live.Matches(email, ":invalid"));
        Assert.True(live.Matches(notes, ":valid"));
        Assert.True(live.Matches(choice, ":valid"));
        Assert.True(live.Matches(agree, ":valid"));
        Assert.True(live.Matches(form, ":invalid"));
    }

    // minlength and maxlength judge only a value the user edited, as HTML's "too short" and "too long" do.
    [Fact]
    public void Judges_Length_Only_For_A_Value_The_User_Edited()
    {
        var (document, form) = NewForm();
        var shortField = Control(document, form, "input", ("minlength", "5"));
        var longField = Control(document, form, "input", ("type", "search"), ("maxlength", "3"));
        var notes = Control(document, form, "textarea", ("minlength", "4"));
        var number = Control(document, form, "input", ("type", "number"), ("minlength", "5"));

        var provider = new ElementStateProvider
        {
            Values = { [shortField] = "abc", [longField] = "abcd", [notes] = "ab", [number] = "12" },
        };
        var live = new CssSelectorMatcher(provider);
        Assert.True(live.Matches(shortField, ":valid"));
        Assert.True(live.Matches(longField, ":valid"));
        Assert.True(live.Matches(notes, ":valid"));

        foreach (var field in new[] { shortField, longField, notes, number })
            provider.States[field] = CssElementState.UserEdited;

        Assert.True(live.Matches(shortField, ":invalid"));
        Assert.True(live.Matches(longField, ":invalid"));
        Assert.True(live.Matches(notes, ":invalid"));
        Assert.True(live.Matches(number, ":valid"));

        provider.Values[shortField] = string.Empty;
        Assert.True(live.Matches(shortField, ":valid"));
    }

    // :user-valid and :user-invalid are :valid and :invalid for a control the user has interacted with,
    // and for nothing else.
    [Fact]
    public void Matches_User_Validity_Only_Once_The_User_Interacted()
    {
        var (document, form) = NewForm();
        var email = Control(document, form, "input", ("type", "email"), ("required", ""));
        var other = Control(document, form, "input", ("required", ""));
        var button = Control(document, form, "button");
        var provider = new ElementStateProvider { Values = { [email] = "x" } };
        var live = new CssSelectorMatcher(provider);

        Assert.True(live.Matches(email, ":invalid"));
        Assert.False(live.Matches(email, ":user-invalid"));
        Assert.False(live.Matches(email, ":user-valid"));

        provider.States[email] = CssElementState.UserInteracted;
        provider.States[form] = CssElementState.UserInteracted;
        provider.States[button] = CssElementState.UserInteracted;
        Assert.True(live.Matches(email, "input:user-invalid"));
        Assert.False(live.Matches(email, ":user-valid"));
        Assert.False(live.Matches(other, ":user-invalid"));
        Assert.False(live.Matches(form, ":user-invalid"));
        Assert.False(live.Matches(button, ":user-valid"));

        provider.Values[email] = "a@b.c";
        Assert.True(live.Matches(email, ":user-valid"));

        other.SetAttribute(CssElementStateMarkup.AttributeName, CssElementStateMarkup.Format(CssElementState.UserInteracted)!);
        Assert.True(new CssSelectorMatcher().Matches(other, ":user-invalid"));
        Assert.False(live.Matches(other, ":user-invalid"));
    }

    // :placeholder-shown is an empty field of a type that shows a placeholder, with one to show.
    [Fact]
    public void Matches_Placeholder_Shown_For_An_Empty_Field_With_A_Placeholder()
    {
        var (document, form) = NewForm();
        var text = Control(document, form, "input", ("placeholder", "Name"));
        var number = Control(document, form, "input", ("type", "number"), ("placeholder", "0"));
        var notes = Control(document, form, "textarea", ("placeholder", "Notes"));
        var blank = Control(document, form, "input", ("placeholder", ""));
        var box = Control(document, form, "input", ("type", "checkbox"), ("placeholder", "x"));
        var filled = Control(document, form, "input", ("placeholder", "Name"), ("value", "Ada"));

        var still = new CssSelectorMatcher();
        Assert.True(still.Matches(text, ":placeholder-shown"));
        Assert.True(still.Matches(number, ":placeholder-shown"));
        Assert.True(still.Matches(notes, "textarea:placeholder-shown"));
        Assert.False(still.Matches(blank, ":placeholder-shown"));
        Assert.False(still.Matches(box, ":placeholder-shown"));
        Assert.False(still.Matches(filled, ":placeholder-shown"));

        var live = new CssSelectorMatcher(new ElementStateProvider { Values = { [text] = "typed", [filled] = "" } });
        Assert.False(live.Matches(text, ":placeholder-shown"));
        Assert.True(live.Matches(filled, ":placeholder-shown"));
    }

    // :visited matches only in a visited link's visited style, where :link stops matching it, and only
    // for a link a provider reports visited: never from markup, and never for an ordinary query.
    [Fact]
    public void Matches_Visited_Only_In_A_Visited_Style_And_Only_From_A_Provider()
    {
        var document = new DomDocument();
        var visited = document.CreateElement("a");
        visited.SetAttribute("href", "/seen");
        var fresh = document.CreateElement("a");
        fresh.SetAttribute("href", "/new");
        document.AppendChild(visited);
        visited.AppendChild(fresh);

        var matcher = new CssSelectorMatcher(new ElementStateProvider { States = { [visited] = CssElementState.Visited } });
        Assert.False(matcher.Matches(visited, ":visited"));
        Assert.True(matcher.Matches(visited, ":link"));

        using (CssVisitedLinkMatching.Enter())
        {
            Assert.True(matcher.Matches(visited, "a:visited"));
            Assert.False(matcher.Matches(visited, ":link"));
            Assert.True(matcher.Matches(fresh, ":link"));
            Assert.False(matcher.Matches(fresh, ":visited"));
            Assert.True(matcher.Matches(visited, ":any-link"));
            Assert.True(matcher.Matches(visited, ":-webkit-any-link"));

            fresh.SetAttribute(CssElementStateMarkup.AttributeName, "visited");
            Assert.False(new CssSelectorMatcher().Matches(fresh, ":visited"));
        }

        Assert.False(CssVisitedLinkMatching.Active);
        Assert.Null(CssElementStateMarkup.Format(CssElementState.Visited));
        Assert.Equal(CssElementState.Target, CssElementStateMarkup.Parse("visited  target\tbogus"));
        Assert.Equal("target user-interacted user-edited",
            CssElementStateMarkup.Format(CssElementState.Target | CssElementState.UserInteracted | CssElementState.UserEdited | CssElementState.Visited));
    }

    // :-webkit-any-link is the older spelling of :any-link, and only a link matches either. The older one was
    // guessed to match, like any other prefixed name: every element did, and TryMatch declined to answer. The
    // answers are Chromium's.
    [Theory]
    [InlineData(":any-link", "a area")]
    [InlineData(":-webkit-any-link", "a area")]
    [InlineData("a:-WebKit-Any-Link", "a")]
    [InlineData(":not(:any-link)", "form input label p link anchor")]
    [InlineData(":not(:-webkit-any-link)", "form input label p link anchor")]
    [InlineData("a:not(:-WebKit-Any-Link)", "anchor")]
    public void Only_A_Link_Matches_Any_Link_In_Either_Spelling(string selector, string expected)
    {
        var (document, form) = NewForm();
        form.Id = "form";
        Control(document, form, "input", ("id", "input"));
        Control(document, form, "label", ("id", "label"));
        Control(document, form, "p", ("id", "p"));
        Control(document, form, "a", ("id", "a"), ("href", "#"));
        Control(document, form, "area", ("id", "area"), ("href", "#"));
        // Neither is a link: it takes an <a> or an <area>, and an href on it.
        Control(document, form, "link", ("id", "link"), ("href", "#"));
        Control(document, form, "a", ("id", "anchor"));
        var matcher = new CssSelectorMatcher();

        var matched = document.Descendants().OfType<DomElement>().Where(element =>
        {
            Assert.True(matcher.TryMatch(element, selector, out var matches));
            Assert.Equal(matches, matcher.Matches(element, selector));
            return matches;
        });

        Assert.Equal(expected, string.Join(' ', matched.Select(element => element.Id)));
    }

    // An SVG <a> is a link through xlink:href as well as href. :link knew, and :any-link, which is every link,
    // only looked for href. The answers are Chromium's.
    [Theory]
    [InlineData(":link")]
    [InlineData(":any-link")]
    [InlineData(":-webkit-any-link")]
    public void An_Svg_Link_Is_One_Through_Either_Attribute(string selector)
    {
        var document = new DomDocument();
        var link = document.CreateElementNS("http://www.w3.org/2000/svg", "a");
        document.AppendChild(link);
        var matcher = new CssSelectorMatcher();

        Assert.False(matcher.Matches(link, selector));

        link.SetAttribute("href", "#");
        Assert.True(matcher.Matches(link, selector));

        link.SetAttributeNS(DomNamespaces.XLink, "xlink:href", "#");
        link.RemoveAttributeByQualifiedName("href");
        Assert.True(matcher.Matches(link, selector));
        Assert.False(matcher.Matches(link, $":not({selector})"));
    }

    // An SVG <a> is a link through an href in the XLink namespace, whatever its prefix. On an HTML element
    // `xlink:href` is an attribute like any other, which the parser puts in no namespace. It was looked up by that
    // name on every element, so an HTML <a> with nothing else was a link. The answers are Chromium's.
    [Theory]
    [InlineData(DomNamespaces.Svg, "a", DomNamespaces.XLink, "xlink:href", true)]
    [InlineData(DomNamespaces.Svg, "a", DomNamespaces.XLink, "l:href", true)]
    [InlineData(DomNamespaces.Svg, "a", null, "xlink:href", false)]
    [InlineData(DomNamespaces.Svg, "area", DomNamespaces.XLink, "xlink:href", false)]
    [InlineData(DomNamespaces.Html, "a", null, "xlink:href", false)]
    [InlineData(DomNamespaces.Html, "a", DomNamespaces.XLink, "xlink:href", false)]
    [InlineData(DomNamespaces.Html, "area", null, "xlink:href", false)]
    public void An_Xlink_Href_Makes_A_Link_Of_An_Svg_A_Alone(
        string elementNamespace, string name, string? attributeNamespace, string attribute, bool isLink)
    {
        var element = new DomDocument().CreateElementNS(elementNamespace, name);
        if (attributeNamespace is null)
            element.SetAttribute(attribute, "#");
        else
            element.SetAttributeNS(attributeNamespace, attribute, "#");
        var matcher = new CssSelectorMatcher(new ElementStateProvider { States = { [element] = CssElementState.Visited } });

        var matching = new[] { ":link", ":any-link", ":-webkit-any-link" }.Where(selector => matcher.Matches(element, selector));
        Assert.Equal(isLink ? ":link :any-link :-webkit-any-link" : "", string.Join(' ', matching));

        using (CssVisitedLinkMatching.Enter())
            Assert.Equal(isLink, matcher.Matches(element, ":visited"));
    }

    /// <summary>
    /// :disabled is HTML's "actually disabled", as Chromium matches it (measured): a disabled fieldset
    /// disables the controls and fieldsets in it except in its first legend, and a disabled optgroup its
    /// options; :enabled is the rest of the elements that can be disabled, and nothing else. A control in
    /// the first legend is a validation candidate again.
    /// </summary>
    [Fact]
    public void DisabledIsActuallyDisabled()
    {
        var document = new DomDocument();
        var body = document.CreateElement("body");
        document.AppendChild(body);

        DomElement Add(DomElement parent, string tag, string id, params string[] attributes)
        {
            var element = document.CreateElement(tag);
            element.SetAttribute("id", id);
            foreach (var attribute in attributes)
                element.SetAttribute(attribute, attribute == "disabled" || attribute == "required" ? string.Empty : attribute);
            parent.AppendChild(element);
            return element;
        }

        var select = Add(body, "select", "sel");
        var group = Add(select, "optgroup", "og", "disabled");
        Add(group, "option", "o1");
        Add(select, "option", "o2");
        var outer = Add(body, "fieldset", "outer", "disabled");
        var inner = Add(outer, "fieldset", "inner");
        Add(inner, "input", "deep");
        var legend = Add(outer, "legend", "first-legend");
        var inLegend = Add(legend, "fieldset", "inlegend");
        Add(inLegend, "input", "leg", "required");
        var second = Add(outer, "legend", "second-legend");
        Add(second, "input", "second");
        Add(body, "input", "plain");
        Add(body, "div", "div");

        var matcher = new CssSelectorMatcher();
        string Ids(string selector) =>
            string.Join(",", body.Descendants().OfType<DomElement>().Where(e => matcher.Matches(e, selector)).Select(e => e.GetAttribute("id")));

        Assert.Equal("og,o1,outer,inner,deep,second", Ids(":disabled"));
        Assert.Equal("sel,o2,inlegend,leg,plain", Ids(":enabled"));
        Assert.Equal("leg", Ids("input:invalid"));
    }

    private static (DomDocument Document, DomElement Form) NewForm()
    {
        var document = new DomDocument();
        var form = document.CreateElement("form");
        document.AppendChild(form);
        return (document, form);
    }

    private static DomElement Control(DomDocument document, DomElement form, string tag, params (string Name, string Value)[] attributes)
    {
        var control = document.CreateElement(tag);
        foreach (var (name, value) in attributes)
            control.SetAttribute(name, value);
        form.AppendChild(control);
        return control;
    }

    private sealed class ElementStateProvider : ICssSelectorStateProvider
    {
        public Dictionary<DomElement, CssElementState> States { get; } = new(ReferenceEqualityComparer.Instance);

        public Dictionary<DomElement, string> Values { get; } = new(ReferenceEqualityComparer.Instance);

        public Dictionary<DomElement, bool> Checked { get; } = new(ReferenceEqualityComparer.Instance);

        public bool? IsChecked(DomElement element) => Checked.TryGetValue(element, out var value) ? value : null;

        public CssElementState GetElementState(DomElement element) =>
            States.TryGetValue(element, out var state) ? state : CssElementState.None;

        public string? GetValue(DomElement element) => Values.TryGetValue(element, out var value) ? value : null;
    }

    private sealed class CountingUserActionStateProvider : ICssSelectorStateProvider
    {
        public int Questions { get; private set; }

        public CssUserActionState GetUserActionState(DomElement element)
        {
            Questions++;
            return CssUserActionState.None;
        }
    }

    private sealed class UserActionStateProvider(Dictionary<DomElement, CssUserActionState> states) : ICssSelectorStateProvider
    {
        public CssUserActionState GetUserActionState(DomElement element) =>
            states.TryGetValue(element, out var state) ? state : CssUserActionState.None;
    }
}
