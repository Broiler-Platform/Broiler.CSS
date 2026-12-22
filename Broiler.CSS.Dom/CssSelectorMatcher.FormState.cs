using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

// What the form pseudo-classes ask of an element: :enabled and :disabled, :checked and :indeterminate,
// :default, :read-only and :read-write, :required and :optional, :placeholder-shown, and the validity ones
// with :in-range and :out-of-range, which follow HTML's constraint validation.
public sealed partial class CssSelectorMatcher
{
    private static bool IsFormControl(DomElement element) => IsNamed(element, "input", "button", "select", "textarea");

    /// <summary>The control's value: the provider's live one, or its markup's.</summary>
    /// <remarks>
    /// A number or a date that cannot be read as one is no value: <c>&lt;input type=number value=abc&gt;</c> is
    /// empty (HTML's value sanitization). A live value is left alone, for what a user has typed so far.
    /// </remarks>
    private string ValueOf(DomElement element)
    {
        if (stateProvider?.GetValue(element) is { } live)
            return live;

        if (IsNamed(element, "textarea"))
            return element.TextContent;

        var value = element.GetAttribute("value") ?? string.Empty;
        return IsNamed(element, "input") && element.GetAttribute("type") is { } type &&
            IsNumericType(type) && !TryReadNumber(type, value, out _)
                ? string.Empty
                : value;
    }

    /// <summary>
    /// The controls <c>:user-valid</c> and <c>:user-invalid</c> can match: an input, a text area or a
    /// select that takes part in constraint validation.
    /// </summary>
    private static bool IsUserValidityCandidate(DomElement element) =>
        IsNamed(element, "input", "textarea", "select") && IsConstraintValidationCandidate(element);

    /// <summary>
    /// <c>:placeholder-shown</c>: a text area, or an input of a type that shows a placeholder, with a
    /// placeholder to show and nothing in it.
    /// </summary>
    private bool IsPlaceholderShown(DomElement element)
    {
        if (!IsNamed(element, "textarea") && !(IsNamed(element, "input") && ShowsPlaceholder(element)))
            return false;

        return element.GetAttribute("placeholder") is { Length: > 0 } && ValueOf(element).Length == 0;
    }

    /// <summary>The <c>input</c> types with a placeholder: the text-like ones and <c>number</c>.</summary>
    private static bool ShowsPlaceholder(DomElement input) =>
        input.GetAttribute("type") is not { } type || IsTextLikeType(type) || AsciiEquals(type, "number");

    /// <summary>The <c>input</c> types a user types free text into, which <c>minlength</c> and <c>maxlength</c> apply to.</summary>
    private static bool IsTextLikeType(string type) =>
        AsciiEquals(type, "text") || AsciiEquals(type, "search") || AsciiEquals(type, "url")
            || AsciiEquals(type, "tel") || AsciiEquals(type, "email") || AsciiEquals(type, "password");
    private static bool IsCheckable(DomElement element) => IsNamed(element, "input") && element.GetAttribute("type") is { } type && (AsciiEquals(type, "checkbox") || AsciiEquals(type, "radio"));

    /// <summary>A checkbox's or a radio button's checkedness: the provider's live one, or its markup's.</summary>
    private bool IsChecked(DomElement element) => stateProvider?.IsChecked(element) ?? element.HasAttribute("checked");

    /// <summary>
    /// Whether a script has set the <c>indeterminate</c> property of a checkbox, which is then drawn as neither
    /// checked nor unchecked. No markup does that.
    /// </summary>
    private bool IsIndeterminateCheckbox(DomElement element) =>
        IsInputOfType(element, "checkbox") && HasElementState(element, CssElementState.Indeterminate);

    private static bool IsInputOfType(DomElement element, string type) =>
        IsNamed(element, "input") && element.GetAttribute("type") is { } actual && AsciiEquals(actual, type);

