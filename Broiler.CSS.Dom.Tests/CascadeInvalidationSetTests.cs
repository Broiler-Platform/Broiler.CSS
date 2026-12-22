using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What a stylesheet set can see of an element's attributes — multithreading item #14's second
/// half.
/// </summary>
/// <remarks>
/// The asymmetry these are written around: a set that says "affects" when it does not costs a
/// rebuild nobody needed, and a set that says "does not affect" when it does renders a stale page.
/// So every case that could plausibly be missed by a flat scan — a class named only inside
/// <c>:not()</c>, an attribute read only by <c>attr()</c> or by a pseudo-class, a selector reachable
/// only through a combinator, one buried in a conditional group — is asserted on the "affects" side,
/// and the elidable side is kept to what is demonstrably outside the sheet.
/// </remarks>
public class CascadeInvalidationSetTests
{
    private static CascadeInvalidationSet Set(params string[] css)
    {
        var parser = new CssParser();
        var sheets = new List<CssStyleSheet?>(css.Length);
        foreach (var text in css)
            sheets.Add(parser.ParseStyleSheet(text));

        return CascadeInvalidationSet.Build(sheets);
    }

    [Fact]
    public void An_attribute_no_selector_mentions_does_not_affect_style()
    {
        var set = Set(".a{color:red}div p{margin:0}");

        Assert.False(set.IsConservative);
        Assert.False(set.AffectsStyle("data-probe", null, "1"));
    }

    [Fact]
    public void An_attribute_a_selector_filters_on_does()
    {
        var set = Set("[data-k=\"3\"]{color:red}");

        Assert.True(set.AffectsStyle("data-k", "2", "3"));

        // The value is not modelled: `[data-k="3"]` and a write of `9` still says "affects". One
        // unnecessary rebuild, in the direction that cannot render the wrong page.
        Assert.True(set.AffectsStyle("data-k", "8", "9"));
    }

    // Its `|` does not make it one in a namespace, on which the set would give up.
    [Fact]
    public void An_attribute_compared_with_a_dash_match_does()
    {
        var set = Set("p[lang|=en]{color:red}");

        Assert.False(set.IsConservative);
        Assert.True(set.AffectsStyle("lang", "de", "en-US"));
        Assert.False(set.AffectsStyle("data-probe", null, "1"));
    }

    /// <summary>What is in which slot is decided by two attributes no selector has to mention.</summary>
    [Fact]
    public void The_attributes_that_put_an_element_into_a_slot_do_where_a_selector_asks_for_it()
    {
        var set = Set(".bar ::slotted(.note)::before{color:red}");

        Assert.False(set.IsConservative);
        Assert.True(set.AffectsStyle("slot", null, "tab"));
        Assert.True(set.AffectsStyle("name", "tab", "bar"));
        Assert.True(set.AffectsStyle("class", null, "note"));
        Assert.False(set.AffectsStyle("data-probe", null, "1"));
        Assert.False(Set(".note::before{color:red}").AffectsStyle("slot", null, "tab"));

        var parts = Set("x-tabs::PART(label):hover{color:red}");
        Assert.False(parts.IsConservative);
        Assert.True(parts.AffectsStyle("part", null, "label"));
        Assert.True(parts.AffectsStyle("exportparts", null, "label"));
        Assert.False(parts.AffectsStyle("slot", null, "tab"));

        // It looks outward from the host, and the host may be in a slot itself.
        Assert.True(Set(":host-context(.dark){color:red}").AffectsStyle("slot", null, "tab"));
    }

    [Fact]
    public void An_attribute_only_a_declaration_reads_does()
    {
        // attr() is the case with no selector to find: nothing in this sheet mentions data-label as
        // a filter, and a write to it still changes what the page renders.
        var set = Set("p::before{content:attr(data-label)}");

        Assert.True(set.AffectsStyle("data-label", null, "x"));
        Assert.False(set.AffectsStyle("data-other", null, "x"));
    }

    [Fact]
    public void An_attr_with_a_type_argument_is_read_the_same_way()
    {
        var set = Set("img{width:attr(data-w type(<length>), 100px)}");

        Assert.True(set.AffectsStyle("data-w", null, "40px"));
    }

