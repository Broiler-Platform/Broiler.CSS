using System;
using System.Collections.Generic;
using System.Linq;
using Broiler.CSS.Cssom;

namespace Broiler.CSS;

public sealed class CssParser
{
    private readonly List<CssDiagnostic> _diagnostics = [];

    // The property names and values of the sheet being parsed. They recur throughout it, so its
    // declarations share them. Null for a lone declaration block, which is too short to repeat itself.
    private HashSet<string>? _names;
    private Dictionary<string, CssValue>? _values;

    // Where the source being parsed ends. The end closes whatever is still open there.
    private int _sourceEnd;

    // What `&` and declarations in the body of an @scope are for: the scoping root, with no specificity,
    // and not the style rule that the @scope is nested in (CSS Cascade 6 §"scope-effects" and
    // §"scoped-declarations").
    private const string ScopingRoot = ":where(:scope)";

    // What a block is nested in. Parent is the selector of the nearest style rule: what `&` stands for, and
    // what the selectors in the block are relative to. It is null at the top level and directly in an
    // @scope, where selectors stay as they are written. That those of an @scope are relative to its scoping
    // root is left to the cascade, and so it goes for a Parent in one. ParentRule is what the rules in the block
    // are told of that style rule. An @scope in between does not change it.
    //
    // TakesOnlyGroups is whether groups are the only at-rules that are valid in the block (CSS Nesting
    // §"conditionals"). They are in a style rule, in a group there, and in an @scope there too. But in a group in that
    // @scope, Chromium 159 takes all at-rules again.
    private readonly record struct Nesting(string? Parent, CssParentRule? ParentRule, bool InScope, bool TakesOnlyGroups)
    {
        public bool InStyleRule => ParentRule is not null;

        public Nesting InRule(string selector, string selectorAsWritten) => this with
        {
            Parent = selector,
            ParentRule = new CssParentRule(selectorAsWritten, ParentRule),
            TakesOnlyGroups = true,
        };

        public Nesting InScopeBody() => this with { Parent = null, InScope = true, TakesOnlyGroups = InStyleRule };

        public Nesting InGroup() => this with { TakesOnlyGroups = Parent is not null };
    }

    public CssStyleSheet ParseStyleSheet(string? source)
    {
        _diagnostics.Clear();
        _names = new HashSet<string>(StringComparer.Ordinal);
        _values = new Dictionary<string, CssValue>(StringComparer.Ordinal);
        var text = source ?? string.Empty;
        _sourceEnd = text.Length;
        var rules = ParseRules(text, 0, nesting: default, isTopLevel: true);
        _names = null;
        _values = null;
        return new CssStyleSheet(rules, _diagnostics);
    }

    public CssDeclarationBlock ParseDeclarations(string? source)
    {
        _diagnostics.Clear();
        var text = source ?? string.Empty;
        _sourceEnd = text.Length;
        return ParseDeclarationBlock(text, 0);
    }

