using System;
using System.Collections.Generic;
using System.Linq;

namespace Broiler.CSS.Dom;

/// <summary>Resolves the custom properties of an element from those of its parent, its own declarations and the <c>@property</c> rules.</summary>
internal static class CssCustomProperties
{
    internal sealed class CustomPropertyRegistration
    {
        public required bool Inherits { get; init; }

        /// <summary>Null if none is registered, which makes it the guaranteed-invalid value. It can be empty.</summary>
        public required string? InitialValue { get; init; }

        /// <summary>Whether its syntax is <c>*</c>. Such a property keeps an invalid value, and one of
        /// another syntax is <c>unset</c> instead.</summary>
        public required bool IsUniversal { get; init; }
    }

    /// <summary>An <c>@property</c> that registers something, and by what it competes with others for that property.</summary>
    internal readonly record struct PropertyRule(
        string Name, CustomPropertyRegistration Registration, CssOrigin Origin, int LayerIndex);

    /// <summary>
    /// What an <c>@property</c> with these <paramref name="descriptors"/> registers, or null if the rule is invalid.
    /// Such a rule is ignored, and another one for the same property counts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// As in Chromium 159, a rule needs a <c>syntax</c> and an <c>inherits</c>, and with any syntax but <c>*</c> an
    /// initial value (CSS Properties and Values API 1). The newest draft gives the first two a default, <c>*</c> and
    /// <c>true</c>.
    /// </para>
    /// <para>
    /// The initial value has to be the same for every element. It is not if it is a CSS-wide keyword, or if it has a
    /// <c>var()</c> or another function that is substituted. A value that does not fit its syntax, or is relative to a
    /// font, makes a rule invalid as well. That is not looked for.
    /// </para>
    /// </remarks>
    internal static CustomPropertyRegistration? ReadRegistration(CssDeclarationBlock descriptors)
    {
        var syntax = ReadDescriptor(descriptors, "syntax", PropertySyntax.Read);
        var inherits = ReadDescriptor(descriptors, "inherits", static value =>
            CssContainerQuerySyntax.ReadIdentifier(value)?.ToLowerInvariant() is ("true" or "false") and var keyword ? keyword : null);
        if (syntax is null || inherits is null)
            return null;

        var initialValue = ReadDescriptor(descriptors, "initial-value", static value =>
            SubstitutionSyntax.CheckInitialValue(value) == Substitutions.Malformed ? null : value);
        var isUniversal = syntax == PropertySyntax.Universal;
        if (string.IsNullOrWhiteSpace(initialValue) ? !isUniversal : DependsOnElement(initialValue))
            return null;

        // Only the syntax * allows a `#var(--x)`, which is no function.
        if (initialValue is not null && !isUniversal && SubstitutionSyntax.CheckInitialValue(initialValue) == Substitutions.CustomOnly)
            return null;

        return new CustomPropertyRegistration
        {
            Inherits = inherits == "true",
            InitialValue = initialValue,
            IsUniversal = isUniversal,
        };

        static bool DependsOnElement(string value) =>
            SubstitutionSyntax.CheckInitialValue(value) == Substitutions.Valid ||
            (CssContainerQuerySyntax.ReadIdentifier(value) is { } word && CssKeywords.IsReservedKeyword(word));
    }