    /// <summary>
    /// <c>:indeterminate</c> (HTML §4.16.3): such a checkbox, a radio button while none of its group is checked,
    /// and a progress bar without a value.
    /// </summary>
    private bool IsIndeterminate(DomElement element)
    {
        if (IsNamed(element, "progress"))
            return !element.HasAttribute("value");

        return IsIndeterminateCheckbox(element) ||
            (IsInputOfType(element, "radio") && !IsChecked(element) && !IsAnotherOfItsGroupChecked(element));
    }

    /// <summary>
    /// Whether the user has the choice between <paramref name="radio"/> and a radio button that is checked. The
    /// group (HTML §4.10.5.1.16) are those with its name, in the same form or all in none, and in the same tree.
    /// One without a name is in a group of its own.
    /// </summary>
    private bool IsAnotherOfItsGroupChecked(DomElement radio)
    {
        if (radio.GetAttribute("name") is not { Length: > 0 } name)
            return false;

        // The form comes last, as it takes the longest to find.
        var form = FormOwnerOf(radio);
        return radio.GetRootNode().Descendants().OfType<DomElement>().Any(other =>
            IsInputOfType(other, "radio") && other.GetAttribute("name") == name && IsChecked(other) &&
            ReferenceEquals(FormOwnerOf(other), form));
    }

    /// <summary>
    /// HTML §4.10.17.3: the form <paramref name="control"/> belongs to. That is the one its <c>form</c>
    /// attribute names, wherever it is, and without the attribute the nearest one around it.
    /// </summary>
    private static DomElement? FormOwnerOf(DomElement control)
    {
        if (control.GetAttribute("form") is { } id)
            return id.Length > 0 && ElementById(control.GetRootNode(), id) is { } named && IsNamed(named, "form") ? named : null;

        var ancestor = control.ParentElement;
        while (ancestor is not null && !IsNamed(ancestor, "form"))
            ancestor = ancestor.ParentElement;
        return ancestor;

        // A document has an index of its ids, and a shadow tree has none.
        static DomElement? ElementById(DomNode root, string id) => root is DomDocument document
            ? document.GetElementById(id)
            : root.Descendants().OfType<DomElement>().FirstOrDefault(element => element.Id == id);
    }

    /// <summary>
    /// <c>:default</c> (HTML §4.16.3): what a form starts with, whatever the user has done since. That is a
    /// checkbox or a radio button its markup checks, an option its markup selects, and the first submit
    /// button of a form, which the Enter key presses, even a disabled one.
    /// </summary>
    private static bool IsDefault(DomElement element)
    {
        if (IsNamed(element, "option"))
            return element.HasAttribute("selected");

        if (IsCheckable(element))
            return element.HasAttribute("checked");

        return IsSubmitButton(element) && FormOwnerOf(element) is { } form &&
            ReferenceEquals(element, element.GetRootNode().Descendants().OfType<DomElement>().First(other =>
                IsSubmitButton(other) && ReferenceEquals(FormOwnerOf(other), form)));
    }

    private static bool IsSubmitButton(DomElement element)
    {
        if (!IsNamed(element, "button"))
            return IsInputOfType(element, "submit") || IsInputOfType(element, "image");

        return element.GetAttribute("type")?.ToLowerInvariant() switch
        {
            "submit" => true,
            "button" or "reset" => false,
            // Without one of these types it submits its form, unless it has a command to give.
            _ => !element.HasAttribute("command") && !element.HasAttribute("commandfor"),
        };
    }

    /// <summary>
    /// <c>:read-write</c> (HTML §4.16.3): a text field that is neither read-only nor disabled, and any other
    /// element whose content the user can edit.
    /// </summary>
    private static bool IsReadWrite(DomElement element)
    {
        if (!IsHtmlElement(element))
            return false;

        return IsNamed(element, "input", "textarea")
            ? !IgnoresReadOnlyAttribute(element) && !element.HasAttribute("readonly") && !IsActuallyDisabled(element)
            : IsEditable(element);
    }

