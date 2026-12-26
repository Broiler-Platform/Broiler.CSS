using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// Which <c>@property</c> rules are ignored, and which of their descriptors count (CSS Properties and Values API 1). A
/// rule needs a <c>syntax</c>, an <c>inherits</c>, and with any syntax but <c>*</c> an <c>initial-value</c>. That has
/// to be the same for every element, so it is no CSS-wide keyword and has no function that is substituted. An invalid
/// descriptor is dropped alone, and the one before it counts.
/// <para>
/// REGRESSION GUARD: every rule was registered. One without a <c>syntax</c> could stop its property from inheriting,
/// and one with <c>initial-value: var(--y)</c> gave it that text for its value.
/// </para>
/// </summary>
/// <remarks>The expected values are the ones Chromium 159 computes.</remarks>
public sealed class CssStyleEngineRegisteredPropertyTests
{
    // What AssertProperty finds with a rule that is ignored, and with one that registers no initial value.
    private const string Ignored = "7 8";
    private const string WithoutInitialValue = "7 7";

    private static string Rule(string initialValue, string syntax = "*", string inherits = "false") =>
        $"@property --r {{ syntax: \"{syntax}\"; inherits: {inherits}; {initialValue} }} ";

    /// <summary>
    /// The value of <paramref name="property"/> on a <c>p</c>, to the renderer and to a script. The <c>p</c> is in a
    /// teal <c>div</c> with the style <paramref name="parentStyle"/>.
    /// </summary>
    private static string? ValueOf(string property, string parentStyle, params string[] sheets)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        var div = document.CreateElement("div");
        div.SetAttribute("style", "color: teal; " + parentStyle);
        html.AppendChild(div);
        var paragraph = document.CreateElement("p");
        div.AppendChild(paragraph);

        var engine = new CssStyleEngine();
        foreach (var sheet in sheets)
            engine.AddStyleSheet(new CssParser().ParseStyleSheet(sheet));

