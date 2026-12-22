using System;
using System.Collections.Generic;

namespace Broiler.CSS.Dom;

/// <summary>
/// What a stylesheet set can see of an element's attributes: every attribute name any selector
/// filters on or tests through a pseudo-class, every class name and id any selector names, and
/// every attribute any declaration reads through <c>attr()</c>. The question it answers is the one a
/// DOM mutation alone cannot — <em>could any rule match differently if this attribute changed?</em> —
/// and it is the second half of multithreading roadmap item #14.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it is for.</b> Item #14's first slice elides a rebuild when the mutated node does not
/// hang off the bound document. Everything connected still rebuilds, which leaves the case the
/// relayout harness sizes at <b>997.8 ms on the rule-heavy corpus page</b>: one <c>data-*</c> write
/// on a connected element that no selector in the document can reach. A full box-tree rebuild and a
/// whole-document re-cascade, to produce the page that was already on screen.
/// </para>
/// <para>
/// <b>The rule, and why it holds under every combinator.</b> An attribute write can only change what
/// a selector matches if the selector mentions that attribute <em>somewhere</em>, by its name or by a
/// pseudo-class that tests it — not necessarily in its subject compound. <c>.a .b</c> is affected by
/// a class write on an ancestor; <c>[hidden] + p</c> by one on a sibling; <c>:has([open])</c> by one
/// on a descendant. So this set is built by scanning the <em>whole</em> selector text, every compound
/// and the inside of every functional pseudo, and the test is pure membership: a name that no selector
/// mentions cannot change any match, whatever the combinators between it and the subject. That is why
/// this is sound without modelling combinators at all — which is also why it is coarser than a
/// browser's invalidation set, and deliberately so.
/// </para>
/// <para>
/// <b>Four sources, not one.</b> The names a selector spells out are the obvious one, be it a rule's or
/// one of an <c>@scope</c>, which decides where the rules in it apply. The next two are
/// easy to miss. A pseudo-class tests an attribute without spelling it out: <c>button:disabled</c> is a
/// test of <c>disabled</c>, on the button and on a <c>&lt;fieldset&gt;</c> around it, so each files
/// what the selector matcher reads to answer for it
/// (<see cref="CssSelectorMatcher.AttributesReadBy"/>). And <c>content: attr(data-label)</c> and
/// <c>width: attr(data-w type(&lt;length&gt;))</c> make a <c>data-*</c> write change the rendering
/// with no selector mentioning it anywhere, so declaration values are scanned too. The fourth is the
/// <see cref="IsConservative"/> escape hatch below.
/// </para>
/// <para>
/// <b>Every uncertainty resolves to "affects".</b> The scanner is a scanner, not the selector
/// engine: an escape sequence, a namespaced attribute (<c>[xlink|href]</c>), an unbalanced bracket
/// or anything else it does not model makes the whole set
/// <see cref="IsConservative"/>, and a conservative set answers <see langword="true"/> for every
/// attribute — which is the behaviour that was there before it existed. A set that is wrong by
/// including too much costs a rebuild; one that is wrong by omitting a name renders a stale page.
/// </para>
/// <para>
/// <b>Case.</b> Membership is <see cref="StringComparer.OrdinalIgnoreCase"/> throughout. HTML
/// attribute names are ASCII case-insensitive, so that is exact for them; class names and ids are
/// case-<em>sensitive</em> in standards mode and case-insensitive in quirks, so ignoring case
/// over-approximates in standards mode — <c>.Row</c> in a sheet makes a write of <c>row</c> look
/// style-affecting. That is one unnecessary rebuild, in the safe direction, and it removes the need
/// for this type to know the document's mode.
/// </para>
/// <para>
/// <b>Where it is built.</b> Broiler.HTML builds one over the sheets of each render-tree rebuild and
/// hands it to Broiler.Layout's <c>RenderTreeInvalidation.MarkRebuilt</c>, which asks it about
/// every later attribute write: the set describes the sheets the tree standing right now was built
/// from, so installing it anywhere else would let a mutation be classified against a stylesheet set
/// the tree does not reflect. The rest of that decision — attributes layout reads directly, and
/// whether a mutation reaches the render tree at all — stays in Layout.
/// </para>
/// <para>
/// <b>The style engine asks one too</b>, built over its own sheets, before it clears the styles it has
/// cached for a change to the document. It also needs to know which pseudo-classes the selectors name:
/// a change of text can make an element <c>:empty</c>, or turn its <c>:dir()</c>, and no attribute
/// tells.
/// </para>
/// <para>
/// <b>Immutable once built</b>, like the rule index (<see cref="CssCascadeRuleIndex"/>) it is the
/// invalidation counterpart of, and for the same reason: it is a function of the stylesheets alone,
/// so DOM churn must not throw it away.
/// </para>
/// </remarks>
public sealed class CascadeInvalidationSet
{
    private static readonly char[] AsciiWhitespace = [' ', '\t', '\n', '\r', '\f'];