    [Theory]
    // The selector tests an attribute that its text never names, which is what the scan used to miss:
    // a script disabling this button changed its style, and the set said it could not.
    [InlineData("button:disabled{color:red}", "disabled")]
    [InlineData("button:enabled{color:red}", "disabled")]
    [InlineData("input:checked{color:red}", "checked")]
    [InlineData("input:checked{color:red}", "type")]
    [InlineData("a:link{color:red}", "href")]
    [InlineData("a:link{color:red}", "xlink:href")]
    [InlineData("a:visited{color:red}", "href")]
    [InlineData("a:any-link{color:red}", "href")]
    [InlineData("a:any-link{color:red}", "xlink:href")]
    [InlineData("a:-webkit-any-link{color:red}", "href")]
    [InlineData("a:-webkit-any-link{color:red}", "xlink:href")]
    [InlineData("details:open{color:red}", "open")]
    [InlineData("p:lang(en){color:red}", "lang")]
    [InlineData("p:lang(en){color:red}", "xml:lang")]
    [InlineData("p:dir(rtl){color:red}", "dir")]
    [InlineData("input:required{color:red}", "required")]
    [InlineData("input:optional{color:red}", "required")]
    [InlineData("input:invalid{color:red}", "pattern")]
    [InlineData("form:valid{color:red}", "value")]
    [InlineData("input:user-invalid{color:red}", "minlength")]
    [InlineData("input:placeholder-shown{color:red}", "placeholder")]
    // The states a scripting host writes into the markup it hands the renderer.
    [InlineData("a:hover{color:red}", CssUserActionStateMarkup.AttributeName)]
    [InlineData("section:target{color:red}", CssElementStateMarkup.AttributeName)]
    // Wherever the pseudo-class is, and however it is written.
    [InlineData("fieldset:disabled legend + input{color:red}", "disabled")]
    [InlineData("p:has(> input:checked){color:red}", "checked")]
    [InlineData("li:nth-child(odd of :lang(en)){color:red}", "lang")]
    [InlineData("p:not(.a, :is(:dir(rtl))){color:red}", "dir")]
    [InlineData("INPUT:Disabled{color:red}", "disabled")]
    [InlineData("form{&:invalid{color:red}}", "required")]
    public void An_attribute_a_pseudo_class_tests_affects_style(string css, string attribute)
    {
        var set = Set(css);

        Assert.True(set.AffectsStyle(attribute, null, ""));

        // By name, that is, and not because the set gave up.
        Assert.False(set.IsConservative);
        Assert.False(set.AffectsStyle("data-probe", null, "1"));
    }

    [Theory]
    // These are answered from the tree, or by the selectors in their argument...
    [InlineData("li:first-child, li:nth-child(2n+1), p:empty, :root{color:red}")]
    [InlineData("p:is(h1, h2):not(h3):has(h4){color:red}")]
    [InlineData("p::before, p:after, ::selection, input::placeholder{color:red}")]
    // ...and these the same for every element: the matcher guesses that the first two match and
    // knows that the others do not. Nearly every real sheet has a vendor's pseudo-class in it, so
    // giving up the whole set over one would leave nothing to elide.
    [InlineData("p:-webkit-whatever, x-tabs:defined, input:-webkit-autofill, button:-moz-focusring, p:bogus{color:red}")]
    public void A_pseudo_class_no_attribute_decides_files_nothing(string css)
    {
        var set = Set(css);

        Assert.False(set.IsConservative);
        Assert.Equal(0, set.AttributeNameCount);
    }

    // For what no attribute decides, the style engine asks whether a pseudo-class is there at all.
    [Theory]
    [InlineData("p:empty{color:red}", true)]
    [InlineData("div:not(.a, :is(:EMPTY)) > p{color:red}", true)]
    [InlineData("@media print{p{&:empty{color:red}}}", true)]
    [InlineData("p:ch\\65 cked{color:red}", true)] // Conservative.
    [InlineData("p::empty, .empty, #empty, [empty], [a=':empty']{color:red}", false)]
    public void A_pseudo_class_is_filed_wherever_a_selector_names_it(string css, bool named) =>
        Assert.Equal(named, Set(css).NamesPseudoClass("empty"));