        var computed = engine.GetComputedStyle(paragraph).GetPropertyValue(property);
        Assert.Equal(computed, engine.GetCascadedStyle(paragraph).GetValueOrDefault(property, computed));
        return computed;
    }

    /// <summary>
    /// Asserts what <c>var(--r, 7)</c> is with the <paramref name="sheets"/>, first on an element without a
    /// <c>--r</c>, and then on one whose parent has <c>--r: 8</c>. The second is 8 if the property inherits, as it
    /// does if no rule registers it.
    /// </summary>
    private static void AssertProperty(string expected, params string[] sheets)
    {
        sheets = ["p { --b: var(--r, 7) } ", .. sheets];
        Assert.Equal(expected, ValueOf("--b", "", sheets) + " " + ValueOf("--b", "--r: 8", sheets));
    }

    // ---- What a rule needs --------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("initial-value: 1")]
    [InlineData("syntax: \"*\"")]
    [InlineData("inherits: false")]
    [InlineData("inherits: false; initial-value: 1")]
    [InlineData("syntax: \"*\"; initial-value: 1")]
    [InlineData("syntax: \"<length>\"; inherits: false")]
    [InlineData("syntax: \"<length>\"; inherits: true")]
    [InlineData("syntax: \"a\"; inherits: false")]
    [InlineData("syntax: \"*\"; syntax: \"a\"; inherits: false")]
    [InlineData("--syntax: \"*\"; inherits: false; initial-value: 1")]
    public void A_Rule_That_Lacks_Something_Is_Ignored(string descriptors)
    {
        var rule = $"@property --r {{ {descriptors} }} ";
        AssertProperty(Ignored, rule);
        AssertProperty("5 5", Rule("initial-value: 5") + rule);
        AssertProperty("5 5", rule + Rule("initial-value: 5"));
    }

    /// <summary>Such a property can do without an initial value, and takes anything for one.</summary>
    [Theory]
    [InlineData("\"*\"")]
    [InlineData("'*'")]
    [InlineData("\" * \"")]
    [InlineData("\"\\2a\"")]
    [InlineData("\"\\*\"")]
    [InlineData("\"\\9 *\\a\"")]
    [InlineData("\"\\\n*\\\r\n\\\f\"")]
    [InlineData("/**/\"*\"/**/")]
    public void The_Universal_Syntax_Is_An_Asterisk(string syntax)
    {
        var rule = $"@property --r {{ syntax: {syntax}; inherits: false; ";
        AssertProperty(WithoutInitialValue, rule + "}");
        AssertProperty("1px,a 1px,a", rule + "initial-value: 1px,a }");
    }

    // These are all that Chromium knows.
    [Theory]
    [InlineData("angle")]
    [InlineData("color")]
    [InlineData("custom-ident")]
    [InlineData("image")]
    [InlineData("integer")]
    [InlineData("length")]
    [InlineData("length-percentage")]
    [InlineData("number")]
    [InlineData("percentage")]
    [InlineData("resolution")]
    [InlineData("string")]
    [InlineData("time")]
    [InlineData("transform-function")]
    [InlineData("transform-list", false)]
    [InlineData("url")]
    public void A_Syntax_Can_Name_A_Type(string name, bool canBeList = true)
    {
        AssertSyntax(true, $"<{name}>|a");
        AssertSyntax(true, $" a | <{name}> ");
        AssertSyntax(canBeList, $"<{name}>+ | a");
        AssertSyntax(canBeList, $"a|<{name}>#");

        AssertSyntax(false, $"<{name.ToUpperInvariant()}> | a");
        AssertSyntax(false, $"< {name}> | a");
        AssertSyntax(false, $"<{name} > | a");
        AssertSyntax(false, $"<{name}s> | a");
        AssertSyntax(false, $"<{name} | a");
    }

    [Theory]
    [InlineData("a")]
    [InlineData(" a ")]
    [InlineData("\\9 a\\a ")]
    [InlineData("a+")]
    [InlineData("a#")]
    [InlineData("b|a")]
    [InlineData("b | a | c")]
    [InlineData("b# | a+")]
    [InlineData("a | a")]
    [InlineData("A | _ | \u00e4 | b-1- | a")]
    // An escape in the string is one for the string first. With two backslashes it is in the syntax.
    [InlineData("\\61")]
    [InlineData("\\\\61")]
    [InlineData("\\3c length> | a")]
    [InlineData("<len\\\ngth> | a")]
    [InlineData("<\\\r\nlen\\\rgth\\\f> | a")]
    [InlineData("\\\\31 | a")]
    [InlineData("\\\\|\\\\+\\\\ + | a")]
    [InlineData("a | b\\\\")]
    // Only as a whole is it a keyword.
    [InlineData("none | auto | initial-letter | a")]
    [InlineData("<custom-ident>")]
    [InlineData("<custom-ident>#")]
    public void A_Syntax_Can_Name_Identifiers(string syntax) => AssertSyntax(true, syntax);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("<nope>")]
    [InlineData("<a>")]
    [InlineData("<>")]
    [InlineData("<<length>>")]
    [InlineData("length>")]
    [InlineData("<\\\\6c ength>")]
    [InlineData("'*'")]
    // The asterisk stands alone.
    [InlineData("**")]
    [InlineData("* *")]
    [InlineData("*+")]
    [InlineData("* | a")]
    [InlineData("a | *")]
    [InlineData("\\a0 *")]
    [InlineData("\\b *")]
    [InlineData("\\0 *")]
    // One + or #, and that right behind the component
    [InlineData("+")]
    [InlineData("a +")]
    [InlineData("a++")]
    [InlineData("<length> #")]
    [InlineData("<length>+#")]
    [InlineData("<length>*")]
    [InlineData("<length>?")]
    [InlineData("<length>{2}")]
    // A | between two components
    [InlineData("|")]
    [InlineData("| a")]
    [InlineData("a |")]
    [InlineData("a || a")]
    [InlineData("a && a")]
    [InlineData("a, a")]
    [InlineData("a a")]
    [InlineData("a<length>")]
    [InlineData("<length>a")]
    // What is no identifier, or none that a value can have
    [InlineData("1")]
    [InlineData("1a")]
    [InlineData("-a")]
    [InlineData("--a")]
    [InlineData("a.b")]
    [InlineData("(a)")]
    [InlineData("a()")]
    [InlineData("/**/a")]
    [InlineData("a/**/")]
    [InlineData("a | \\\\\\a b")]
    [InlineData("initial")]
    [InlineData("a | inherit")]
    [InlineData("a|unset|b")]
    [InlineData("revert+")]
    [InlineData("revert-layer")]
    [InlineData("revert-rule")]
    [InlineData("default")]
    [InlineData("INHERIT")]
    [InlineData("Default")]
    [InlineData("\\\\69nherit")]
    public void No_Other_Syntax_Is_Valid(string syntax) => AssertSyntax(false, syntax);

    // It has to be one string, and nothing else.
    [Theory]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("a")]
    [InlineData("<length>")]
    [InlineData("inherit")]
    [InlineData("\"a\" \"a\"")]
    [InlineData("\"a\" a")]
    [InlineData("(\"a\")")]
    [InlineData("{\"a\"}")]
    [InlineData("url(\"a\")")]
    [InlineData("var(--y)")]
    [InlineData("var(--y, \"a\")")]
    public void A_Syntax_Is_A_String(string value) => AssertSyntaxDescriptor(false, value);

    // The parser closes every string. Only a rule that does not come from it can have this.
    [Fact]
    public void A_Quote_Alone_Is_No_String() => Assert.Null(PropertySyntax.Read("\""));

    /// <summary>
    /// Asserts whether <paramref name="syntax"/> is valid once it is in quotes. One that is has to allow the value
    /// <c>a</c>.
    /// </summary>
    private static void AssertSyntax(bool isValid, string syntax) => AssertSyntaxDescriptor(isValid, $"\"{syntax}\"");

    private static void AssertSyntaxDescriptor(bool isValid, string value)
    {
        const string others = "inherits: false; initial-value: a;";
        AssertProperty(isValid ? "a a" : Ignored, $"@property --r {{ syntax: {value}; {others} }}");

        // Behind another one it counts if it is valid, and then the rule lacks an initial value.
        AssertProperty(isValid ? Ignored : WithoutInitialValue, $"@property --r {{ syntax: '*'; syntax: {value}; inherits: false }}");
        AssertProperty(WithoutInitialValue, $"@property --r {{ syntax: {value}; syntax: '*'; inherits: false }}");
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("\\74 rue", true)]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("f\\61lse", false)]
    [InlineData("/**/false/**/", false)]
    public void A_Property_Inherits_Or_It_Does_Not(string value, bool inherits)
    {
        var expected = inherits ? "1 8" : "1 1";
        AssertProperty(expected, Rule("initial-value: 1", inherits: value));
        AssertProperty(expected, Rule("initial-value: 1", inherits: "true; inherits: " + value));
        AssertProperty(expected, Rule("initial-value: 1", inherits: "false; inherits: " + value));
        AssertProperty(inherits ? "1 1" : "1 8", Rule("initial-value: 1", inherits: $"{value}; inherits: {!inherits}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("maybe")]
    [InlineData("0")]
    [InlineData("no")]
    [InlineData("falsely")]
    [InlineData("-false")]
    [InlineData("\"false\"")]
    [InlineData("(false)")]
    [InlineData("false()")]
    [InlineData("false false")]
    [InlineData("false, true")]
    [InlineData("initial")]
    [InlineData("inherit")]
    [InlineData("var(--y)")]
    [InlineData("var(--y, false)")]
    public void Anything_Else_Says_Nothing_About_That(string value)
    {
        AssertProperty(Ignored, Rule("initial-value: 1", inherits: value));
        AssertProperty("1 1", Rule("initial-value: 1", inherits: "false; inherits: " + value));
        AssertProperty("1 8", Rule("initial-value: 1", inherits: "true; inherits: " + value));
        AssertProperty("1 1", Rule("initial-value: 1", inherits: value + "; inherits: false"));
    }

    // No descriptor can be important. One that is, is dropped alone, whatever it says.
    [Theory]
    [InlineData("syntax: \"*\" !important; inherits: false; initial-value: 1", Ignored)]
    [InlineData("syntax: \"*\"; syntax: \"a\" !important; inherits: false", WithoutInitialValue)]
    [InlineData("syntax: \"*\"; inherits: false !important; initial-value: 1", Ignored)]
    [InlineData("syntax: \"*\"; inherits: false; inherits: true !important; initial-value: 1", "1 1")]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: 1!IMPORTANT", WithoutInitialValue)]
    [InlineData("syntax: \"a\"; inherits: false; initial-value: a ! important", Ignored)]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: 1; initial-value: 2 !important", "1 1")]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: 1; initial-value: inherit !important", "1 1")]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: 1; initial-value: var(--y) !important", "1 1")]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: inherit; initial-value: 1 !important", Ignored)]
    // In brackets or with an escape it is a part of the value.
    [InlineData("syntax: \"*\"; inherits: false; initial-value: (1 !important)", "(1 !important) (1 !important)")]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: a\\!important", "a\\!important a\\!important")]
    public void A_Descriptor_With_Important_Is_Dropped_Alone(string descriptors, string expected) =>
        AssertProperty(expected, $"@property --r {{ {descriptors} }}");

    // ---- The initial value ---------------------------------------------------

    [Theory]
    [InlineData("initial")]
    [InlineData("inherit")]
    [InlineData("unset")]
    [InlineData("revert")]
    [InlineData("revert-layer")]
    [InlineData("revert-rule")]
    [InlineData("INHERIT")]
    [InlineData("Revert-Rule")]
    [InlineData("\\69nherit")]
    [InlineData("un\\73 et")]
    [InlineData("/**/inherit/**/")]
    public void A_Rule_With_A_Css_Wide_Keyword_For_An_Initial_Value_Is_Ignored(string keyword)
    {
        var descriptor = $"initial-value: {keyword};";
        AssertProperty(Ignored, Rule(descriptor));
        AssertProperty(Ignored, Rule(descriptor, "<custom-ident>"));
        AssertProperty(Ignored, Rule("initial-value: 1;" + descriptor));
        AssertProperty(Ignored, Rule(descriptor + "initial-value: var(x)"));
        AssertProperty("1 1", Rule(descriptor + "initial-value: 1"));
        AssertProperty("5 5", Rule("initial-value: 5") + Rule(descriptor, inherits: "true"));
        AssertProperty("5 5", Rule(descriptor, inherits: "true") + Rule("initial-value: 5"));
    }

    [Theory]
    [InlineData("default")]
    [InlineData("none")]
    [InlineData("inherit 1")]
    [InlineData("inherit inherit")]
    [InlineData("inherit,")]
    [InlineData("\"inherit\"")]
    [InlineData("(inherit)")]
    [InlineData("{inherit}")]
    [InlineData("inherit()")]
    [InlineData("inherit-x")]
    [InlineData("-inherit")]
    [InlineData("--inherit")]
    [InlineData("\\ inherit")]
    [InlineData("#inherit")]
    public void What_Only_Has_The_Text_Of_A_Keyword_Is_An_Initial_Value(string value)
    {
        AssertProperty($"{value} {value}", Rule($"initial-value: {value}"));
        AssertProperty($"{value} {value}", Rule($"initial-value: inherit; initial-value: {value}"));
    }

    /// <summary>That is another thing than none: a <c>var()</c> does not use its fallback. No type allows it.</summary>
    [Theory]
    [InlineData("initial-value:")]
    [InlineData("initial-value: ;")]
    [InlineData("initial-value: /**/;")]
    [InlineData("initial-value: 1; initial-value:")]
    [InlineData("initial-value: inherit; initial-value:; initial-value: var(x)")]
    public void An_Initial_Value_Can_Be_Empty(string initialValue)
    {
        AssertProperty(" ", Rule(initialValue));
        AssertProperty(" 8", Rule(initialValue, inherits: "true"));
        AssertProperty(Ignored, Rule(initialValue, "<integer>"));
        AssertProperty("5 5", Rule("initial-value: 5") + Rule(initialValue, "<integer>"));
        Assert.Equal("teal", ValueOf("color", "", Rule(initialValue) + "p { color: green; color: var(--r, blue) }"));
    }

    // The next quote starts another string, up to the end of the sheet, and closes nothing.
    [Theory]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: 1; initial-value: \"a\nb\"", "1 1")]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: \"a\nb\"", WithoutInitialValue)]
    [InlineData("syntax: \"a\"; inherits: false; initial-value: \"a\nb\"", Ignored)]
    [InlineData("syntax: \"*\"; inherits: false; initial-value: 1; syntax: \"a\nb\"", "1 1")]
    [InlineData("inherits: false; initial-value: 1; syntax: \"*\n\"", Ignored)]
    public void A_Descriptor_With_A_Broken_String_Is_Dropped_Alone(string descriptors, string expected) =>
        AssertProperty(expected, $"@property --r {{ {descriptors} }}");

    [Theory]
    [InlineData("var(--y)")]
    [InlineData("var( --y )")]
    [InlineData("VAR(--y)")]
    [InlineData("v\\61r(--y)")]
    [InlineData("var(--y, 1)")]
    [InlineData("var(--y,)")]
    [InlineData("env(x)")]
    [InlineData("env(x, 1)")]
    [InlineData("env(x 1 2)")]
    // Its value is known, and the same for every element, but Chromium makes no exception.
    [InlineData("env(safe-area-inset-top)")]
    // Wherever it is
    [InlineData("1 var(--y)")]
    [InlineData("\"a\" var(--y) 1")]
    [InlineData("calc(1px + var(--y))")]
    [InlineData("f(1, [env(x)])")]
    [InlineData("{ a: var(--y) }")]
    [InlineData("url(\"a\" var(--y))")]
    [InlineData("# var(--y)")]
    [InlineData("#a env(x)")]
    [InlineData("#var(var(--y))")]
    // Browsers substitute these as well.
    [InlineData("attr(x)")]
    [InlineData("ATTR( \\--x )")]
    [InlineData("\\61ttr(data-x,)")]
    [InlineData("attr(x, {a;b} (;) \"!\", 2)")]
    [InlineData("attr(x px, attr(y))")]
    [InlineData("attr(x %)")]
    [InlineData("attr(x raw-string, 1)")]
    [InlineData("attr(x em , 1)")]
    [InlineData("attr(x type( * ))")]
    [InlineData("attr(x TYPE( <length>+ | auto ), 1px)")]
    [InlineData("calc(1px + attr(x px))")]
    [InlineData("if(else: 1)")]
    [InlineData("IF( \\65lse :; )")]
    [InlineData("if(else: 1; else: 2)")]
    [InlineData("if(style(--x: \"):\"): a:b; (a;b) or foo(!): {a;b} c; else: 3;)")]
    [InlineData("if((a) and (b) AND (else): 1)")]
    [InlineData("if(not supports(a: b): if(else: 1))")]
    [InlineData("if(a\\:b(c): 1)")]
    [InlineData("{ a: if(else: 1) }")]
    [InlineData("--f()")]
    [InlineData("\\--F( 1, a b, (;), [!] )")]
    [InlineData("--f(, 1)")]
    [InlineData("--f({,a,,b,}, {(;)},{ {!} })")]
    [InlineData("--f([{a} b])")]
    [InlineData("---1(--g(), {--g()})")]
    [InlineData("1 --f()()")]
    public void A_Rule_With_A_Function_In_Its_Initial_Value_Is_Ignored(string value)
    {
        var function = $"initial-value: {value};";
        AssertProperty(Ignored, Rule(function));
        AssertProperty(Ignored, Rule(function, "<integer>"));

        // The last descriptor counts, and no other takes its place if that makes the rule invalid.
        AssertProperty(Ignored, Rule("initial-value: 1;" + function));
        AssertProperty(Ignored, Rule("initial-value: 1;" + function, "<integer>"));
        AssertProperty("1 1", Rule(function + "initial-value: 1"));

        // Another rule for the property counts, whichever comes first, and that with all it says.
        AssertProperty("5 5", Rule("initial-value: 5") + Rule(function, inherits: "true"));
        AssertProperty("5 8", Rule("initial-value: 5", inherits: "true") + Rule(function));
        AssertProperty("5 5", Rule(function, inherits: "true") + Rule("initial-value: 5"));
        AssertProperty(WithoutInitialValue, Rule("") + Rule(function, inherits: "true"));
    }

    [Theory]
    [InlineData("var()")]
    [InlineData("var(x)")]
    [InlineData("var(--)")]
    [InlineData("var(--y z)")]
    [InlineData("var(1, 2)")]
    [InlineData("env()")]
    [InlineData("env(1px)")]
    [InlineData("env(x -1)")]
    [InlineData("[var(x)]")]
    [InlineData("var(--y, var(x))")]
    // One is enough, beside any that are not.
    [InlineData("var(--y) var(x)")]
    [InlineData("env(x) f(env(1px))")]
    // An attribute, what its value is to be, and a fallback
    [InlineData("attr()")]
    [InlineData("attr(\"x\")")]
    [InlineData("attr(1x)")]
    [InlineData("attr(-)")]
    [InlineData("attr(n|x)")]
    [InlineData("attr(x 1)")]
    [InlineData("attr(x -)")]
    [InlineData("attr(x px px)")]
    [InlineData("attr(x % , 1)")]
    [InlineData("attr(x number )")]
    [InlineData("attr(x raw-string , 1)")]
    [InlineData("attr(x type())")]
    [InlineData("attr(x type (*))")]
    [InlineData("attr(x type(*) px)")]
    [InlineData("attr(x type(\"*\"))")]
    [InlineData("attr(x type(<nope>))")]
    [InlineData("attr(x type(a | <url>))")]
    [InlineData("attr(x, ;)")]
    [InlineData("attr(x, a !)")]
    [InlineData("attr(x, attr())")]
    [InlineData("attr(x) attr()")]
    // Branches of a condition and a value
    [InlineData("if()")]
    [InlineData("if(else)")]
    [InlineData("if((a))")]
    [InlineData("if(:)")]
    [InlineData("if(: 1)")]
    [InlineData("if(a: 1)")]
    [InlineData("if(1: 1)")]
    [InlineData("if([a]: 1)")]
    [InlineData("if(else else: 1)")]
    [InlineData("if(not else: 1)")]
    [InlineData("if((a) (b): 1)")]
    [InlineData("if((a) and(b): 1)")]
    [InlineData("if((a) and not (b): 1)")]
    [InlineData("if((a) and (b) or (c): 1)")]
    [InlineData("if(else: !)")]
    [InlineData("if(else: 1;;)")]
    [InlineData("if(;else: 1)")]
    [InlineData("if(else: 1; a: 2)")]
    [InlineData("if(else: 1; (a))")]
    [InlineData("if(else: if())")]
    [InlineData("if(else: 1, var(x))")]
    // Arguments that are not empty, and a block only for a whole one
    [InlineData("--f(,)")]
    [InlineData("--f(1, )")]
    [InlineData("--f(1,,2)")]
    [InlineData("--f(1;2)")]
    [InlineData("--f(1 !)")]
    [InlineData("--f({})")]
    [InlineData("--f(1, { })")]
    [InlineData("--f({a;b})")]
    [InlineData("--f({!})")]
    [InlineData("--f({a} b)")]
    [InlineData("--f(a {b})")]
    [InlineData("--f({a}{b})")]
    [InlineData("--f(--g(,))")]
    // Any url that is broken, too
    [InlineData("url(a b)")]
    [InlineData("--f({a}) url(a b)")]
    [InlineData("url(attr(x))")]
    [InlineData("url(var(--y))")]
    [InlineData("f(url(a(b)))")]
    public void A_Malformed_Function_Invalidates_Only_Its_Own_Descriptor(string value)
    {
        var malformed = $"initial-value: {value};";
        AssertProperty(WithoutInitialValue, Rule(malformed));
        AssertProperty("1 1", Rule("initial-value: 1;" + malformed));
        AssertProperty("1 1", Rule(malformed + "initial-value: 1"));
        AssertProperty("2 2", Rule("initial-value: 1; initial-value: 2;" + malformed + malformed));

        // The rule counts, and replaces the one before it.
        AssertProperty(WithoutInitialValue, Rule("initial-value: 5") + Rule(malformed));
        AssertProperty("7 8", Rule("initial-value: 5") + Rule(malformed, inherits: "true"));

        // Unless what is left of it has a function that is not malformed.
        AssertProperty(Ignored, Rule("initial-value: var(--y);" + malformed));
        AssertProperty(Ignored, Rule(malformed + "initial-value: env(x)"));
        AssertProperty("5 5", Rule("initial-value: 5") + Rule("initial-value: var(--y);" + malformed));
    }

    // Only a property with the syntax * can do without an initial value.
    [Theory]
    [InlineData("var(x)")]
    [InlineData("env(1px)")]
    [InlineData("var(--y) var(x)")]
    [InlineData("attr()")]
    [InlineData("if(else)")]
    [InlineData("--f(,)")]
    [InlineData("url(a b)")]
    public void A_Rule_With_A_Type_And_Only_Malformed_Initial_Values_Is_Ignored(string value)
    {
        var malformed = $"initial-value: {value};";
        AssertProperty(Ignored, Rule(malformed, "<integer>"));
        AssertProperty(Ignored, Rule(malformed + malformed, "<integer>"));
        AssertProperty("5 5", Rule("initial-value: 5", "<integer>") + Rule(malformed, "<integer>", "true"));
        AssertProperty("1 1", Rule("initial-value: 1;" + malformed, "<integer>"));
    }

    // What only looks like one is a value like any other.
    [Theory]
    [InlineData("\"var(--y)\"")]
    [InlineData("'env(x)'")]
    [InlineData("\"var(x)\"")]
    [InlineData("\"a\\\"var(--y)\"")]
    [InlineData("url(\"var(--y)\")")]
    [InlineData("myvar(--y)")]
    [InlineData("var-x(--y)")]
    [InlineData("var (--y)")]
    [InlineData("var")]
    [InlineData("#var(--y)")]
    [InlineData("#var(y)")]
    [InlineData("@env(x, 1)")]
    [InlineData(@"#\76 ar(--y)")]
    [InlineData("\"attr(x)\"")]
    [InlineData("'--f(,)'")]
    [InlineData("url(\"if(else: 1)\")")]
    [InlineData("my-attr(x)")]
    [InlineData("attr-x()")]
    [InlineData("attr (x)")]
    [InlineData("attr")]
    [InlineData("if-x(else: 1)")]
    [InlineData("if (else: 1)")]
    [InlineData("a--f()")]
    [InlineData("1--f(,)")]
    [InlineData("-f()")]
    [InlineData("--()")]
    [InlineData("--f ()")]
    [InlineData("--f")]
    // The name of a hash or an at-keyword is not that of a function.
    [InlineData("#--f()")]
    [InlineData("@--f()")]
    [InlineData("@attr()")]
    public void The_Mere_Text_Of_A_Function_Is_An_Initial_Value(string value)
    {
        AssertProperty($"{value} {value}", Rule($"initial-value: {value}"));
        AssertProperty($"{value} {value}", Rule("initial-value: 5") + Rule($"initial-value: 1; initial-value: {value}"));
    }

    // One with a # or an @ in front of it is of no type, so only the syntax * allows it.
    [Theory]
    [InlineData("#var(--y)")]
    [InlineData("#var(y)")]
    [InlineData("@env(x, 1)")]
    [InlineData("f(1, [#var(--y)])")]
    public void What_Is_No_Function_Behind_A_Hash_Is_Of_No_Type(string value)
    {
        var untyped = $"initial-value: {value};";
        AssertProperty(Ignored, Rule(untyped, "<integer>"));
        AssertProperty(Ignored, Rule(untyped, "<color>"));
        AssertProperty(Ignored, Rule("initial-value: 1;" + untyped, "<integer>"));
        AssertProperty("1 1", Rule(untyped + "initial-value: 1", "<integer>"));
        AssertProperty("5 5", Rule("initial-value: 5", "<integer>") + Rule(untyped, "<integer>", "true"));
    }

    // The hash of a color is of one, also beside the mere text of a function.
    [Fact]
    public void A_Rule_With_A_Type_Can_Have_A_Hash() =>
        Assert.NotEqual("7", ValueOf("--b", "",
            Rule("initial-value: linear-gradient(#00f, red), url(\"var(x).png\")", "<image>#") + "p { --b: var(--r, 7) }"));

    /// <summary>All of this is for an initial value alone. A declaration is read for what the engine substitutes.</summary>
    [Fact]
    public void A_Declaration_Is_Asked_About_Var_And_Env_Alone()
    {
        foreach (var value in new[] { "attr()", "if()", "--f(,)", "1 f(attr(1))", "url(a b)", "\"a\nb\"" })
            Assert.Equal(Substitutions.None, SubstitutionSyntax.Check(value));

        Assert.Equal(Substitutions.Valid, SubstitutionSyntax.Check("var(--y) attr()"));
        Assert.Equal(Substitutions.CustomOnly, SubstitutionSyntax.Check("#var(--y)"));
    }

    // The text of the function became the color, in place of what is inherited and of the fallback.
    [Theory]
    [InlineData("initial-value: var(--y)", "color: var(--r)", "teal")]
    [InlineData("initial-value: var(--y)", "color: var(--r, blue)", "blue")]
    [InlineData("initial-value: env(x)", "color: var(--r)", "teal")]
    [InlineData("initial-value: env(x)", "color: var(--r, blue)", "blue")]
    [InlineData("initial-value: var(x)", "color: var(--r)", "teal")]
    [InlineData("initial-value: var(x)", "color: var(--r, blue)", "blue")]
    [InlineData("initial-value: red; initial-value: var(x)", "color: var(--r, blue)", "red")]
    [InlineData("initial-value: red; initial-value: var(--y)", "color: var(--r, blue)", "blue")]
    // Even if there is something to substitute it with
    [InlineData("initial-value: var(--y)", "--y: red; color: var(--r, blue)", "blue")]
    public void A_Color_Is_Not_The_Text_Of_A_Function(string initialValue, string style, string expected) =>
        Assert.Equal(expected, ValueOf("color", "", Rule(initialValue) + $"p {{ color: green; {style} }}"));

    // The rule under test stands for the *. It is in a group or in a sheet of its own.
    [Theory]
    [InlineData("@media all { * }")]
    [InlineData("@layer l { * }")]
    [InlineData("@supports (order: 1) { @media all { * } }")]
    [InlineData("*")]
    public void An_Ignored_Rule_Leaves_One_In_Another_Place_Alone(string group)
    {
        var ignored = group.Replace("*", Rule("initial-value: var(--y)", inherits: "true"));
        AssertProperty(Ignored, ignored);
        AssertProperty("5 5", Rule("initial-value: 5"), ignored);
        AssertProperty("5 5", ignored, Rule("initial-value: 5"));
    }

    // The end of the sheet closes what is open there.
    [Theory]
    [InlineData("initial-value: var(--y", Ignored)]
    [InlineData("initial-value: 1; initial-value: [env(x", Ignored)]
    [InlineData("initial-value: var(--y, \"a", Ignored)]
    [InlineData("initial-value: var(x", WithoutInitialValue)]
    [InlineData("initial-value: 1; initial-value: var(x", "1 1")]
    [InlineData("initial-value: 'var(--y)", "'var(--y) 'var(--y)")]
    [InlineData("initial-value: attr(x type(<length>", Ignored)]
    [InlineData("initial-value: attr(x type(<length", WithoutInitialValue)]
    [InlineData("initial-value: attr(x px, 'a", Ignored)]
    [InlineData("initial-value: attr(", WithoutInitialValue)]
    [InlineData("initial-value: if(else:", Ignored)]
    [InlineData("initial-value: if(else", WithoutInitialValue)]
    [InlineData("initial-value: if(style(--x: 1", WithoutInitialValue)]
    [InlineData("initial-value: if((a): 1;", Ignored)]
    [InlineData("initial-value: if((a): 1; (b", WithoutInitialValue)]
    [InlineData("initial-value: --f(", Ignored)]
    [InlineData("initial-value: --f({a", Ignored)]
    [InlineData("initial-value: --f(1,", WithoutInitialValue)]
    [InlineData("initial-value: 1; initial-value: 2 !important", "1 1")]
    [InlineData("initial-value: 1; initial-value: inherit", Ignored)]
    [InlineData("initial-value: 1; initial-value:", " ")]
    [InlineData("syntax: '", WithoutInitialValue)]
    [InlineData("syntax: 'a", Ignored)]
    [InlineData("initial-value: 1; inherits: tru\\65", "1 8")]
    public void The_End_Of_The_Sheet_Closes_What_Is_Open(string descriptors, string expected) =>
        AssertProperty(expected, $"@property --r {{ syntax: \"*\"; inherits: false; {descriptors}");

    /// <summary>A page can nest far more than the call stack has room for.</summary>
    [Theory]
    [InlineData("attr(x, ", ")")]
    [InlineData("if(else: ", ")")]
    [InlineData("--f(", ")")]
    [InlineData("--f(1, {", "})")]
    [InlineData("[{var(--y, (", "))}]")]
    public void Any_Depth_Is_Checked(string open, string close)
    {
        var (before, after) = (string.Concat(Enumerable.Repeat(open, 100_000)), string.Concat(Enumerable.Repeat(close, 100_000)));

        Assert.Equal(Substitutions.Valid, SubstitutionSyntax.CheckInitialValue($"{before}attr(x){after}"));
        Assert.Equal(Substitutions.Valid, SubstitutionSyntax.CheckInitialValue($"{before}attr(x)"));
        Assert.Equal(Substitutions.Malformed, SubstitutionSyntax.CheckInitialValue($"{before}attr(){after}"));
        Assert.Equal(Substitutions.Malformed, SubstitutionSyntax.CheckInitialValue($"{before}attr(x){after} attr()"));
    }
}