    // What decides which slot an element is in: its own `slot`, and the `name` of the slots.
    private static readonly string[] SlotAttributes = ["slot", "name"];

    // What decides which part an element is, and what part of the component around it.
    private static readonly string[] PartAttributes = ["part", "exportparts"];

    // Filled by the scans of Build, and never changed after it.
    private readonly HashSet<string> _attributeNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _classNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pseudoClassNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _classAttributeSelectors = new(StringComparer.Ordinal);

    private CascadeInvalidationSet(bool conservative) => IsConservative = conservative;

    /// <summary>
    /// The set that claims every attribute could matter. What an unscannable stylesheet produces,
    /// and what a caller with no stylesheets to offer should use.
    /// </summary>
    public static CascadeInvalidationSet Everything { get; } = new(conservative: true);

    /// <summary>
    /// Whether this set gave up on scanning and claims everything. <see cref="AffectsStyle"/>
    /// returns <see langword="true"/> unconditionally when it does.
    /// </summary>
    public bool IsConservative { get; }

    /// <summary>Distinct attribute names any selector filters on or tests through a pseudo-class, or any <c>attr()</c> reads.</summary>
    public int AttributeNameCount =>
        _attributeNames.Count + (_classAttributeSelectors.Count > 0 && !_attributeNames.Contains("class") ? 1 : 0);

    /// <summary>Distinct class names any selector names.</summary>
    public int ClassNameCount => _classNames.Count;

    /// <summary>Distinct ids any selector names.</summary>
    public int IdCount => _ids.Count;

    /// <summary>
    /// Builds the set over <paramref name="sheets"/> in any order — the set is unordered, so cascade
    /// order is irrelevant to it. Null sheets are skipped; a null or empty sequence produces
    /// <see cref="Everything"/>, because "no sheets were offered" is not "no sheets exist".
    /// </summary>
    public static CascadeInvalidationSet Build(IEnumerable<CssStyleSheet?>? sheets)
    {
        if (sheets is null)
            return Everything;

        var set = new CascadeInvalidationSet(conservative: false);
        var conservative = false;
        var sawSheet = false;

        void Walk(IReadOnlyList<CssRule> rules)
        {
            foreach (var rule in rules)
            {
                switch (rule)
                {
                    case CssStyleRule styleRule:
                        foreach (var selector in styleRule.Selectors.Selectors)
                            conservative |= !set.ScanSelector(selector.Text);

                        conservative |= !set.ScanDeclarations(styleRule.Declarations);
                        break;

                    // Conditional groups are walked whether or not they currently apply. @media and
                    // @supports are fixed for a build and the rule index drops the ones that do not
                    // apply, but this set outlives no build and costs one hash entry per name: a
                    // group that is inert today is not worth a second code path.
                    case CssAtRule atRule:
                        // What stands between the selectors of an @scope names nothing, and is skipped.
                        if (atRule.Name.Equals("scope", StringComparison.OrdinalIgnoreCase))
                            conservative |= !set.ScanSelector(atRule.Prelude);

                        conservative |= !set.ScanDeclarations(atRule.Declarations);
                        Walk(atRule.Rules);
                        break;
                }
            }
        }

        foreach (var sheet in sheets)
        {
            if (sheet is null)
                continue;

            sawSheet = true;
            Walk(sheet.Rules);
        }

        return sawSheet && !conservative ? set : Everything;
    }

    /// <summary>
    /// Whether any selector names the pseudo-class <paramref name="name"/> (lower-case), in whichever
    /// compound or argument.
    /// </summary>
    internal bool NamesPseudoClass(string name) => IsConservative || _pseudoClassNames.Contains(name);

