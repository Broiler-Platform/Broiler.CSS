namespace Broiler.CSS.Tests;

/// <summary>
/// The notation in which <see cref="CssPropertyGrammar"/> says what a property takes (CSS Values 4 §2). In the tests a
/// <c>¦</c> is between two values.
/// </summary>
public sealed class CssValueGrammarTests
{
    private static CssValueGrammar Read(string definition) => CssValueGrammar.Read(definition, static name => Read(name switch
    {
        "<pair>" => "a b",
        "<nested>" => "a | f( <nested> )",
        "<choice>" => "a | <pair>",
        "top" => "auto | <length>",
        _ => throw new KeyNotFoundException(name),
    }));

    private static void Check(string definition, string valid, string invalid)
    {
        var grammar = Read(definition);
        Assert.All(valid.Split(" ¦ "), value => Assert.True(grammar.Matches(CssValuePart.Read(value)!), $"{definition} should take: {value}"));
        Assert.All(invalid.Split(" ¦ "), value => Assert.False(grammar.Matches(CssValuePart.Read(value)!), $"{definition} should not take: {value}"));
    }

    [Theory]
    [InlineData("a", "a", "b ¦ a a ¦ a(b) ¦ \"a\" ¦ #a")]
    [InlineData("a b", "a b ¦ a/**/b ¦  a \n b ", "a ¦ b ¦ b a ¦ a b b ¦ a, b")]
    [InlineData("a | b", "a ¦ b", "a b ¦ c")]
    [InlineData("a && b", "a b ¦ b a", "a ¦ a a ¦ a b a")]
    [InlineData("a || b || c", "a ¦ c a ¦ b c a", "a a ¦ a d ¦ a b c a")]
    [InlineData("a , b / c", "a, b / c ¦ a,b/c", "a b / c ¦ a, b c")]
    // From the tightest to the loosest: one after the other, `&&`, `||` and `|`.
    [InlineData("a b && c", "a b c ¦ c a b", "a c b ¦ b a c")]
    [InlineData("a && b || c", "a b ¦ c ¦ c b a", "a c ¦ a")]
    [InlineData("a || b | c", "a b ¦ b a ¦ c", "a c ¦ c b")]
    [InlineData("a b | c", "a b ¦ c", "a c ¦ a b c")]
    [InlineData("[ a | b ] c", "a c ¦ b c", "a ¦ a b c")]
    [InlineData("a? && b", "b ¦ a b ¦ b a", "a ¦ a b a")]
    public void Combinators(string definition, string valid, string invalid) => Check(definition, valid, invalid);

    [Theory]
    [InlineData("a b?", "a ¦ a b", "a b b")]
    [InlineData("a b*", "a ¦ a b ¦ a b b b", "b")]
    [InlineData("a+", "a ¦ a a a", "b ¦ a, a")]
    [InlineData("a{2}", "a a", "a ¦ a a a")]
    [InlineData("a{1,3}", "a ¦ a a a", "b ¦ a a a a")]
    [InlineData("a b{0,2}", "a ¦ a b b", "a b b b")]
    [InlineData("a{2,}", "a a ¦ a a a a a", "a")]
    [InlineData("a#", "a ¦ a, a ¦ a,a , a", "a a ¦ , a ¦ a, ¦ a,, a")]
    [InlineData("a#{2}", "a, a", "a ¦ a a ¦ a, a, a")]
    [InlineData("a+#", "a a, a", "a a, , a")]
    [InlineData("[ a b? ]{2}", "a a ¦ a b a ¦ a b a b", "a b ¦ a b b")]
    // It finds the one way that fits, whichever comes first.
    [InlineData("a* a b", "a b ¦ a a a b", "b ¦ a a")]
    [InlineData("[ a | a b ] b", "a b ¦ a b b", "a ¦ a b b b")]
    public void How_Often(string definition, string valid, string invalid) => Check(definition, valid, invalid);