    /// <summary>
    /// What a pseudo-class files is a list kept beside the matcher's own code for it, so this asks the
    /// matcher. It writes attributes on small documents, one at a time, and notes each pseudo-class
    /// whose answer for any element changed: those are the attributes it has to have filed, and
    /// nothing it files may go unseen, or the documents no longer show what they are here to show.
    /// </summary>
    [Fact]
    public void Every_pseudo_class_files_exactly_the_attributes_that_change_the_matchers_answer()
    {
        const string interacted = "user-interacted user-edited";
        var names = CssSelectorMatcher.RecognizedPseudoClassNames
            .Concat(["-webkit-any", "matches", "any", "-moz-any", "-moz-focusring", "-ms-input-placeholder", "bogus"])
            .ToArray();
        var seen = names.ToDictionary(static name => name, static _ => new SortedSet<string>(StringComparer.Ordinal));

        // Each is what a control or another element is like when an attribute of it matters.
        ObserveWrites(names, seen, "p");
        ObserveWrites(names, seen, "a");
        ObserveWrites(names, seen, "svg:a");
        ObserveWrites(names, seen, "details");
        ObserveWrites(names, seen, "input", ("dir", "auto"));
        ObserveWrites(names, seen, "input", ("placeholder", "name"));
        ObserveWrites(names, seen, "input", (CssElementStateMarkup.AttributeName, interacted));
        ObserveWrites(names, seen, "input", (CssElementStateMarkup.AttributeName, interacted), ("required", ""));
        ObserveWrites(names, seen, "input", (CssElementStateMarkup.AttributeName, interacted), ("value", "abc"));
        ObserveWrites(names, seen, "input", (CssElementStateMarkup.AttributeName, interacted), ("value", "abc"), ("minlength", "9"));
        ObserveWrites(names, seen, "input", (CssElementStateMarkup.AttributeName, interacted), ("type", "number"), ("value", "5"));
        ObserveWrites(names, seen, "input", (CssElementStateMarkup.AttributeName, interacted), ("type", "checkbox"), ("required", ""), ("checked", ""));
        ObserveWrites(names, seen, "select", (CssElementStateMarkup.AttributeName, interacted), ("required", ""));
        ObserveWrites(names, seen, "input", ("type", "number"), ("value", "5"), ("min", "1"), ("max", "8"));
        ObserveWrites(names, seen, "input", ("type", "number"), ("value", "5"), ("min", "8"));
        ObserveWrites(names, seen, "input", ("type", "radio"), ("name", "x"));
        ObserveWrites(names, seen, "input", ("type", "radio"), ("name", "x"), ("form", ""));
        ObserveWrites(names, seen, "button");
        ObserveWrites(names, seen, "button", ("form", "x"));
        ObserveWrites(names, seen, "progress");
        ObserveWrites(names, seen, "video");

        foreach (var name in names)
        {
            var set = Set($"{Selector(name)}{{color:red}}");
            Assert.False(set.IsConservative, $":{name} gives up the whole set");
            Assert.All(seen[name], attribute =>
                Assert.True(set.AffectsStyle(attribute, null, ""), $"a write of {attribute} changes what :{name} matches"));

            Assert.Equal(seen[name], CssSelectorMatcher.AttributesReadBy(name)!.Order(StringComparer.Ordinal));
        }
    }

    // The attributes the pseudo-classes read, with values that make a difference to them, and some
    // that none of them reads.
    private static readonly (string Name, string[] Values)[] AttributeWrites =
    [
        ("type", ["text", "hidden", "checkbox"]), ("disabled", [""]), ("readonly", [""]), ("required", [""]),
        ("value", ["abc", "\u05D0"]), ("checked", [""]), ("selected", [""]), ("placeholder", ["name"]),
        ("pattern", ["x"]), ("min", ["9"]), ("max", ["1"]), ("minlength", ["9"]), ("maxlength", ["1"]),
        ("href", ["#"]), ("xlink:href", ["#"]), ("open", [""]), ("lang", ["en"]), ("xml:lang", ["en"]), ("dir", ["rtl"]),
        (CssUserActionStateMarkup.AttributeName, ["hover active focus focus-visible focus-within"]),
        (CssElementStateMarkup.AttributeName, ["target user-interacted user-edited popover-open modal indeterminate fullscreen"]),
        ("name", ["y"]), ("form", ["", "x"]), ("command", ["x"]), ("commandfor", ["x"]), ("muted", [""]),
        ("class", ["x"]), ("id", ["x"]), ("style", ["color:red"]), ("title", ["x"]), ("hidden", [""]),
        ("multiple", [""]), ("contenteditable", ["true"]), ("popover", [""]), ("data-probe", ["1"]),
    ];