    /// <summary>
    /// Whether a write of <paramref name="attributeName"/> from <paramref name="oldValue"/> to
    /// <paramref name="newValue"/> could change what any rule in these sheets matches, or what any
    /// declaration in them resolves to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>class</c> and <c>id</c> are answered by value rather than by name, which is the whole
    /// point of an invalidation set: <c>el.classList.add("is-open")</c> matters only if some
    /// selector says <c>.is-open</c>. The comparison is over the <em>changed</em> tokens — the
    /// symmetric difference of the two token lists — because reordering and duplication change no
    /// match. An attribute selector on <c>class</c>, <c>[class*="btn"]</c> say, cannot be answered token by
    /// token, so the matcher is asked what it makes of the whole old and new value. One such selector
    /// must not make every write count: Bootstrap has <c>a:not([href]):not([class])</c>, which only asks
    /// whether there is a <c>class</c>. An <c>[id…]</c> selector and an <c>attr(class)</c> do file the name
    /// itself, and short-circuit all of that.
    /// </para>
    /// <para>
    /// Every other attribute is answered by name alone. Values would need the selector's operator
    /// and operand to be modelled — <c>[data-k="3"]</c> against a write of <c>4</c> — which is real
    /// selectivity this deliberately does not take: the name test already answers the case the
    /// harness sizes, and each operator modelled is another way to be wrong in the direction that
    /// renders a stale page.
    /// </para>
    /// </remarks>
    public bool AffectsStyle(string? attributeName, string? oldValue, string? newValue)
    {
        if (IsConservative)
            return true;

        if (string.IsNullOrEmpty(attributeName))
            return true;

        if (_attributeNames.Contains(attributeName))
            return true;

        if (attributeName.Equals("class", StringComparison.OrdinalIgnoreCase))
            return ChangedTokenIsNamed(oldValue, newValue, _classNames) || AClassSelectorTellsApart(oldValue, newValue);

        if (attributeName.Equals("id", StringComparison.OrdinalIgnoreCase))
            return Named(oldValue, _ids) || Named(newValue, _ids);

        return false;
    }

    private bool AClassSelectorTellsApart(string? oldValue, string? newValue)
    {
        foreach (var selector in _classAttributeSelectors)
        {
            if (CssSelectorMatcher.ClassSelectorTellsApart(selector, oldValue, newValue))
                return true;
        }

        return false;
    }

    private static bool Named(string? value, HashSet<string> names) =>
        !string.IsNullOrEmpty(value) && names.Contains(value);

    /// <summary>
    /// Whether any token that <paramref name="oldValue"/> and <paramref name="newValue"/> do not
    /// share appears in <paramref name="names"/>.
    /// </summary>
    private static bool ChangedTokenIsNamed(string? oldValue, string? newValue, HashSet<string> names)
    {
        if (names.Count == 0)
            return false;

        var before = Tokens(oldValue);
        var after = Tokens(newValue);

        foreach (var token in before)
        {
            if (!after.Contains(token) && names.Contains(token))
                return true;
        }

        foreach (var token in after)
        {
            if (!before.Contains(token) && names.Contains(token))
                return true;
        }

        return false;
    }