    [Theory]
    [InlineData("<integer>", "0 ¦ 12 ¦ +3 ¦ -4 ¦ calc(1.5) ¦ round(2.5)", "1.0 ¦ 1e1 ¦ 1px ¦ 1% ¦ a ¦ calc(1px)")]
    [InlineData("<number>", "0 ¦ 1.5 ¦ -.5 ¦ 1e1 ¦ calc(1 / 3) ¦ sin(30deg) ¦ calc(2px / 1px)", "1. ¦ 1px ¦ calc(1px) ¦ calc(1 + 1px)")]
    [InlineData("<length>", "0 ¦ -0.0 ¦ 1.5em ¦ -2cqw ¦ calc(1px + 2em) ¦ min(1px, 1vw)", "1 ¦ 1% ¦ 1xx ¦ calc(0) ¦ calc(1px + 1%) ¦ calc(1px+1px) ¦ 1 px")]
    [InlineData("<percentage>", "0% ¦ -5.5% ¦ calc(1% * 3) ¦ max(1%, 2%)", "0 ¦ 1px ¦ calc(1px + 1%) ¦ 1 %")]
    [InlineData("<length-percentage>", "0 ¦ 1px ¦ 1% ¦ calc(100% - 1px)", "1 ¦ 1deg")]
    [InlineData("<angle>", "0deg ¦ 1turn ¦ -2.5rad ¦ calc(1deg + 1grad)", "0 ¦ 1 ¦ 1px")]
    [InlineData("<zero>", "0 ¦ -0 ¦ 0.0", "0px ¦ 1 ¦ calc(0)")]
    [InlineData("<time>", "0s ¦ -1ms ¦ calc(1s / 2)", "0 ¦ 1")]
    [InlineData("<resolution>", "1x ¦ 2dppx ¦ 96dpi", "1")]
    [InlineData("<flex>", "1fr ¦ 0.5fr", "1 ¦ calc(1fr)")]
    // A number that is written out has to be in the range. A calculated one is brought into it.
    [InlineData("<integer [1,∞]>", "1 ¦ 99 ¦ calc(-5)", "0 ¦ -1")]
    [InlineData("<number [0,1]>", "0 ¦ .5 ¦ 1 ¦ calc(7)", "-0.1 ¦ 1.1")]
    [InlineData("<length [0,∞]>", "0 ¦ -0px ¦ 1px ¦ calc(-1px)", "-1px")]
    [InlineData("<angle [-90,90]>", "90deg ¦ -100grad ¦ 0.25turn", "91deg ¦ 0.3turn ¦ -101grad")]
    public void Numbers(string definition, string valid, string invalid) => Check(definition, valid, invalid);

    /// <summary>
    /// White space can be left out where two parts cannot be read as one. A unit can start with a hyphen, but not with one
    /// that is the sign of a number.
    /// </summary>
    [Theory]
    [InlineData("<length>{2}", "0-1px ¦ 0-.5px ¦ 0e1-1px ¦ 1px+1px ¦ 1px.5em ¦ calc(1px)1px", "0-a ¦ 0--1px ¦ 0- 1px ¦ 1px-1px ¦ 1-1px")]
    [InlineData("<integer>{2}", "1-1 ¦ 1+1", "11 ¦ 1.1")]
    [InlineData("<integer> <custom-ident>?", "1 -a", "1-a")]
    [InlineData("<percentage> a <hex-color> <length>", "1%a#123.5px", "1%a#123-5px")]
    [InlineData("a <string>+ a", "a\"b\"'c'a", "a\"b\"-a")]
    public void Parts_That_Touch(string definition, string valid, string invalid) => Check(definition, valid, invalid);

    [Theory]
    [InlineData("<string>", "\"a b\" ¦ '' ¦ '\\'' ¦ \"it's\"", "a ¦ 'a' 'b'")]
    [InlineData("<url>", "url(a.png) ¦ url( \"a b\" ) ¦ url() ¦ url(a\\)b)", "url(a b) ¦ url(a'b) ¦ \"a\" ¦ src(\"a\")")]
    [InlineData("<hex-color>", "#fff ¦ #0a1b2c ¦ #1234 ¦ #12345678", "#ff ¦ #12345 ¦ #ggg ¦ fff")]
    [InlineData("<named-color>", "red ¦ transparent ¦ canvastext ¦ r\\65 d", "reddish ¦ red\\9 ¦ #fff")]
    [InlineData("<custom-ident>", "a ¦ -a ¦ --a ¦ a\\ b ¦ \\31 ¦ é", "inherit ¦ default ¦ revert-layer ¦ 1a ¦ \"a\" ¦ -")]
    [InlineData("<custom-ident except none auto>", "a ¦ normal", "none ¦ auto ¦ inherit")]
    [InlineData("<ident>", "a ¦ inherit", "1 ¦ 'a'")]
    [InlineData("<dashed-ident>", "--a", "a ¦ -a")]
    [InlineData("<opentype-tag>", "\"liga\" ¦ 'ab d'", "\"lig\" ¦ \"ligat\" ¦ \"lïga\" ¦ liga")]
    [InlineData("<any>+", "a 1xx + ! \"b\" f(c)", "")]
    [InlineData("'[' a* ']'", "[] ¦ [a a]", "a ¦ [a ¦ (a)")]
    // A word is what its escapes stand for.
    [InlineData("block", "block ¦ \\62 lock ¦ bl\\6f ck", "bloc")]
    public void Other_Types(string definition, string valid, string invalid) => Check(definition, valid, invalid);