    /// <summary>
    /// Writes every attribute on every element of a form holding a fieldset that holds
    /// <paramref name="subject"/> and a checked radio button of another form, and files in
    /// <paramref name="seen"/> each one under the pseudo-classes that then match other elements than before.
    /// </summary>
    private static void ObserveWrites(
        string[] names, Dictionary<string, SortedSet<string>> seen, string subject, params (string Name, string Value)[] attributes)
    {
        var document = new DomDocument();
        var form = document.CreateElement("form");
        var fieldset = document.CreateElement("fieldset");
        var element = subject.StartsWith("svg:", StringComparison.Ordinal)
            ? document.CreateElementNS(DomNamespaces.Svg, subject)
            : document.CreateElement(subject);
        var option = document.CreateElement("option");
        var radio = document.CreateElement("input");
        document.AppendChild(form);
        form.AppendChild(fieldset);
        fieldset.AppendChild(element);
        element.AppendChild(option);
        fieldset.AppendChild(radio);
        foreach (var (name, value) in new[] { ("type", "radio"), ("name", "x"), ("form", "x"), ("checked", "") })
            radio.SetAttribute(name, value);
        option.SetAttribute("value", "x");
        foreach (var (name, value) in attributes)
            element.SetAttribute(name, value);

        DomElement[] elements = [form, fieldset, element, option, radio];
        var selectors = Array.ConvertAll(names, Selector);
        var before = Answers(selectors, elements);
        foreach (var target in elements)
        {
            foreach (var (name, values) in AttributeWrites)
            {
                var original = target.GetAttribute(name);
                foreach (var value in values.Append(null).Where(value => value != original))
                {
                    Write(target, name, value);
                    var after = Answers(selectors, elements);
                    for (var i = 0; i < names.Length; i++)
                    {
                        if (after[i] != before[i])
                            seen[names[i]].Add(name);
                    }
                }

                Write(target, name, original);
            }
        }
    }

    private static void Write(DomElement element, string name, string? value)
    {
        if (value is null)
            element.RemoveAttributeByQualifiedName(name);
        else if (name.StartsWith("xml:", StringComparison.Ordinal))
            element.SetAttributeNS(DomNamespaces.Xml, name, value);
        else if (name.StartsWith("xlink:", StringComparison.Ordinal))
            element.SetAttributeNS(DomNamespaces.XLink, name, value);
        else
            element.SetAttribute(name, value);
    }

    /// <summary>
    /// Which of <paramref name="elements"/> each selector matches, one bit apiece: in the style every
    /// query answers from, and in a visited link's visited style, the only one <c>:visited</c> matches in.
    /// </summary>
    private static int[] Answers(string[] selectors, DomElement[] elements)
    {
        var matcher = new CssSelectorMatcher();
        var visited = new CssSelectorMatcher(new EveryLinkVisited());
        return Array.ConvertAll(selectors, selector =>
        {
            var answer = 0;
            foreach (var element in elements)
            {
                answer = (answer << 1) | (matcher.Matches(element, selector) ? 1 : 0);
                using (CssVisitedLinkMatching.Enter())
                    answer = (answer << 1) | (visited.Matches(element, selector) ? 1 : 0);
            }

            return answer;
        });
    }

    private static string Selector(string name) => ":" + name + name switch
    {
        "lang" => "(en)",
        "dir" => "(rtl)",
        "not" or "is" or "where" or "has" or "-webkit-any" or "matches" or "any" or "-moz-any" => "(option)",
        _ => name.StartsWith("nth-", StringComparison.Ordinal) ? "(1)" : string.Empty,
    };

    private sealed class EveryLinkVisited : ICssSelectorStateProvider
    {
        public CssUserActionState GetUserActionState(DomElement element) => CssUserActionStateMarkup.Read(element);

        public CssElementState GetElementState(DomElement element) => CssElementStateMarkup.Read(element) | CssElementState.Visited;
    }

    [Theory]
    // Every one of these is a class that changes what matches from somewhere other than the
    // subject compound, which is why the scan is flat rather than keyed on the subject.
    [InlineData(".target span{color:red}")]
    [InlineData("div.target > p{color:red}")]
    [InlineData(".target + p{color:red}")]
    [InlineData("p:not(.target){color:red}")]
    [InlineData("p:is(.target, .other){color:red}")]
    [InlineData("div:has(.target){color:red}")]
    [InlineData("@media screen{.target{color:red}}")]
    [InlineData("@supports (display:grid){@media print{.target{color:red}}}")]
    // Where the rules of an @scope apply is up to its prelude.
    [InlineData("@scope (.target){p{color:red}}")]
    [InlineData("@scope (main) to (.a, > .target){p{color:red}}")]
    [InlineData("@media print{div{@scope (&.target){color:red}}}")]
    public void A_class_named_anywhere_in_a_selector_affects_style(string css)
    {
        var set = Set(css);

        Assert.True(set.AffectsStyle("class", "", "target"));

        // By name, and not because the set gave up.
        Assert.False(set.IsConservative);
        Assert.False(set.AffectsStyle("class", "", "to"));
    }

