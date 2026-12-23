using Broiler.Dom;

namespace Broiler.CSS.Dom.Tests;

/// <summary>
/// What an <c>@property</c> registers if its <c>initial-value</c> has a <c>var()</c> or an <c>env()</c>. An initial
/// value has to be computationally independent (CSS Properties and Values API 1), and with such a function it is not,
/// so the rule is ignored. A malformed one makes only its own descriptor invalid, and the one before it counts.
/// <para>
/// REGRESSION GUARD: the rule was registered, and the property had the text of the function for its value.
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

    [Fact]
    public void A_Rule_With_A_Type_Can_Lack_An_Initial_Value() =>
        Assert.Equal("1", ValueOf("--b", "", Rule("", "<integer>") + "p { --r: 1; --b: var(--r, 7) }"));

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
    public void A_Function_May_Be_Open_At_The_End_Of_The_Sheet(string initialValue, string expected) =>
        AssertProperty(expected, $"@property --r {{ syntax: \"*\"; inherits: false; {initialValue}");
}