    // Parses a list of rules: a sheet, a conditional group (@media/@supports/...) outside any style
    // rule, or @keyframes. The body of a style rule, of a group nested in one and of an @scope holds
    // declarations too, and is ParseStyleRuleBlock's.
    private List<CssRule> ParseRules(string text, int sourceOffset, Nesting nesting, bool isTopLevel = false)
    {
        var rules = new List<CssRule>();
        var position = 0;
        var allowImports = isTopLevel;
        var sawImport = false;
        while (position < text.Length)
        {
            SkipTrivia(text, ref position);
            if (position >= text.Length)
                break;

            // Between the rules of a sheet, but not of a block, HTML's comment marks are passed over
            // (CSS Syntax 3, "consume a stylesheet's contents").
            if (isTopLevel && TrySkipCommentMark(text, ref position))
                continue;

            var ruleStart = position;
            if (text[position] == '@')
            {
                var atRule = ParseAtRule(text, ref position, sourceOffset, nesting);
                if (atRule is null)
                    continue;

                if (atRule.Name.Equals("import", StringComparison.OrdinalIgnoreCase))
                {
                    if (!allowImports || atRule.HasBlock)
                    {
                        AddDiagnostic(
                            "CSS1005",
                            atRule.HasBlock ? "@import rule cannot have a block." : "Misplaced @import rule was ignored.",
                            CssDiagnosticSeverity.Warning,
                            atRule.Range.Start,
                            atRule.Range.Length);
                        continue;
                    }
                    sawImport = true;
                }
                else if (atRule.HasBlock || (sawImport && atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase)) ||
                         (!atRule.Name.Equals("charset", StringComparison.OrdinalIgnoreCase) && !atRule.Name.Equals("layer", StringComparison.OrdinalIgnoreCase)))
                {
                    allowImports = false;
                }

                rules.Add(atRule);
                continue;
            }

            var (Index, Character) = FindTopLevelDelimiter(text, position, '{', ';');
            if (Index < 0)
            {
                AddDiagnostic(
                    "CSS1001",
                    "Expected a rule block.",
                    CssDiagnosticSeverity.Error,
                    sourceOffset + ruleStart,
                    text.Length - ruleStart);
                break;
            }

            if (Character == ';')
            {
                // CSS Syntax §5.4.2 "consume a qualified rule": in a rule list a `;` is not
                // a prelude terminator — the prelude runs up to the block's `{`. So a stray
                // `;` (Acid2 writes one after `.parser { m\argin: 2em; }`) makes the *next*
                // rule's prelude an invalid selector list: that one rule, block included, is
                // dropped and parsing resumes after it. Abandoning the rest of the sheet
                // here instead silently dropped every later rule — in Acid2 that was
                // everything from `ul { display: table }` on, i.e. the last line of the face.
                var blockOpen = FindTopLevelDelimiter(text, Index + 1, '{');
                if (blockOpen.Index < 0)
                {
                    AddDiagnostic(
                        "CSS1001",
                        "Expected a rule block.",
                        CssDiagnosticSeverity.Error,
                        sourceOffset + ruleStart,
                        text.Length - ruleStart);
                    break;
                }

                var strayClose = FindClosingBrace(text, blockOpen.Index);
                var strayEnd = strayClose < 0 ? text.Length - 1 : strayClose;
                AddDiagnostic(
                    "CSS1001",
                    "Expected a rule block.",
                    CssDiagnosticSeverity.Error,
                    sourceOffset + ruleStart,
                    strayEnd - ruleStart + 1);
                position = strayEnd + 1;
                continue;
            }

            var prelude = text[position..Index];
            var selectorText = CssSyntax.TrimPreservingEscapes(CssSyntax.RemoveComments(prelude));
            var effectiveSelector = ResolveSelector(selectorText, nesting);
            var selectors = CssSelectorParser.Parse(effectiveSelector);

            var close = FindClosingBrace(text, Index);
            var ruleEnd = close + 1;
            if (close < 0)
            {
                AddDiagnostic(
                    "CSS1002",
                    "Unterminated style rule.",
                    CssDiagnosticSeverity.Error,
                    sourceOffset + ruleStart,
                    text.Length - ruleStart);
                close = ruleEnd = text.Length;
            }

            // Without a selector the rule is invalid, and all that is in it goes with it. The selectors in there
            // would be relative to nothing, and `{ a { … } }` would be for every a.
            if (selectors.Selectors.Count == 0)
            {
                AddDiagnostic(
                    "CSS1001",
                    "Rule without a selector was ignored.",
                    CssDiagnosticSeverity.Error,
                    sourceOffset + ruleStart,
                    ruleEnd - ruleStart);
                position = ruleEnd;
                continue;
            }

            if (IsDroppedForItsList(prelude, selectors, sourceOffset + ruleStart, ruleEnd - ruleStart))
            {
                position = ruleEnd;
                continue;
            }

            // Only a rule that is not dropped ends the @import rules (CSS Cascade 5 §"at-import").
            allowImports = false;

            var blockStart = Index + 1;
            var (declarations, nestedRules) = ParseStyleRuleBlock(
                text[blockStart..close], sourceOffset + blockStart, nesting.InRule(effectiveSelector, selectorText));
            rules.Add(new CssStyleRule(
                selectors,
                declarations,
                new CssSourceRange(sourceOffset + ruleStart, ruleEnd - ruleStart)) { ParentRule = nesting.ParentRule });
            // CSS Nesting §: nested rules desugar to independent flattened rules placed
            // immediately after their parent, so the cascade's document-order tie-break keeps
            // a nested declaration winning over an equally-specific one in front of it in the
            // parent block.
            rules.AddRange(nestedRules);
            position = ruleEnd;
        }
        return rules;
    }

    // Parses an at-rule, or skips one that is invalid as a whole and returns null.
    private CssAtRule? ParseAtRule(string text, ref int position, int sourceOffset, Nesting nesting)
    {
        var start = position++;
        var nameStart = position;
        while (position < text.Length && (char.IsLetterOrDigit(text[position]) || text[position] is '-' or '_'))
        {
            position++;
        }
        var name = text[nameStart..position].ToLowerInvariant();
        var delimiter = FindTopLevelDelimiter(text, position, '{', ';');
        var preludeEnd = delimiter.Index < 0 ? text.Length : delimiter.Index;
        var hasBlock = delimiter.Character == '{';

        // A stray closer is valid in no prelude. It makes a rule invalid, but in a list of media queries only the
        // query it is in, and the others still count.
        if (name is not ("media" or "import" or "custom-media") && CssSyntax.HasStrayCloser(text[position..preludeEnd]))
        {
            position = EndOfAtRule(text, preludeEnd, hasBlock);
            ReportStrayCloser(sourceOffset + start, position - start);
            return null;
        }

        // An @import is left to who reads the block, as it can be misplaced elsewhere too.
        if (name is not "import" && !IsValidIn(nesting, name, hasBlock))
        {
            position = EndOfAtRule(text, preludeEnd, hasBlock);
            AddDiagnostic(
                "CSS1008",
                $"@{name} {(hasBlock ? "block" : "statement")} in a style rule was ignored.",
                CssDiagnosticSeverity.Warning,
                sourceOffset + start,
                position - start);
            return null;
        }

        if (delimiter.Index < 0)
        {
            var prelude = CssSyntax.TrimPreservingEscapes(
                CssSyntax.RemoveComments(CssSyntax.CloseOpenConstructs(text[position..])));
            AddDiagnostic(
                "CSS1003",
                $"Unterminated @{name} rule.",
                CssDiagnosticSeverity.Error,
                sourceOffset + start,
                text.Length - start);
            position = text.Length;
            return new CssAtRule(
                name,
                prelude,
                null,
                null,
                null,
                new CssSourceRange(sourceOffset + start, text.Length - start)) { ParentRule = nesting.ParentRule };
        }

        var preludeText = CssSyntax.TrimPreservingEscapes(CssSyntax.RemoveComments(text[position..delimiter.Index]));
        if (delimiter.Character == ';')
        {
            position = delimiter.Index + 1;
            return new CssAtRule(
                name,
                preludeText,
                null,
                null,
                null,
                new CssSourceRange(sourceOffset + start, position - start)) { ParentRule = nesting.ParentRule };
        }

        var close = FindClosingBrace(text, delimiter.Index);
        var ruleEnd = close + 1;
        if (close < 0)
        {
            AddDiagnostic(
                "CSS1004",
                $"Unterminated @{name} block.",
                CssDiagnosticSeverity.Error,
                sourceOffset + start,
                text.Length - start);
            close = ruleEnd = text.Length;
        }

        // An @layer block takes the name of one layer or none (CSS Cascade 5). With any other prelude it is
        // invalid, and so is all that is in it: style rules, layers, an @property or an @font-face.
        if (name is "layer" &&
            !CssLayerNameMetadata.IsAnonymous(preludeText) && !CssLayerNameMetadata.IsValidLayerName(preludeText))
        {
            AddDiagnostic(
                "CSS1006",
                "@layer block with an invalid name was ignored.",
                CssDiagnosticSeverity.Warning,
                sourceOffset + start,
                ruleEnd - start);
            position = ruleEnd;
            return null;
        }

        var blockStart = delimiter.Index + 1;
        var blockText = text[blockStart..close];
        CssDeclarationBlock? declarations = null;
        List<CssRule>? nestedRules = null;

        if (name is "font-face" or "page" or "property" or "counter-style" or "font-palette-values")
            declarations = ParseDeclarationBlock(blockText, sourceOffset + blockStart);
        else if (name is "keyframes" or "-webkit-keyframes")
            // An @scope around it changes nothing (CSS Cascade 6 §"scope-scope").
            nestedRules = ParseRules(blockText, sourceOffset + blockStart, nesting with { InScope = false });
        else if (name is "scope")
        {
            // CSS Cascade 6 §"scoped-declarations": the body of an @scope holds what that of a style rule
            // does, whether or not it is nested in one.
            preludeText = ResolveScopePrelude(text[position..delimiter.Index], nesting) ?? preludeText;
            nestedRules = ParseStyleRuleBlock(
                blockText, sourceOffset + blockStart, nesting.InScopeBody(), isGroup: true).NestedRules;
        }
        else if (IsGroup(name))
            // CSS Nesting §"conditionals": a conditional group nested in a style rule holds what a style
            // rule does, declarations included, and carries the parent selector down for all of it.
            nestedRules = nesting.InStyleRule
                ? ParseStyleRuleBlock(blockText, sourceOffset + blockStart, nesting.InGroup(), isGroup: true).NestedRules
                : ParseRules(blockText, sourceOffset + blockStart, nesting);

        position = ruleEnd;
        return new CssAtRule(
            name,
            preludeText,
            blockText,
            declarations,
            nestedRules,
            new CssSourceRange(sourceOffset + start, position - start)) { ParentRule = nesting.ParentRule };
    }

    // Where an at-rule ends: behind its block or its `;`, or where the text does.
    private static int EndOfAtRule(string text, int preludeEnd, bool hasBlock)
    {
        var last = hasBlock ? FindClosingBrace(text, preludeEnd) : preludeEnd;
        return last < 0 ? text.Length : Math.Min(last + 1, text.Length);
    }

    private CssDeclarationBlock ParseDeclarationBlock(string text, int sourceOffset)
    {
        var declarations = new List<CssDeclaration>();
        var declarationStart = 0;
        foreach (var part in CssSyntax.SplitTopLevel(text, ';'))
        {
            var skipped = SkipAtRules(part, sourceOffset + declarationStart);
            AddDeclarationFromSegment(part[skipped..], sourceOffset + declarationStart + skipped, declarations);
            declarationStart += part.Length + 1;
        }
        return new CssDeclarationBlock(declarations);
    }

    // Skips the at-rules at the start of a segment of a declaration block, and returns where the declaration
    // behind them starts. An at-rule ends with its own block, and no `;` has to follow (CSS Syntax 3, "consume a
    // block's contents"). One without a block goes on to the `;`, which is the end of the segment.
    //
    // None is kept. The only valid ones are the margin boxes of an @page. Nothing here makes use of them, and
    // whoever does finds them in its BlockText.
    private int SkipAtRules(string segment, int segmentOffset)
    {
        var declarationStart = 0;
        var position = 0;
        SkipTrivia(segment, ref position);
        while (StartsAtRule(segment, position))
        {
            var open = FindTopLevelDelimiter(segment, position, '{').Index;
            var close = open < 0 ? -1 : FindClosingBrace(segment, open);
            var end = close < 0 ? segment.Length : close + 1;
            AddDiagnostic(
                "CSS1007",
                "At-rule in a block of declarations was ignored.",
                CssDiagnosticSeverity.Warning,
                segmentOffset + position,
                end - position);

            position = end;
            SkipTrivia(segment, ref position);
            declarationStart = position;
        }
        return declarationStart;
    }

    // Whether an at-rule starts at <paramref name="position"/>. Its name has to be right behind the `@`, so that
    // neither `@ a` nor `@1` is the start of one.
    private static bool StartsAtRule(string text, int position)
    {
        var nameStart = position + 1;
        return position < text.Length && text[position] == '@' &&
            CssLayerNameMetadata.TryConsumeIdent(text, ref nameStart);
    }

    // Parses one `name: value` segment (as produced by splitting a declaration block on
    // top-level `;`), appending a valid declaration or recording a diagnostic. Shared by the
    // flat declaration-block path and the nesting-aware style-rule-block path below.
    private void AddDeclarationFromSegment(string raw, int segmentOffset, List<CssDeclaration> declarations)
    {
        var leading = raw.Length - raw.TrimStart().Length;
        var text = CssSyntax.RemoveComments(raw);
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
            return;

        // A stray closer is valid in no value, and the declaration it is in is dropped.
        var colon = FindTopLevelColon(trimmed);
        if (colon <= 0 || CssSyntax.HasStrayCloser(raw))
        {
            AddDiagnostic(
                "CSS2001",
                "Malformed declaration was ignored.",
                CssDiagnosticSeverity.Warning,
                segmentOffset + leading,
                trimmed.Length);
            return;
        }

        var name = trimmed[..colon].Trim();
        // `\--x` is `--x`. Other escapes stay in the name as they are written.
        var hyphensEnd = CustomPropertyHyphensEnd(name, 0);
        var isCustom = hyphensEnd > 0;
        if (hyphensEnd > 2)
            name = "--" + name[hyphensEnd..];
        // The end of the source closes what is open there, and an `!important` in that is no priority.
        // A custom property keeps its text as it is written, as in Chromium, and so does the initial value
        // that an @property gives it. What it leaves open is closed where a var() puts it. Only these two may
        // have any {} blocks.
        var keepsText = isCustom || name.Equals("initial-value", StringComparison.OrdinalIgnoreCase);
        var closed = segmentOffset + raw.Length == _sourceEnd
            ? CssSyntax.RemoveComments(CssSyntax.CloseOpenConstructs(raw))
            : text;
        var isOpen = closed != text;
        var valueText = (isOpen && !keepsText ? closed.TrimStart() : trimmed)[(colon + 1)..].Trim();
        var important = !isOpen && TryRemoveImportant(ref valueText, keepsText);
        // CSS2.1 §4.1.9: `!` may only introduce `important` in a declaration. Anything else
        // (`border: 5em solid red ! error`, one of Acid2's parser tests) makes the whole
        // declaration malformed, so it is dropped and the previously cascaded value stands.
        // CSS Variables 1 §2: a custom property may be empty, and so may its initial value. No other property may.
        if (!IsValidPropertyName(name) || (valueText.Length == 0 && !keepsText) || HasStrayBang(valueText) ||
            (!keepsText && HasStrayBlock(valueText)))
        {
            AddDiagnostic(
                "CSS2002",
                "Declaration has an invalid property name or value.",
                CssDiagnosticSeverity.Warning,
                segmentOffset + leading,
                trimmed.Length);
            return;
        }

        if (!isCustom)
            name = name.ToLowerInvariant();
        declarations.Add(new CssDeclaration(SharedName(name), SharedValue(valueText), important));
    }

    private string SharedName(string name)
    {
        if (_names is null)
            return name;
        if (_names.TryGetValue(name, out var shared))
            return shared;

        _names.Add(name);
        return name;
    }

    private CssValue SharedValue(string text)
    {
        if (_values is null)
            return CssValueParser.Parse(text);
        if (!_values.TryGetValue(text, out var shared))
            _values.Add(text, shared = CssValueParser.Parse(text));
        return shared;
    }

    // CSS Nesting Level 1: the body of a style rule may interleave declarations with nested
    // style rules and nested conditional groups (@media/@supports/...), and so may the body of
    // such a group (<paramref name="isGroup"/>). Walks the block at top level, returning the
    // parent's own declarations plus the flattened, selector-desugared nested rules (in source
    // order). <paramref name="nesting"/> has the enclosing rule's selector, used to desugar each
    // nested selector.
    //
    // The parent's own declarations are those before its first nested style rule or group, and a group has
    // none. Each later run of them, and each in a group, becomes a "nested declarations rule"
    // (§"nested-declarations") in its place among the nested rules. That takes the parent selector as it
    // is: `&` would lose a pseudo-element, and give each selector of a list the weight of the heaviest.
    // An @scope is such a group as well, with its scoping root for a parent.
    private (CssDeclarationBlock Declarations, List<CssRule> NestedRules) ParseStyleRuleBlock(
        string text, int sourceOffset, Nesting nesting, bool isGroup = false)
    {
        var declarations = new List<CssDeclaration>();
        var nestedRules = new List<CssRule>();
        var position = 0;

        // Whether the next declaration is still the parent's own.
        var isOwn = !isGroup;

        // The declarations for the next nested declarations rule, and where they are in the text.
        var run = new List<CssDeclaration>();
        var runStart = 0;
        var runEnd = 0;

        void EndRun()
        {
            isOwn = false;
            if (run.Count == 0)
                return;

            nestedRules.Add(new CssStyleRule(
                CssSelectorParser.Parse(nesting.Parent ?? ScopingRoot),
                new CssDeclarationBlock(run),
                new CssSourceRange(sourceOffset + runStart, text.AsSpan(runStart, runEnd - runStart).TrimEnd().Length))
            {
                ParentRule = nesting.ParentRule,
            });
            run.Clear();
        }

        while (position < text.Length)
        {
            SkipTrivia(text, ref position);
            if (position >= text.Length)
                break;

            // Nested conditional group / at-rule (e.g. `@media (...) { ... }`) — parse it with
            // the parent selector so its inner rules desugar, and flatten it out as a sibling.
            if (text[position] == '@')
            {
                var atRule = ParseAtRule(text, ref position, sourceOffset, nesting);
                if (atRule is null)
                    continue;

                if (atRule.Name.Equals("import", StringComparison.OrdinalIgnoreCase))
                {
                    AddDiagnostic(
                        "CSS1005",
                        atRule.HasBlock ? "@import rule cannot have a block." : "Misplaced @import rule was ignored.",
                        CssDiagnosticSeverity.Warning,
                        atRule.Range.Start,
                        atRule.Range.Length);
                    continue;
                }

                EndRun();
                nestedRules.Add(atRule);
                continue;
            }

            // CSS Syntax 3 §"consume-qualified-rule": what starts like a custom property is one, even
            // `--x:hover { … }`, and never a nested rule. A `{` in it belongs to the value.
            var (delimiterIndex, delimiter) = StartsCustomProperty(text, position)
                ? (FindOutsideBlocks(text, position, ';'), ';')
                : FindTopLevelDelimiter(text, position, '{', ';');

            // So does the one of `color: { a: var(--x) };`, where the block is all of the value.
            if (delimiter == '{' && IsWholeValue(text, position, delimiterIndex))
                (delimiterIndex, delimiter) = (FindOutsideBlocks(text, delimiterIndex, ';'), ';');

            // A `;` before any `{` closes a declaration. With no further `{` or `;`, the remainder
            // is a trailing declaration with no semicolon.
            if (delimiter != '{')
            {
                // Past a nested rule or group, declarations have to win over what is in it:
                // `.btn { & { color: red } color: green }` is green.
                if (run.Count == 0)
                    runStart = position;
                runEnd = delimiterIndex < 0 ? text.Length : delimiterIndex;
                AddDeclarationFromSegment(text[position..runEnd], sourceOffset + position, isOwn ? declarations : run);
                position = runEnd + 1;
                continue;
            }

            // A `{` first: this segment is a nested style rule. Its prelude is the nested
            // selector list; desugar it against the parent and recurse into its block.
            var rawPrelude = text[position..delimiterIndex];
            var prelude = CssSyntax.TrimPreservingEscapes(CssSyntax.RemoveComments(rawPrelude));
            var ruleStart = position;
            var close = FindClosingBrace(text, delimiterIndex);
            var ruleEnd = close + 1;
            if (close < 0)
            {
                AddDiagnostic(
                    "CSS1002",
                    "Unterminated nested style rule.",
                    CssDiagnosticSeverity.Error,
                    sourceOffset + ruleStart,
                    text.Length - ruleStart);
                close = ruleEnd = text.Length;
            }

            var nestedSelector = ResolveSelector(prelude, nesting);
            var selectors = CssSelectorParser.Parse(nestedSelector);
            if (selectors.Selectors.Count == 0)
            {
                // No selector in the prelude (e.g. a stray `{ ... }`, or a lone comma): skip the block
                // rather than emit an all-matching rule.
                position = ruleEnd;
                continue;
            }

            if (IsDroppedForItsList(rawPrelude, selectors, sourceOffset + ruleStart, ruleEnd - ruleStart))
            {
                position = ruleEnd;
                continue;
            }

            var blockStart = delimiterIndex + 1;
            var (childDeclarations, childNested) = ParseStyleRuleBlock(
                text[blockStart..close], sourceOffset + blockStart, nesting.InRule(nestedSelector, prelude));

            EndRun();
            nestedRules.Add(new CssStyleRule(
                selectors,
                childDeclarations,
                new CssSourceRange(sourceOffset + ruleStart, ruleEnd - ruleStart)) { ParentRule = nesting.ParentRule });
            nestedRules.AddRange(childNested);
            position = ruleEnd;
        }

        EndRun();
        return (new CssDeclarationBlock(declarations), nestedRules);
    }

    // The at-rules that hold rules, and in a style rule declarations as well.
    internal static bool IsGroup(string name) =>
        name is "media" or "supports" or "layer" or "container" or "scope" or "starting-style";

    // Whether an at-rule is valid in a block in <paramref name="nesting"/>. Two that are no groups can be where only
    // groups should be, as in Chromium 159: an @view-transition, and a layer statement in an @scope.
    private static bool IsValidIn(Nesting nesting, string name, bool hasBlock) =>
        !nesting.TakesOnlyGroups ||
        (hasBlock ? IsGroup(name) || name is "view-transition" : name is "layer" && nesting.Parent is null);

    // The selector list of a rule in <paramref name="nesting"/>, or the <scope-start> of an @scope there,
    // without the style rule that it is relative to.
    private static string ResolveSelector(string selectorList, Nesting nesting) =>
        nesting.Parent is { } parent ? DesugarNestedSelector(selectorList, parent, nesting.InScope)
        : nesting.InScope ? SubstituteScopingRoot(selectorList)
        : selectorList;

    // The prelude of an @scope in <paramref name="nesting"/> without the style rule around it (CSS Nesting 1
    // §"nesting-at-scope"), or null for one that does not fit the grammar, which the cascade does not apply.
    // The <scope-start> is relative to that style rule, as the selector of a rule in its place would be. The
    // <scope-end> is relative to the scoping root, as the rules in the @scope are.
    private static string? ResolveScopePrelude(string prelude, Nesting nesting)
    {
        if (!CssomRuleMetadata.TryParseScopePrelude(prelude, out var scope))
            return null;

        // Outside of style rules `&` is for the scoping root there is, if only that of the document.
        var start = scope.Start is null ? null : $"({SubstituteScopingRoot(ResolveSelector(scope.Start, nesting))})";
        var end = scope.End is null ? null : $"to ({SubstituteScopingRoot(scope.End)})";
        return start is not null && end is not null ? $"{start} {end}" : start ?? end ?? string.Empty;
    }

    private static string SubstituteScopingRoot(string selectorList) =>
        SubstituteNestingSelector(selectorList, ScopingRoot, needsWrapping: false);

    // CSS Nesting Level 1 §"nest-desugaring": rewrites a nested selector list so it is absolute
    // with respect to <paramref name="parentSelector"/>. Each nested complex selector that
    // contains the nesting selector `&` has it replaced by the parent. One that does not, or that
    // starts with a combinator, is relative and is read as if it began with an `&` (so `.child` under
    // `.parent` becomes `.parent .child`, `> .child` becomes `.parent > .child`, and `+ &` becomes
    // `.parent + .parent`). A multi-selector parent is wrapped in `:is(...)` so it acts as one
    // unit and keeps its combined specificity. So is a parent that names a pseudo-element, which `&`
    // cannot stand for (§"nest-selector"): `:is(.btn::before)` matches nothing, while `.dark .btn::before`
    // would style the box from a `.dark &` nested in the rule for it.
    //
    // <paramref name="inScope"/>: the parent is a rule in an @scope, so that it may be relative to the
    // scoping root without saying so. At the start of a selector it still is. That has to be spelled out
    // anywhere else, in a list, and beside a :scope, which makes the whole selector an absolute one.
    private static string DesugarNestedSelector(string nestedSelectorList, string parentSelector, bool inScope)
    {
        var parent = CssSyntax.TrimPreservingEscapes(parentSelector);
        var parentIsList = CountTopLevel(parent, ',') > 0;
        var needsWrapping = parentIsList || CssSelectorParser.NamesPseudoElement(parent);

        var builder = new System.Text.StringBuilder();
        var first = true;
        foreach (var candidate in CssSyntax.SplitTopLevel(nestedSelectorList, ','))
        {
            var nested = CssSyntax.TrimPreservingEscapes(candidate);
            if (nested.Length == 0)
                continue;
            if (!first)
                builder.Append(", ");
            first = false;
            if (nested[0] is '>' or '+' or '~' || !ContainsNestingSelector(nested))
                nested = "& " + nested;
            var needsScopingRoot = inScope &&
                (parentIsList || ContainsNestingSelector(nested[1..]) || CssSelectorParser.NamesScope(nested));
            builder.Append(SubstituteNestingSelector(
                nested, needsScopingRoot ? SpellOutScopingRoot(parent) : parent, needsWrapping));
        }

        return builder.ToString();
    }

    // The selectors of a rule in an @scope, each with the scoping root that it is relative to. That adds no
    // weight.
    private static string SpellOutScopingRoot(string selectorList) =>
        string.Join(", ", CssSyntax.SplitTopLevel(selectorList, ',').Select(static selector =>
            CssSelectorParser.IsRelativeToScope(selector) ? $"{ScopingRoot} {selector.TrimStart()}" : selector.TrimStart()));

    // Whether the selector contains a top-level `&` nesting selector (ignoring any that appear
    // inside a quoted string, e.g. an attribute value, and any that is escaped and so part of a
    // name, e.g. Tailwind's `.\[\&\>p\]\:mt-0`).
    private static bool ContainsNestingSelector(string selector)
    {
        char quote = '\0';
        for (var index = 0; index < selector.Length; index++)
        {
            var character = selector[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }
            if (character is '"' or '\'')
                quote = character;
            else if (CssSyntax.IsValidEscape(selector, index))
                index++;
            else if (character == '&')
                return true;
        }
        return false;
    }

    // Replaces every `&` nesting selector (outside quoted strings, and not escaped) with the parent.
    // `&` is `:is()` around the parent's selector (§"nest-selector"). Where the text of the selector alone
    // means the same, that is put in instead, which is quicker to match.
    private static string SubstituteNestingSelector(string selector, string parent, bool needsWrapping)
    {
        var builder = new System.Text.StringBuilder(selector.Length + parent.Length);
        char quote = '\0';
        var startsCompound = true;
        for (var index = 0; index < selector.Length; index++)
        {
            var character = selector[index];
            if (quote != '\0')
            {
                builder.Append(character);
                if (character == '\\' && index + 1 < selector.Length)
                    builder.Append(selector[++index]);
                else if (character == quote)
                    quote = '\0';
                continue;
            }
            if (character is '"' or '\'')
            {
                quote = character;
                builder.Append(character);
            }
            else if (CssSyntax.IsValidEscape(selector, index))
            {
                var end = CssSyntax.ConsumeEscape(selector, index);
                builder.Append(selector, index, end - index);
                index = end - 1;
            }
            else if (character == '&')
            {
                var nameEnd = CssSelectorParser.ConsumeName(selector, index + 1);
                if (nameEnd > index + 1)
                {
                    // `&-primary` makes a class name in Sass. In CSS it is invalid, so nothing may match it.
                    builder.Append(":is()");
                    index = nameEnd - 1;
                }
                else if (!needsWrapping && (StartsSelector(selector, index) || MeansTheSameUnwrapped(parent, startsCompound)))
                    builder.Append(parent);
                else
                    builder.Append(":is(").Append(parent).Append(')');
            }
            else
                builder.Append(character);
            startsCompound = character is '>' or '+' or '~' or '(' or ',' || char.IsWhiteSpace(character);
        }
        return builder.ToString();
    }

    // Whether nothing comes before the `&` at <paramref name="index"/> in its selector, which is the nested one
    // or, as in `a:not(&)`, one in the argument of a pseudo-class. An `:is()` is not only needless there. It
    // drops a parent that is invalid, and `a:not(:is(.nav :bogus))` matches every link. In a `:has()` something
    // always comes before, the element it is on: `p:has(.nav .item)` needs the `.nav` inside the p too.
    private static bool StartsSelector(string selector, int index)
    {
        var before = selector.AsSpan(0, index).TrimEnd();
        return before.IsEmpty ||
            (before is [.., not '\\', '(' or ','] && !before.Contains(":has(", StringComparison.OrdinalIgnoreCase));
    }

    // Whether the text of <paramref name="parent"/>, a single selector, means the same as `:is()` around it in the
    // place of an `&` that something comes before. With a combinator in it, it does not: `& + &` would be
    // `.nav .item + .nav .item`, a `.nav` beside an `.item`. With a type selector it only does at the start of a
    // compound: `.x&` would be `.xli`.
    private static bool MeansTheSameUnwrapped(string parent, bool startsCompound)
    {
        var compounds = CssSelectorParser.AnalyzeStructure(parent).Compounds;
        return compounds.Count == 1 && (startsCompound || compounds[0].TypeSelectorEnd == compounds[0].Start);
    }

    // Counts occurrences of a separator at the top level (outside parens/brackets/quotes),
    // used to detect a comma-separated parent selector list.
    private static int CountTopLevel(string text, char separator)
    {
        var count = 0;
        foreach (var _ in CssSyntax.SplitTopLevel(text, separator))
            count++;
        return count - 1;
    }

    // Finds the first of the delimiters outside ( ), [ ], strings, escapes and comments. A { } counts only in one
    // of the former. As in FindClosingBrace below, the innermost open bracket ends at its own closer, and any
    // other closer is a stray token: the ) of `width: 1px); color: red` closes nothing, and the ; after it ends
    // the declaration all the same.
    private static (int Index, char Character) FindTopLevelDelimiter(string text, int start, params char[] delimiters)
    {
        Stack<char>? closers = null;
        char quote = '\0';
        for (var index = start; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }
            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }
            // CSS Syntax §4.3.7: outside a string, `\` followed by anything but a
            // newline is a valid escape and the escaped code point is part of the
            // token, never a delimiter.  Without this a declaration value such as
            // `error: \}` would end the rule at the escaped brace.
            if (CssSyntax.IsValidEscape(text, index))
            {
                index++;
                continue;
            }
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (close < 0)
                    return (-1, '\0');
                index = close + 1;
                continue;
            }

            // The `/*` of `url(http://x.test/a/*b.png)` opens no comment, nor the `[` of `url(a[b.png)` a
            // block. Taken for one, either hid the end of the declaration, and with it the rest of the sheet.
            if (character == '(') { (closers ??= new()).Push(')'); index = CssSyntax.SkipUrlAddress(text, index); }
            else if (character == '[') (closers ??= new()).Push(']');
            else if (closers is { Count: > 0 })
            {
                if (character == '{') closers.Push('}');
                else if (character == closers.Peek()) closers.Pop();
            }
            else if (delimiters.Contains(character))
                return (index, character);
        }
        return (-1, '\0');
    }

    // As FindTopLevelDelimiter, but { } blocks are passed over like ( ) and [ ], as the value of a custom
    // property may hold them: `--x: { a: b; c: d };` ends at the second `;`.
    private static int FindOutsideBlocks(string text, int start, char delimiter)
    {
        while (true)
        {
            var (index, character) = FindTopLevelDelimiter(text, start, '{', delimiter);
            if (character != '{')
                return index;

            var close = FindClosingBrace(text, index);
            if (close < 0)
                return -1;
            start = close + 1;
        }
    }

    // CSS Syntax §"consume a simple block": the end of the rule's { } block is
    // the matching }, but ( ) and [ ] blocks nested inside are themselves
    // consumed as balanced blocks — so a } (or ]) that is not the mirror of the
    // innermost still-open block is a stray token, not a block terminator.  A
    // brace-only depth count stops at the first } that actually sits inside an
    // unclosed ( … ) or [ … ], splitting one rule into two and letting a later
    // rule (e.g. `body { background: red }`) apply when it should have been
    // swallowed (WPT css/CSS2/fonts/font-family-invalid-characters-002/004).
    // The answer is -1 when the text ends first.  That closes the block too: a
    // parse error, but its content counts up to the last character, as there is
    // no } to leave out.
    private static int FindClosingBrace(string text, int open)
    {
        var stack = new Stack<char>();
        char quote = '\0';
        for (var index = open; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
                continue;
            }
            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }
            // CSS Syntax §4.3.7: an escaped `\}` (or `\{`, `\)`, …) is an ident
            // code point, not a block delimiter — see FindTopLevelDelimiter above.
            if (CssSyntax.IsValidEscape(text, index))
            {
                index++;
                continue;
            }
            if (character == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var commentEnd = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (commentEnd < 0)
                    return -1;
                index = commentEnd + 1;
                continue;
            }
            if (character == '(')
                index = CssSyntax.SkipUrlAddress(text, index);

            switch (character)
            {
                case '{':
                case '(':
                case '[':
                    stack.Push(character);
                    break;
                case '}':
                case ')':
                case ']':
                    // Only a closer that mirrors the innermost open block pops it;
                    // a mismatched closer is a stray token and is ignored.  The
                    // stack can only empty by matching the initial '{', so that
                    // position is the rule block's closing brace.
                    if (stack.Count > 0 && Mirror(stack.Peek()) == character)
                    {
                        stack.Pop();
                        if (stack.Count == 0)
                            return index;
                    }
                    break;
            }
        }
        return -1;

        static char Mirror(char opener) => opener switch
        {
            '{' => '}',
            '(' => ')',
            '[' => ']',
            _ => '\0',
        };
    }

    private static int FindTopLevelColon(string text)
    {
        var result = FindTopLevelDelimiter(text, 0, ':');
        return result.Index;
    }

    // Whether a custom property starts at <paramref name="position"/>: a name that begins with two hyphens,
    // and a colon with nothing but white space and comments before it.
    private static bool StartsCustomProperty(string text, int position)
    {
        var hyphensEnd = CustomPropertyHyphensEnd(text, position);
        if (hyphensEnd < 0)
            return false;

        position = CssSelectorParser.ConsumeName(text, hyphensEnd);
        SkipTrivia(text, ref position);
        return position < text.Length && text[position] == ':';
    }

    // Whether the {} block at <paramref name="open"/> is all of the value of a declaration that starts at
    // <paramref name="start"/>. A `!` after it is that of an `!important`, or else makes the declaration malformed.
    private static bool IsWholeValue(string text, int start, int open)
    {
        var name = CssSyntax.RemoveComments(text[start..open]).TrimEnd();
        if (name.Length == 0 || FindTopLevelColon(name) != name.Length - 1)
            return false;

        var close = FindClosingBrace(text, open);
        var end = close < 0 ? text.Length : close + 1;
        SkipTrivia(text, ref end);
        return end == text.Length || text[end] is ';' or '!';
    }

    // The index past the two hyphens at <paramref name="index"/> that the name of a custom property begins
    // with, or -1. They may be escaped: `\--x` and `\2d-x` are both `--x`.
    private static int CustomPropertyHyphensEnd(string text, int index)
    {
        for (var hyphens = 0; hyphens < 2; hyphens++)
        {
            if (index < text.Length && text[index] == '-')
            {
                index++;
                continue;
            }

            if (!CssSyntax.IsValidEscape(text, index))
                return -1;
            var escapeEnd = CssSyntax.ConsumeEscape(text, index);
            if (RendererStyleQueries.UnescapeIdentifier(text[index..escapeEnd]) != "-")
                return -1;
            index = escapeEnd;
        }
        return index;
    }

    private static bool TryRemoveImportant(ref string value, bool keepsText)
    {
        var bang = value.LastIndexOf('!');
        if (bang < 0)
            return false;
        if (!value[(bang + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
            return false;
        // An escaped `!` introduces nothing, and one in a block that is left open is the block's.
        if (keepsText && FindOutsideBlocks(value, 0, '!') != bang)
            return false;
        value = value[..bang].TrimEnd();
        return true;
    }

    /// <summary>
    /// Whether the value still carries a top-level <c>!</c> after <c>!important</c> has been
    /// taken off — the mark of a malformed declaration (CSS2.1 §4.1.9).
    /// </summary>
    /// <remarks>
    /// Only bangs outside strings, <c>url()</c> and other function arguments count: a
    /// <c>content: "!"</c> or a <c>url(a!b.png)</c> is perfectly valid. So is one inside a block, such as
    /// <c>{ a: b !important }</c>. Whether the property may have the block is for
    /// <see cref="HasStrayBlock"/> to say.
    /// </remarks>
    private static bool HasStrayBang(string value) =>
        value.Contains('!', StringComparison.Ordinal) && FindOutsideBlocks(value, 0, '!') >= 0;

    /// <summary>
    /// Whether <paramref name="value"/> has a <c>{}</c> block that makes it invalid for every property but a
    /// custom one: <c>red { }</c>, <c>{ a: b }</c>. A block inside of <c>()</c> or <c>[]</c> is not looked at,
    /// and a brace in a string, an escape or the address of a url makes none.
    /// </summary>
    /// <remarks>
    /// CSS Syntax 3, "consume a declaration": beside such a block there may only be white space. One that is
    /// the whole value is left for the property to take, and none does. With a <c>var()</c> or an <c>env()</c>
    /// in it that shows only when it is substituted, which is too late for an earlier declaration to come back
    /// (CSS Variables 1 §3), so it is not invalid yet.
    /// </remarks>
    public static bool HasStrayBlock(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var open = value.Contains('{', StringComparison.Ordinal) ? FindTopLevelDelimiter(value, 0, '{').Index : -1;
        if (open < 0)
            return false;

        var close = FindClosingBrace(value, open);
        var isWholeValue = value.AsSpan(0, open).IsWhiteSpace() &&
            (close < 0 || value.AsSpan(close + 1).IsWhiteSpace());
        return !isWholeValue || !(value.Contains("var(", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("env(", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsValidPropertyName(string name)
    {
        if (name.Length == 0)
            return false;
        if (name.StartsWith("--", StringComparison.Ordinal))
            return name.Length > 2;
        return name.All(character =>
            char.IsLetterOrDigit(character) ||
            character is '-' or '_' ||
            character >= 0x80);
    }

    private static void SkipTrivia(string text, ref int position)
    {
        while (position < text.Length)
        {
            if (char.IsWhiteSpace(text[position]))
            {
                position++;
                continue;
            }
            if (position + 1 < text.Length && text[position] == '/' && text[position + 1] == '*')
            {
                var close = text.IndexOf("*/", position + 2, StringComparison.Ordinal);
                position = close < 0 ? text.Length : close + 2;
                continue;
            }
            break;
        }
    }

    // Skips a `<!--` or a `-->`. Old pages have them around the content of a <style>, to hide it from browsers
    // that did not know the element.
    private static bool TrySkipCommentMark(string text, ref int position)
    {
        var rest = text.AsSpan(position);
        var length = rest.StartsWith("<!--") ? 4 : rest.StartsWith("-->") ? 3 : 0;
        position += length;
        return length > 0;
    }

    // Whether a style rule is dropped because its list of selectors is invalid as a whole, and reports it then.
    // Nothing would notice later on. The matcher skips what it does not model, and `a), b` would be for every a
    // and every b. An empty entry, such as the one behind the comma of `a, { … }`, is left out of the list, and
    // the rule would be for every a. Only the white space of CSS is nothing: a no-break space is the name of an
    // element, if one that no page has.
    //
    // What is no declaration for its block comes here too: `transition: color 1s, i { … }` would be for every i.
    //
    // In the list of an :is() or a :where() only the entry is invalid. A stray closer there is not told apart.
    private bool IsDroppedForItsList(string prelude, CssSelectorList selectors, int start, int length)
    {
        if (CssSyntax.HasStrayCloser(prelude))
        {
            ReportStrayCloser(start, length);
            return true;
        }

        if (HasColonWithoutName(prelude))
        {
            AddDiagnostic(
                "CSS1001",
                "Rule with a colon and no name behind it in its selectors was ignored.",
                CssDiagnosticSeverity.Error,
                start,
                length);
            return true;
        }

        // One selector more than commas leaves no entry to be empty. Nearly every list is like that, and need not
        // be split again.
        if (prelude.AsSpan().Count(',') < selectors.Selectors.Count ||
            !CssSyntax.SplitTopLevel(CssSyntax.RemoveComments(prelude), ',')
                .Any(static entry => entry.All(CssSyntax.IsWhitespace)))
        {
            return false;
        }

        AddDiagnostic(
            "CSS1001",
            "Rule with an empty entry in its list of selectors was ignored.",
            CssDiagnosticSeverity.Error,
            start,
            length);
        return true;
    }

    // Whether a colon in the selectors has something else right behind it than the name of a pseudo-class or a
    // pseudo-element, as in `color: red` and `width:1px`. Which names there are is not known here, so that
    // `color:red` may be a selector.
    private static bool HasColonWithoutName(string prelude)
    {
        // Every rule is asked, and nearly every colon has a name behind it, whatever it is in. That is quick to see.
        var colon = prelude.IndexOf(':');
        while (colon >= 0 && IsBeforeName(prelude, colon))
            colon = prelude.IndexOf(':', colon + 1);
        if (colon < 0)
            return false;

        // One in a string, in brackets or in a comment is not the selectors' own.
        var selectors = CssSyntax.RemoveComments(prelude);
        for (colon = FindTopLevelColon(selectors); colon >= 0; colon = FindTopLevelDelimiter(selectors, colon + 1, ':').Index)
        {
            if (!IsBeforeName(selectors, colon))
                return true;
        }
        return false;

        static bool IsBeforeName(string text, int colon)
        {
            var name = colon + 1;
            if (name < text.Length && text[name] == ':')
                name++;
            return name < text.Length && (CssSyntax.IsNameStart(text[name]) || text[name] is '-' or '\\');
        }
    }

    // For a rule that is dropped because a closer in its prelude closes nothing.
    private void ReportStrayCloser(int start, int length) =>
        AddDiagnostic("CSS1001", "Rule with an unmatched bracket in its prelude was ignored.", CssDiagnosticSeverity.Error, start, length);

    private void AddDiagnostic(string code, string message, CssDiagnosticSeverity severity, int start, int length) =>
        _diagnostics.Add(new CssDiagnostic(code, message, severity, new CssSourceRange(start, Math.Max(0, length))));
}