    private static HashSet<string> Tokens(string? value)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(value))
            return tokens;

        foreach (var token in value.Split(AsciiWhitespace, StringSplitOptions.RemoveEmptyEntries))
            tokens.Add(token);

        return tokens;
    }

    /// <summary>
    /// Files every class, id, attribute and pseudo-class name mentioned anywhere in
    /// <paramref name="selector"/>, and every attribute a pseudo-class in it tests. Returns
    /// <see langword="false"/> when the text contains something it does not model, which makes the whole
    /// set conservative.
    /// </summary>
    /// <remarks>
    /// A flat scan rather than a parse, and it is flat on purpose: a <c>.name</c> inside
    /// <c>:not(…)</c>, <c>:is(…)</c> or <c>:has(…)</c> has to be filed exactly like one in a subject
    /// compound, because a change to it changes what the selector matches either way. Quoted strings
    /// are skipped so that <c>[title="a.b"]</c> and <c>[href*="#x"]</c> file no class and no id.
    /// </remarks>
    private bool ScanSelector(string? selector)
    {
        if (string.IsNullOrEmpty(selector))
            return true;

        for (var i = 0; i < selector.Length; i++)
        {
            var c = selector[i];
            switch (c)
            {
                // An escaped identifier would have to be unescaped before it could be compared
                // against a DOM value, which is a different job from scanning. Rare enough that
                // giving up on the whole sheet costs nothing measurable.
                case '\\':
                    return false;

                case '\'':
                case '"':
                {
                    var end = SkipString(selector, i);
                    if (end < 0)
                        return false;
                    i = end;
                    break;
                }

                case '.':
                {
                    var end = ScanName(selector, i + 1);
                    if (end == i + 1)
                        return false;
                    _classNames.Add(selector[(i + 1)..end]);
                    i = end - 1;
                    break;
                }

                case '#':
                {
                    var end = ScanName(selector, i + 1);
                    if (end == i + 1)
                        return false;
                    _ids.Add(selector[(i + 1)..end]);
                    i = end - 1;
                    break;
                }

                case '[':
                {
                    var nameEnd = ScanName(selector, i + 1);
                    if (nameEnd == i + 1)
                        return false;

                    // `[svg|href]` names an attribute in a namespace, and a namespaced attribute is
                    // not the one a plain `AttributeName` write reports. Give up rather than file
                    // the wrong name. The `|=` of `[lang|=en]` is an operator.
                    if (nameEnd + 1 < selector.Length && selector[nameEnd] == '|' && selector[nameEnd + 1] != '=')
                        return false;

                    var close = SkipToClose(selector, nameEnd);
                    if (close < 0)
                        return false;

                    var attribute = selector[(i + 1)..nameEnd];
                    if (attribute.Equals("class", StringComparison.OrdinalIgnoreCase))
                        _classAttributeSelectors.Add(selector[i..(close + 1)]);
                    else
                        _attributeNames.Add(attribute);
                    i = close;
                    break;
                }

                case ':':
                {
                    // `::before` is a pseudo-element, whose name tests nothing. `::slotted()` depends on which
                    // slot an element is in, and that on two attributes, and so does `::part()`.
                    if (i + 1 < selector.Length && selector[i + 1] == ':')
                    {
                        i++;
                        if (string.Compare(selector, i + 1, "slotted", 0, "slotted".Length, StringComparison.OrdinalIgnoreCase) == 0)
                            _attributeNames.UnionWith(SlotAttributes);
                        else if (string.Compare(selector, i + 1, "part(", 0, "part(".Length, StringComparison.OrdinalIgnoreCase) == 0)
                            _attributeNames.UnionWith(PartAttributes);
                        break;
                    }

                    // The matcher's own reading of the name, so that what is filed is what it answers
                    // by. The argument, if there is one, is scanned with the rest of the selector.
                    var end = CssSelectorMatcher.ScanPseudoName(selector, i + 1);
                    if (end == i + 1)
                        return false;

                    // An escape in the name is given up on here too.
                    var name = selector[(i + 1)..end].ToLowerInvariant();
                    if (name.Contains('\\') || CssSelectorMatcher.AttributesReadBy(name) is not { } tested)
                        return false;
                    _pseudoClassNames.Add(name);
                    _attributeNames.UnionWith(tested);
                    // It looks outward from the host, and so through the slot the host is in.
                    if (name == "host-context")
                        _attributeNames.UnionWith(SlotAttributes);
                    i = end - 1;
                    break;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Files every attribute name any value in <paramref name="declarations"/> reads through
    /// <c>attr()</c>. Returns <see langword="false"/> on an <c>attr(</c> whose argument this cannot
    /// read.
    /// </summary>
    private bool ScanDeclarations(CssDeclarationBlock? declarations)
    {
        if (declarations is null)
            return true;

        foreach (var declaration in declarations.Declarations)
        {
            var text = declaration.Value?.Text;
            if (string.IsNullOrEmpty(text))
                continue;

            var index = text.IndexOf("attr(", StringComparison.OrdinalIgnoreCase);
            while (index >= 0)
            {
                var start = index + "attr(".Length;
                while (start < text.Length && char.IsWhiteSpace(text[start]))
                    start++;

                var end = ScanName(text, start);
                if (end == start)
                    return false;

                _attributeNames.Add(text[start..end]);
                index = text.IndexOf("attr(", end, StringComparison.OrdinalIgnoreCase);
            }
        }

        return true;
    }

    /// <summary>Index just past the identifier starting at <paramref name="index"/>.</summary>
    private static int ScanName(string text, int index)
    {
        var i = index;

        // A leading digit is not a valid identifier start; returning `index` makes the caller give
        // up, which is what should happen to `[3d]` and to anything else this does not model.
        if (i < text.Length && char.IsAsciiDigit(text[i]))
            return index;

        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c >= 0x80)
            {
                i++;
                continue;
            }

            break;
        }

        return i;
    }

    /// <summary>Index of the closing quote of the string starting at <paramref name="index"/>, or -1.</summary>
    private static int SkipString(string text, int index)
    {
        var quote = text[index];
        for (var i = index + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
                return -1;
            if (text[i] == quote)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Index of the <c>]</c> closing the attribute selector whose name ends at
    /// <paramref name="index"/>, or -1 when it is unbalanced or contains an escape.
    /// </summary>
    private static int SkipToClose(string text, int index)
    {
        for (var i = index; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\')
                return -1;

            if (c == '\'' || c == '"')
            {
                var end = SkipString(text, i);
                if (end < 0)
                    return -1;
                i = end;
                continue;
            }

            if (c == ']')
                return i;
        }

        return -1;
    }
}