    [Fact]
    public void The_prelude_of_a_scope_is_read_like_any_selector()
    {
        var set = Set("@scope (#main [data-k=\".x\"]:lang(en)) to (:empty){p{color:red}}");

        Assert.False(set.IsConservative);
        Assert.True(set.AffectsStyle("id", null, "main"));
        Assert.True(set.AffectsStyle("data-k", "2", "3"));
        Assert.True(set.AffectsStyle("lang", null, "en"));
        Assert.True(set.NamesPseudoClass("empty"));
        Assert.Equal(0, set.ClassNameCount);

        // What it cannot read makes it give up here too.
        Assert.True(Set("@scope (.a\\.b){p{color:red}}").IsConservative);
    }

    [Fact]
    public void A_class_write_is_answered_by_the_tokens_that_changed()
    {
        var set = Set(".styled{color:red}");

        Assert.True(set.AffectsStyle("class", "", "styled"));
        Assert.True(set.AffectsStyle("class", "styled", ""));
        Assert.False(set.AffectsStyle("class", "", "unstyled"));
        Assert.False(set.AffectsStyle("class", "unstyled", "other-unstyled"));

        // A token the sheet names but that both sides carry has not changed, so it cannot have
        // changed a match — the token diff is what makes this different from a name test.
        Assert.False(set.AffectsStyle("class", "styled a", "styled b"));

        // ...and reordering is not a change at all.
        Assert.False(set.AffectsStyle("class", "styled a", "a styled"));
    }

    // `[class*="btn"]` cannot be answered token by token, so it is asked about the whole value: without
    // that, adding "btn-primary" would look elidable. A null value is an element without the attribute.
    [Theory]
    [InlineData("[class*=\"btn\"]", "", "btn-primary", true)]
    [InlineData("[class*=\"btn\"]", "a btn", "btn-x b", false)]
    [InlineData("[class*='btn']", "a", null, false)]
    [InlineData("p[class^=icon-]", "icon-a b", "b icon-a", true)]
    [InlineData("p[class$=-on]", "is-on", "is-on a", true)]
    [InlineData("p[class~=a]", "a b", "b", true)]
    [InlineData("p[class|=en]", "en", "en-US", false)]
    [InlineData("p[class|=en]", "en", "english", true)]
    [InlineData("p[class=\"a b\"]", "a b", "b a", true)]
    [InlineData("p[class=A]", "a", "b", false)]
    [InlineData("p[CLASS=A i]", "a", "b", true)]
    // Bootstrap's: whether there is one at all.
    [InlineData("a:not([href]):not([class])", "a", "b", false)]
    [InlineData("a:not([href]):not([class])", "a", "", false)]
    [InlineData("a:not([href]):not([class])", null, "a", true)]
    [InlineData("a:not([href]):not([class])", "a", null, true)]
    // One that sees nothing does not hide another that does, nor a class.
    [InlineData("[class], [class*=b]", "a", "b", true)]
    [InlineData("[class], .b", "a", "b", true)]
    public void An_attribute_selector_on_class_is_asked_about_the_whole_value(
        string selector, string? oldValue, string? newValue, bool affected)
    {
        var set = Set(selector + "{color:red}");

        Assert.Equal(affected, set.AffectsStyle("class", oldValue, newValue));
        Assert.Equal(affected, set.AffectsStyle("class", newValue, oldValue));
    }

    [Theory]
    [InlineData("[class!=a]")]
    [InlineData("[class=a b]")]
    public void A_selector_on_class_the_matcher_cannot_read_counts_for_every_write(string selector) =>
        Assert.True(CssSelectorMatcher.ClassSelectorTellsApart(selector, "c", "d"));

    [Fact]
    public void An_attr_of_class_reads_the_whole_value()
    {
        var set = Set("p::before{content:attr(class)}[class]{color:red}");

        Assert.True(set.AffectsStyle("class", "a", "b"));
        Assert.Equal(1, set.AttributeNameCount);
        Assert.Equal(1, Set("[class]{color:red}").AttributeNameCount);
    }