    [Theory]
    [InlineData("f( a b? )", "f(a) ¦ f( a b ) ¦ f(a", "f() ¦ f(b) ¦ f (a) ¦ g(a) ¦ f(a)(b) ¦ f(a) a")]
    [InlineData("f( )", "f() ¦ f( )", "f(a) ¦ f")]
    [InlineData("f( a? ) | f( b , c )", "f() ¦ f(a) ¦ f(b, c)", "f(b) ¦ f(a, c)")]
    [InlineData("f( g( a )# )", "f(g(a), g(a))", "f(g(a) g(a)) ¦ f(g(b))")]
    [InlineData("<pair> c", "a b c", "a c ¦ a b")]
    [InlineData("<choice>#", "a b, a", "b")]
    [InlineData("<nested>", "a ¦ f(a) ¦ f(f(f(a)))", "f() ¦ f(f(b))")]
    [InlineData("<'top'>{1,2}", "auto ¦ 1px auto", "1 ¦ 1px 1px 1px")]
    public void Functions_And_Names(string definition, string valid, string invalid) => Check(definition, valid, invalid);

    /// <summary>In quirks mode some properties can do without a unit or a <c>#</c>.</summary>
    [Theory]
    [InlineData("<unitless>", "5 ¦ 0 ¦ -1.5", "5px ¦ calc(5) ¦ a")]
    [InlineData("<unitless [0,∞]>", "5", "-5")]
    [InlineData("<hashless-color>", "fff ¦ 00f ¦ 123 ¦ 1 ¦ +12 ¦ 1a2b3c ¦ abcdef", "f ¦ ffff ¦ ggg ¦ 1234567 ¦ -1 ¦ 1.5 ¦ 1e3 ¦ #fff ¦ 1px")]
    public void Quirks_Mode(string definition, string valid, string invalid)
    {
        try
        {
            CssDocumentMode.QuirksMode = true;
            Check(definition, valid, invalid);
        }
        finally
        {
            CssDocumentMode.QuirksMode = false;
        }

        Check(definition + "?", "", valid);
    }

    /// <summary>What these stand for shows only when they are substituted, so there are no parts to check.</summary>
    [Theory]
    [InlineData("attr(data-x)")]
    [InlineData("1px if(style(--a): 2px)")]
    [InlineData("f(g(--h(1)))")]
    [InlineData("calc(1px + attr(data-x type(<length>)))")]
    public void A_Function_That_Stands_For_Something_Else(string value) => Assert.Null(CssValuePart.Read(value));

    /// <summary>
    /// REGRESSION GUARD: the color was checked twice, before the percentage and behind the place for one, and so was each
    /// color in it. Every function around another doubled the time, and 50 of them would have taken years.
    /// </summary>
    [Fact]
    public void Nested_Functions_Take_No_Longer_Than_Others()
    {
        var grammar = CssValueGrammar.Read("<color>", static name => CssValueGrammar.Read("red | mix( [ <color> && <percentage>? ]#{2} )", Find));
        var valid = Nest("red");

        Assert.True(grammar.Matches(CssValuePart.Read(valid)!));
        Assert.False(grammar.Matches(CssValuePart.Read(Nest("blue"))!));

        static CssValueGrammar Find(string name) => CssValueGrammar.Read("red | mix( [ <color> && <percentage>? ]#{2} )", Find);
        static string Nest(string color) => Enumerable.Range(0, 50).Aggregate(color, static (inner, _) => $"mix({inner} 10%, red)");
    }

    /// <summary>A page could overflow the stack otherwise. So deep it is invalid.</summary>
    [Fact]
    public void Too_Many_Nested_Functions_Are_Invalid()
    {
        Assert.True(Matches(99));
        Assert.False(Matches(101));
        Assert.False(Matches(100_000));

        static bool Matches(int depth) =>
            Read("<nested>").Matches(CssValuePart.Read(string.Concat(Enumerable.Repeat("f(", depth)) + "a" + new string(')', depth))!);
    }

    /// <summary>There are 64 positions, those before the parts and the one behind them.</summary>
    [Fact]
    public void A_Long_Value_Is_Not_Checked()
    {
        var grammar = Read("a+");

        Assert.True(grammar.Matches(CssValuePart.Read(string.Join(' ', Enumerable.Repeat("a", 63)))!));
        Assert.False(grammar.Matches(CssValuePart.Read(string.Join(' ', Enumerable.Repeat("a", 62)) + " b")!));
        Assert.True(grammar.Matches(CssValuePart.Read(string.Join(' ', Enumerable.Repeat("a", 63)) + " b")!));
    }

    [Theory]
    [InlineData("a | b? c", true)]
    [InlineData("<choice># / a", true)]
    [InlineData("a | <length>", false)]
    [InlineData("a f( a )", false)]
    [InlineData("<'top'>", false)]
    public void Whether_There_Are_Only_Words(string definition, bool expected) =>
        Assert.Equal(expected, Read(definition).HasOnlyWords);

    [Theory]
    [InlineData("")]
    [InlineData("a |")]
    [InlineData("| a")]
    [InlineData("a & b")]
    [InlineData("[ a")]
    [InlineData("a ]")]
    [InlineData("f( a")]
    [InlineData("a{1")]
    [InlineData("a $")]
    public void A_Mistake_In_A_Definition(string definition) => Assert.Throws<FormatException>(() => Read(definition));
}