    /// <summary>The <c>input</c> types without a text to edit, which <c>readonly</c> does not apply to.</summary>
    private static bool IgnoresReadOnlyAttribute(DomElement element) =>
        IsNamed(element, "input") && element.GetAttribute("type")?.ToLowerInvariant() is
            "checkbox" or "radio" or "range" or "color" or "file" or "hidden" or "submit" or "image" or "reset" or "button";

    /// <summary>
    /// Whether <paramref name="element"/> is in an area the user can edit: the nearest <c>contenteditable</c> on
    /// it or on an HTML element around it says yes. A value that is none leaves it to the next.
    /// </summary>
    private static bool IsEditable(DomElement element)
    {
        for (var node = element; node is not null && IsHtmlElement(node); node = node.ParentElement)
        {
            switch (node.GetAttribute("contenteditable")?.ToLowerInvariant())
            {
                case "" or "true" or "plaintext-only":
                    return true;
                case "false":
                    return false;
            }
        }

        return false;
    }

    internal static bool IsHtmlElement(DomElement element) =>
        element.NamespaceUri is null or "http://www.w3.org/1999/xhtml";

    // ───────────────── HTML §4.10.16: constraint validation ─────────────────
    //
    // :valid/:invalid used to fall through to the recognized-but-unmodeled default and so matched
    // EVERY element — including <html> and <body>, whose background propagates to the canvas. A
    // bare `:invalid { background-color: … }` (the idiom WPT's form-validation tests use, with no
    // tag qualifier) therefore painted the whole page instead of the failing control: WPT
    // html/semantics/forms/constraints/form-validation-validity-textarea-defaultValue rendered a
    // fully pink canvas against a reference with four pink boxes on white (issue #1552 problem 21).
    // Matching is a strict narrowing of the lenient default, so it can only remove matches.
    //
    // Every rule below is what the reference browser does, measured on 43 constructed cases.

    /// <summary>The <c>input</c> types barred from constraint validation (HTML §4.10.5.3): they
    /// carry no constraints at all, so they match neither <c>:valid</c> nor <c>:invalid</c>.
    /// <c>submit</c> is deliberately absent — the reference browser reports a submit button
    /// <c>:valid</c>.</summary>
    private static bool IsBarredInputType(DomElement element) =>
        element.GetAttribute("type") is { } type &&
        (AsciiEquals(type, "hidden") || AsciiEquals(type, "reset")
            || AsciiEquals(type, "button") || AsciiEquals(type, "image"));

    /// <summary>The <c>input</c> types that ignore the <c>required</c> attribute, so they are
    /// <c>:optional</c> even when it is present.</summary>
    private static bool IgnoresRequiredAttribute(DomElement element) =>
        element.GetAttribute("type") is { } type &&
        (AsciiEquals(type, "hidden") || AsciiEquals(type, "reset") || AsciiEquals(type, "button")
            || AsciiEquals(type, "image") || AsciiEquals(type, "submit")
            || AsciiEquals(type, "color") || AsciiEquals(type, "range"));

    /// <summary>Whether the element is disabled for validation: its own <c>disabled</c> attribute,
    /// or an ancestor <c>&lt;fieldset disabled&gt;</c>, which disables the controls it contains.
    /// </summary>
    private static bool IsDisabledForValidation(DomElement element) => IsActuallyDisabled(element);

    /// <summary>The elements HTML lets be disabled: the listed controls a fieldset disables, the fieldset, and an optgroup or option.</summary>
    private static bool CanBeDisabled(DomElement element) =>
        IsNamed(element, "button", "input", "select", "textarea", "fieldset", "optgroup", "option");