    /// <summary>
    /// What <paramref name="read"/> makes of the last valid descriptor <paramref name="name"/>, or null if there is
    /// none. An invalid one, for which it gives null, is dropped alone, and so is any with <c>!important</c>.
    /// </summary>
    private static string? ReadDescriptor(CssDeclarationBlock descriptors, string name, Func<string, string?> read) =>
        descriptors.Declarations
            .Where(descriptor => !descriptor.Important && descriptor.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(descriptor => read(descriptor.Value.Text))
            .LastOrDefault(static value => value is not null);

    private static bool DeclaresCustomProperty(IReadOnlyDictionary<string, string> declarations)
    {
        foreach (var kv in declarations)
        {
            if (CssKeywords.IsCustomProperty(kv.Key))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The resolved custom properties of an element or a pseudo-element: <paramref name="parentResolved"/>,
    /// those of the element it inherits from, less the registered ones that do not inherit, with the
    /// custom properties among <paramref name="declared"/>, its cascade, over them. One whose value is
    /// invalid has the <see cref="CssSubstitution.CustomPropertyInvalidMarker"/>, for a child to inherit.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> ResolveCustomProperties(CascadedDeclarations declared,
        IReadOnlyDictionary<string, string> parentResolved, Dictionary<string, CustomPropertyRegistration> registrations)
    {
        // An element that declares none has its parent's, already resolved, unless an @property rule
        // stops one from inheriting. Most elements are like that: a page keeps its variables on :root.
        if (registrations.Count == 0 && !DeclaresCustomProperty(declared.Values))
            return parentResolved;

        // First what each property is without a declaration: inherited, or its initial value.
        var resolved = new ResolvedCustomProperties(parentResolved.Count);
        foreach (var kv in parentResolved)
        {
            resolved[kv.Key] = registrations.TryGetValue(kv.Key, out var registration) && !registration.Inherits
                ? registration.InitialValue ?? CssSubstitution.CustomPropertyInvalidMarker
                : kv.Value;
        }

        foreach (var (name, registration) in registrations)
        {
            if (registration.InitialValue is { } initial)
                resolved.TryAdd(name, initial);
        }

        // Then the declarations, and last those that refer to other properties, which need the values
        // these have here and not the text they are declared with.
        Dictionary<string, PendingCustomProperty>? pending = null;
        foreach (var kv in declared.Values)
        {
            if (!CssKeywords.IsCustomProperty(kv.Key))
                continue;

            if (CssSubstitution.ContainsSubstitutionFunction(kv.Value))
            {
                (pending ??= new(StringComparer.OrdinalIgnoreCase)).Add(kv.Key,
                    new PendingCustomProperty(kv.Key, kv.Value, declared.Slots?.GetValueOrDefault(kv.Key)?.RollBack()));
            }
            else
            {
                DeclareCustomProperty(kv.Key, kv.Value, resolved, parentResolved, registrations);
            }
        }

        if (pending is not null)
            SubstituteCustomProperties(pending, resolved, parentResolved, registrations);

        resolved.RequiresAttributeResolution = resolved.Values.Any(CssLengthAttributes.UsesLengthAttr);
        return resolved;
    }

    internal sealed class ResolvedCustomProperties(int capacity)
        : Dictionary<string, string>(capacity, StringComparer.OrdinalIgnoreCase)
    {
        public bool RequiresAttributeResolution { get; set; }
    }

    /// <summary>
    /// Gives <paramref name="name"/> its declared <paramref name="value"/> in <paramref name="resolved"/>,
    /// which holds what it is without a declaration. That is also what <c>unset</c> makes of it, and a
    /// revert keyword with nothing below its declaration.
    /// </summary>
    private static void DeclareCustomProperty(string name, string value, Dictionary<string, string> resolved,
        IReadOnlyDictionary<string, string> parentResolved, Dictionary<string, CustomPropertyRegistration> registrations)
    {
        if (!CssKeywords.IsCssWideKeyword(value))
            resolved[name] = value;
        else if (CssKeywords.IsKeyword(value, "initial"))
            resolved[name] = registrations.GetValueOrDefault(name)?.InitialValue ?? CssSubstitution.CustomPropertyInvalidMarker;
        else if (CssKeywords.IsKeyword(value, "inherit") && parentResolved.TryGetValue(name, out var inherited))
            resolved[name] = inherited;
    }

    /// <summary>A declared custom property that has a <c>var()</c> or an <c>env()</c> to substitute.</summary>
    /// <param name="slot">The slot in the cascade that has the value, if it may come to a revert keyword.</param>
    internal sealed class PendingCustomProperty(string name, string value, CascadeSlot? slot)
    {
        private CssSubstitution.CustomPropertyReference[] _references = CssSubstitution.ReferencesIn(value);
        private int _read;

        public string Name => name;

        public string Value => value;

        /// <summary>The reference that it has got to, or null when it has been through all that count.</summary>
        public CssSubstitution.CustomPropertyReference? Reference => _read < _references.Length ? _references[_read] : null;

        /// <summary>Its number in the order in which the properties are begun, or 0 before it is.</summary>
        public int Number { get; set; }

        /// <summary>
        /// The lowest number of the properties that it is known to be in a cycle with. That is its own if it
        /// was begun before the others.
        /// </summary>
        public int Low { get; set; } = int.MaxValue;

        public bool InCycle => Low <= Number;

        /// <summary>
        /// Whether it is begun, and is or may be in a cycle with a property that still waits. Who refers to it
        /// is in that cycle too then.
        /// </summary>
        public bool IsOpen { get; set; }

        /// <summary>Goes on to the next reference, in the fallback of this one or behind that.</summary>
        public void GoOn(bool useFallback) => _read = useFallback ? _read + 1 : _references[_read].Next;

        /// <summary>
        /// Takes the value of the declaration below, which is then to be substituted, if this one's has come
        /// to a revert keyword. False if there is none below, and if <paramref name="substituted"/> is
        /// anything else.
        /// </summary>
        public bool RollBack(string substituted)
        {
            if (slot?.NextLower(substituted) is not { } lower)
                return false;

            slot = lower;
            value = lower.Value;
            _references = CssSubstitution.ReferencesIn(value);
            _read = 0;
            return true;
        }
    }

    /// <summary>
    /// Declares each of the <paramref name="pending"/> properties with its functions substituted, after
    /// the ones it refers to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Which ones it refers to shows only on the way, because a fallback counts where it is used and nowhere
    /// else. So each goes through its references in the order they are written, and waits where it comes upon
    /// a property that is not begun yet. This does not recurse, because a page can chain more properties than
    /// the call stack has room for.
    /// </para>
    /// <para>
    /// One that comes upon a property waiting for it closes a cycle, with all in between. It is in that cycle
    /// as well if it comes upon one that is done but was found in it: the cycles are the strongly connected
    /// components of what refers to what, and this is Tarjan's algorithm for them. Those in a cycle are
    /// invalid whatever fallbacks they have (CSS Variables 1 §2.3).
    /// </para>
    /// <para>
    /// A property that is known to be in a cycle uses no more fallbacks. As in Chromium, what it would refer to
    /// in one of them is not in the cycle for that, and neither is what refers to it.
    /// </para>
    /// </remarks>
    private static void SubstituteCustomProperties(Dictionary<string, PendingCustomProperty> pending,
        Dictionary<string, string> resolved, IReadOnlyDictionary<string, string> parentResolved,
        Dictionary<string, CustomPropertyRegistration> registrations)
    {
        // Each waits for the next. The open ones are these and those done whose cycle one of these is in.
        var waiting = new Stack<PendingCustomProperty>();
        var open = new Stack<PendingCustomProperty>();
        var begun = 0;
        Func<string, string> valueOf = name => resolved.GetValueOrDefault(name, CssSubstitution.CustomPropertyInvalidMarker);
        foreach (var first in pending.Values)
        {
            if (first.Number == 0)
                Begin(first);

            while (waiting.TryPeek(out var property))
            {
                if (property.Reference is { } reference)
                {
                    Follow(property, reference.Name);
                    continue;
                }

                var value = property.InCycle
                    ? CssSubstitution.CustomPropertyInvalidMarker
                    : CssSubstitution.ResolveKnownCustomProperties(property.Value, valueOf, isCustom: true);

                // It goes on waiting then. The value below may refer to one that waits for it.
                if (property.RollBack(value))
                    continue;

                End(property);
                if (value != CssSubstitution.CustomPropertyInvalidMarker)
                    DeclareCustomProperty(property.Name, value, resolved, parentResolved, registrations);
                else if (registrations.GetValueOrDefault(property.Name) is not { IsUniversal: false })
                    resolved[property.Name] = CssSubstitution.CustomPropertyInvalidMarker;
            }
        }

        void Begin(PendingCustomProperty property)
        {
            property.Number = ++begun;
            property.IsOpen = true;
            waiting.Push(property);
            open.Push(property);
        }

        void Follow(PendingCustomProperty property, string name)
        {
            if (pending.TryGetValue(name, out var other))
            {
                // The reference is followed again when that one is done.
                if (other.Number == 0)
                {
                    Begin(other);
                    return;
                }

                if (other.IsOpen)
                    property.Low = Math.Min(property.Low, other.Number);
            }

            property.GoOn(useFallback: !property.InCycle && valueOf(name) == CssSubstitution.CustomPropertyInvalidMarker);
        }

        void End(PendingCustomProperty property)
        {
            waiting.Pop();

            // It is in a cycle with one that was begun before it. The one that waits for it is so too then.
            if (property.Low < property.Number)
            {
                var next = waiting.Peek();
                next.Low = Math.Min(next.Low, property.Low);
                return;
            }

            // The cycle that it began is complete, or it is in none.
            while (open.TryPop(out var other))
            {
                other.IsOpen = false;
                if (other == property)
                    break;
            }
        }
    }
}
