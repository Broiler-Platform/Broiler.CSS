namespace Broiler.CSS.Dom;

/// <summary>The font size of an element, as its children inherit it.</summary>
/// <remarks>
/// One that goes back to a keyword follows the font family, as in browsers. <c>medium</c>, which it is where nobody declares
/// one, is 16px, but 13px where the generic <c>monospace</c> is the only family. So <c>1.5em</c> of it is 24px or 19.5px,
/// and a child that inherits the one has the other if its font is of the other kind. A size that goes back to a length is
/// the same in every font.
/// </remarks>
/// <param name="Size">
/// The size in px, or null if the engine does not know it. One that follows the family has the size of the other fonts
/// here, also where this one is monospace.
/// </param>
/// <param name="FollowsFamily">Whether it goes back to a keyword.</param>
/// <param name="IsMonospace">Whether the generic <c>monospace</c> is the only family of the element.</param>
/// <param name="Form">What the style of the element has for it.</param>
internal sealed record CssFontSize(double? Size, bool FollowsFamily, bool IsMonospace, CssFontSizeForm Form)
{
    /// <summary>The initial font size, which the root inherits.</summary>
    public static readonly CssFontSize Initial =
        new(CssMetrics.DefaultFontSizePx, FollowsFamily: true, IsMonospace: false, CssFontSizeForm.Undeclared);

    /// <summary>The size in px that the text of the element has, or null if the engine does not know it.</summary>
    /// <remarks>
    /// The renderer makes every keyword smaller by the same ratio, and so does this. In Chromium that is right for
    /// <c>medium</c>, and others have a size of their own: <c>small</c> is 12px in a monospace font, and not 10.5625px.
    /// </remarks>
    public double? Px => FollowsFamily && IsMonospace ? Size * 13 / 16 : Size;
}

/// <summary>What a style has for a font size.</summary>
internal enum CssFontSizeForm
{
    /// <summary>Nothing, as no ancestor declares one either.</summary>
    Undeclared,

    /// <summary>An absolute-size keyword, which is sized by the family of each element that inherits it.</summary>
    Keyword,

    /// <summary>A length, which every element inherits as it is.</summary>
    Length,
}