    /// <summary>
    /// HTML §4.10.18.5, §4.10.15, §4.10.9 and §4.10.10: whether <paramref name="element"/> is disabled --
    /// its own <c>disabled</c>; for an option, a disabled optgroup parent; for anything else, a disabled
    /// fieldset it is in, unless it is in that fieldset's first legend.
    /// </summary>
    /// <remarks>
    /// A control in the first legend of a disabled fieldset is enabled, and so took part in constraint
    /// validation, which the fieldset test this replaces missed: it barred the legend's controls too.
    /// </remarks>
    private static bool IsActuallyDisabled(DomElement element)
    {
        if (element.HasAttribute("disabled"))
            return true;

        if (IsNamed(element, "optgroup"))
            return false;

        if (IsNamed(element, "option"))
            return element.ParentNode is DomElement parent && IsNamed(parent, "optgroup") && parent.HasAttribute("disabled");

        var child = element;
        for (var node = element.ParentNode; node is DomElement ancestor; child = ancestor, node = ancestor.ParentNode)
        {
            if (IsNamed(ancestor, "fieldset") && ancestor.HasAttribute("disabled") && !ReferenceEquals(child, FirstLegendChild(ancestor)))
                return true;
        }

        return false;
    }

    /// <summary>The first <c>legend</c> child of <paramref name="fieldset"/>, whose contents its <c>disabled</c> leaves alone.</summary>
    private static DomElement? FirstLegendChild(DomElement fieldset)
    {
        foreach (var child in fieldset.ChildNodes)
        {
            if (child is DomElement element && IsNamed(element, "legend"))
                return element;
        }

        return null;
    }

    /// <summary>
    /// HTML §4.10.16.3: the elements <c>:valid</c>/<c>:invalid</c> can match — a
    /// <c>&lt;form&gt;</c> or <c>&lt;fieldset&gt;</c>, which take their state from the controls
    /// they contain, or a listed control that is a candidate for constraint validation. Disabled
    /// and readonly controls are barred, as are the constraint-free input types.
    /// </summary>
    private static bool IsConstraintValidationCandidate(DomElement element)
    {
        if (IsNamed(element, "form", "fieldset"))
            return true;

        if (!IsFormControl(element))
            return false;

        if (IsDisabledForValidation(element) || element.HasAttribute("readonly"))
            return false;

        return !IsNamed(element, "input") || !IsBarredInputType(element);
    }

    /// <summary>The elements <c>:required</c>/<c>:optional</c> partition — every form control,
    /// whether or not it is a validation candidate: the reference browser reports a barred
    /// <c>&lt;input type=hidden required&gt;</c> and a <c>&lt;button&gt;</c> as <c>:optional</c>.
    /// </summary>
    private static bool SupportsRequiredState(DomElement element) => IsFormControl(element);

    private static bool IsRequiredControl(DomElement element) =>
        element.HasAttribute("required")
        && !IsNamed(element, "button")
        && (!IsNamed(element, "input") || !IgnoresRequiredAttribute(element));

    /// <summary>
    /// Whether the element is suffering from a constraint violation — the <c>:invalid</c> half,
    /// asked only of an element <see cref="IsConstraintValidationCandidate"/> already admitted.
    /// <para>
    /// A <c>&lt;form&gt;</c>/<c>&lt;fieldset&gt;</c> is invalid when any control it contains is;
    /// an empty one is valid. The value judged is the live one (<see cref="ValueOf"/>).
    /// <c>minlength</c>/<c>maxlength</c> are consulted only for a value the user edited
    /// (<see cref="CssElementState.UserEdited"/>): HTML makes "suffering from being too short/long"
    /// conditional on it, and nothing in a static render ever has been — which is exactly what
    /// <c>form-validation-validity-textarea-defaultValue</c> pins, expecting
    /// <c>&lt;textarea minlength=5 required&gt;a&lt;/textarea&gt;</c> to be valid.
    /// </para>
    /// </summary>
    private bool HasConstraintViolation(DomElement element)
    {
        if (IsNamed(element, "form", "fieldset"))
        {
            return element.Descendants().OfType<DomElement>().Any(descendant =>
                !IsNamed(descendant, "form", "fieldset")
                && IsConstraintValidationCandidate(descendant)
                && HasConstraintViolation(descendant));
        }

        if (IsNamed(element, "button"))
            return false;

        if (IsRequiredControl(element) && IsValueMissing(element))
            return true;

        if (!IsNamed(element, "input", "textarea"))
            return false;

        var value = ValueOf(element);
        if (value.Length == 0)
            return false;   // an empty value is only ever a `required` violation, handled above

        var type = element.GetAttribute("type") ?? "text";
        if ((IsNamed(element, "textarea") || IsTextLikeType(type)) && IsWrongLengthUserEdit(element, value))
            return true;

        if (!IsNamed(element, "input"))
            return false;
        if (AsciiEquals(type, "email") && !IsWellFormedEmailAddress(value))
            return true;
        if (AsciiEquals(type, "url") && !Uri.IsWellFormedUriString(value.Trim(), UriKind.Absolute))
            return true;

        if (element.GetAttribute("pattern") is { Length: > 0 } pattern && !MatchesPatternAttribute(value, pattern))
            return true;

        // Only a live value gets here that is no number: something a user has not finished typing.
        if (AsciiEquals(type, "number") && !TryReadNumber(type, value, out _))
            return true;

        return RangeOf(element) == RangeState.Outside;
    }