    [Fact]
    public void An_id_write_is_answered_by_the_value()
    {
        var set = Set("#main{color:red}");

        Assert.True(set.AffectsStyle("id", null, "main"));
        Assert.True(set.AffectsStyle("id", "main", "other"));
        Assert.False(set.AffectsStyle("id", "other", "another"));
    }

    [Fact]
    public void Case_is_ignored_which_over_approximates_in_the_safe_direction()
    {
        var set = Set(".Row{color:red}[Data-K]{color:blue}");

        Assert.True(set.AffectsStyle("class", "", "row"));
        Assert.True(set.AffectsStyle("DATA-k", null, "1"));
    }

    [Theory]
    // Each of these is something the scanner does not model. The whole set goes conservative
    // rather than the one selector being dropped, because a dropped selector is a name missing
    // from the set and a missing name is a stale render.
    [InlineData(".a\\.b{color:red}")]
    [InlineData("[svg|href]{color:red}")]
    // The matcher reads both as `:checked`, so filing nothing for a name it cannot look up is not enough.
    [InlineData("input:ch\\65 cked{color:red}")]
    [InlineData("input:\\63 hecked{color:red}")]
    public void Anything_the_scanner_does_not_model_makes_the_whole_set_conservative(string css)
    {
        var set = Set(css);

        Assert.True(set.IsConservative);
        Assert.True(set.AffectsStyle("data-probe", null, "1"));
        Assert.True(set.AffectsStyle("class", "", "anything"));
    }

    [Theory]
    [InlineData("[unclosed{color:red}")]
    [InlineData("p[a=\"x{color:red}")]
    public void An_unbalanced_selector_never_reaches_the_scanner(string css)
    {
        // Worth pinning rather than assuming: the scanner has a branch for an unterminated `[` or
        // string, and it is unreachable through this parser — a rule whose selector does not close
        // is dropped, so there is no selector text to scan and nothing for the cascade to match
        // either. The guard stays because the scanner's contract is about the text it is handed,
        // not about who hands it over; this says what today's parser does with it.
        var sheet = new CssParser().ParseStyleSheet(css);
        Assert.Empty(sheet.Rules);

        var set = Set(css);
        Assert.False(set.IsConservative);
    }

    [Fact]
    public void An_attr_whose_argument_cannot_be_read_does_too()
    {
        var set = Set("p::before{content:attr()}");

        Assert.True(set.IsConservative);
    }

    [Fact]
    public void Quoted_text_files_nothing()
    {
        // The scan is flat, so a '.' or a '#' inside a string is the way it could file a class or an
        // id that does not exist. Filing junk is harmless for correctness and would quietly make
        // real writes non-elidable, which is exactly the kind of miss that never shows up as a bug.
        var set = Set("[title=\"a.b#c\"]{color:red}");

        Assert.False(set.IsConservative);
        Assert.Equal(0, set.ClassNameCount);
        Assert.Equal(0, set.IdCount);
        Assert.True(set.AffectsStyle("title", null, "x"));
    }

    [Fact]
    public void No_sheets_offered_is_not_no_sheets_exist()
    {
        Assert.True(CascadeInvalidationSet.Build(null).IsConservative);
        Assert.True(CascadeInvalidationSet.Build([]).IsConservative);
        Assert.True(CascadeInvalidationSet.Build([null]).IsConservative);
        Assert.True(CascadeInvalidationSet.Everything.AffectsStyle("data-probe", null, "1"));
    }

    [Fact]
    public void An_empty_sheet_is_scannable_and_names_nothing()
    {
        var set = Set(string.Empty);

        Assert.False(set.IsConservative);
        Assert.False(set.AffectsStyle("data-probe", null, "1"));
        Assert.False(set.AffectsStyle("class", "", "anything"));
    }

    [Fact]
    public void Every_sheet_in_the_set_is_scanned()
    {
        // The user-agent sheet and the author sheet are separate objects in the container, and a
        // set built from only one of them would elide writes the other can see.
        var set = Set("[hidden]{display:none}", ".author{color:red}");

        Assert.True(set.AffectsStyle("hidden", null, ""));
        Assert.True(set.AffectsStyle("class", "", "author"));
        Assert.False(set.AffectsStyle("data-probe", null, "1"));
    }

    [Fact]
    public void A_missing_attribute_name_is_never_elidable()
    {
        var set = Set(".a{color:red}");

        Assert.True(set.AffectsStyle(null, null, "1"));
        Assert.True(set.AffectsStyle("", null, "1"));
    }
}