    /// <summary>
    /// Whether a required control has no value: the empty string for a text-like control, nothing
    /// checked for a checkbox, no option with a non-empty value for a select.
    /// <para>A radio button is never reported missing — the reference browser leaves an unchecked
    /// required radio <c>:valid</c>, because the state belongs to the radio group rather than to
    /// the one element.</para>
    /// </summary>
    private bool IsValueMissing(DomElement element)
    {
        if (IsNamed(element, "textarea"))
            return ValueOf(element).Length == 0;

        if (IsNamed(element, "select"))
        {
            if (stateProvider?.GetValue(element) is { } selected)
                return selected.Length == 0;

            return !element.Descendants().OfType<DomElement>().Any(option =>
                IsNamed(option, "option")
                && option.HasAttribute("selected")
                && (option.GetAttribute("value") ?? option.TextContent).Length > 0);
        }

        if (!IsNamed(element, "input"))
            return false;

        if (element.GetAttribute("type") is { } type)
        {
            if (AsciiEquals(type, "radio"))
                return false;
            if (AsciiEquals(type, "checkbox"))
                return !IsChecked(element);
        }

        return ValueOf(element).Length == 0;
    }

    /// <summary>
    /// "Suffering from being too short" or "too long": a value the user edited that is shorter than its
    /// control's <c>minlength</c> or longer than its <c>maxlength</c>, counted in UTF-16 code units.
    /// </summary>
    private bool IsWrongLengthUserEdit(DomElement element, string value)
    {
        if (!HasElementState(element, CssElementState.UserEdited))
            return false;

        if (element.GetAttribute("minlength") is { } minimumText
            && int.TryParse(minimumText, NumberStyles.None, CultureInfo.InvariantCulture, out var minimum)
            && value.Length < minimum)
            return true;

        return element.GetAttribute("maxlength") is { } maximumText
            && int.TryParse(maximumText, NumberStyles.None, CultureInfo.InvariantCulture, out var maximum)
            && value.Length > maximum;
    }

    /// <summary>HTML's <c>pattern</c> attribute is anchored at both ends and matched against the
    /// whole value. A pattern that does not compile is ignored (no violation), per §4.10.5.3.
    /// </summary>
    private static bool MatchesPatternAttribute(string value, string pattern)
    {
        try
        {
            return Regex.IsMatch(value, "^(?:" + pattern + ")$", RegexOptions.None, TimeSpan.FromMilliseconds(250));
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }

    /// <summary>Where the value of a control is as to its <c>min</c> and <c>max</c>.</summary>
    private enum RangeState
    {
        /// <summary>It has no limits.</summary>
        Unlimited,

        /// <summary>It is within them: <c>:in-range</c>.</summary>
        Within,

        /// <summary>It is too small or too large: <c>:out-of-range</c>, and a constraint violation.</summary>
        Outside,
    }

    private RangeState RangeOf(DomElement element)
    {
        if (!IsNamed(element, "input") || element.GetAttribute("type") is not { } type)
            return RangeState.Unlimited;

        // A slider is always set to a value within its limits, and has some without the attributes.
        if (AsciiEquals(type, "range"))
            return RangeState.Within;

        if (!IsNumericType(type))
            return RangeState.Unlimited;

        // As Chromium has it, an empty field is in range even without limits.
        if (!TryReadNumber(type, ValueOf(element), out var value))
            return RangeState.Within;

        var hasMinimum = TryReadNumber(type, element.GetAttribute("min"), out var minimum);
        var hasMaximum = TryReadNumber(type, element.GetAttribute("max"), out var maximum);
        if (!hasMinimum && !hasMaximum)
            return RangeState.Unlimited;

        var isLargeEnough = !hasMinimum || value >= minimum;
        var isSmallEnough = !hasMaximum || value <= maximum;

        // From 22:00 to 02:00 is over midnight.
        var isWithin = hasMinimum && hasMaximum && maximum < minimum && AsciiEquals(type, "time")
            ? isLargeEnough || isSmallEnough
            : isLargeEnough && isSmallEnough;
        return isWithin ? RangeState.Within : RangeState.Outside;
    }

    /// <summary>The <c>input</c> types whose value is empty or a number, a date or a time.</summary>
    private static bool IsNumericType(string type) => type.ToLowerInvariant() is
        "number" or "date" or "month" or "week" or "time" or "datetime-local";

    private static readonly string[] TimeFormats = ["HH:mm", "HH:mm:ss", "HH:mm:ss.f", "HH:mm:ss.ff", "HH:mm:ss.fff"];

    private static readonly string[] DateAndTimeFormats =
        [.. TimeFormats.SelectMany(time => new[] { "yyyy-MM-dd'T'" + time, "yyyy-MM-dd' '" + time })];

    /// <summary>
    /// Reads a value or a limit of an <c>input</c> of the numeric <paramref name="type"/> as a number that can be
    /// compared with others of the type. What HTML does not allow there is none (§2.3.4.3, §2.3.5): no space, no
    /// plus sign and no single-digit month. A year has four digits here.
    /// </summary>
    private static bool TryReadNumber(string type, string? text, out double number)
    {
        number = 0;
        if (string.IsNullOrEmpty(text))
            return false;

        string[] formats;
        switch (type.ToLowerInvariant())
        {
            case "number":
                return (char.IsAsciiDigit(text[0]) || text[0] is '-' or '.') && text[^1] != '.' &&
                    double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                        CultureInfo.InvariantCulture, out number) &&
                    double.IsFinite(number);

            case "week":
                if (text.Length != 8 || !text.AsSpan(4, 2).SequenceEqual("-W") ||
                    !int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
                    !int.TryParse(text.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var week) ||
                    year < 1 || week < 1 || week > ISOWeek.GetWeeksInYear(year))
                {
                    return false;
                }

                number = year * 100 + week;
                return true;

            case "date":
                formats = ["yyyy-MM-dd"];
                break;
            case "month":
                formats = ["yyyy-MM"];
                break;
            case "time":
                formats = TimeFormats;
                break;
            default:
                formats = DateAndTimeFormats;
                break;
        }

        if (!DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var time))
            return false;

        number = time.Ticks;
        return true;
    }

    /// <summary>HTML's <c>type=email</c> value sanity check — one <c>@</c> with a non-empty local
    /// part and a dot-bearing domain. Deliberately looser than the spec's production: this decides
    /// a paint colour, and a false <em>violation</em> is the visible failure.</summary>
    private static bool IsWellFormedEmailAddress(string value)
    {
        int at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@') || at == value.Length - 1)
            return false;

        var domain = value[(at + 1)..];
        return !domain.StartsWith('.') && !domain.EndsWith('.') && domain.Contains('.');
    }
}
