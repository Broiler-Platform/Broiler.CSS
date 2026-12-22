namespace Broiler.CSS.Tests;

public sealed class CssWritingModeTests
{
    // The computed keywords are Chromium's.
    [Theory]
    [InlineData("horizontal-tb", "horizontal-tb", false)]
    [InlineData("vertical-rl", "vertical-rl", true)]
    [InlineData("vertical-lr", "vertical-lr", true)]
    [InlineData("sideways-rl", "sideways-rl", true)]
    [InlineData("sideways-lr", "sideways-lr", true)]
    // The legacy keywords of SVG 1.1.
    [InlineData("lr", "horizontal-tb", false)]
    [InlineData("lr-tb", "horizontal-tb", false)]
    [InlineData("rl", "horizontal-tb", false)]
    [InlineData("rl-tb", "horizontal-tb", false)]
    [InlineData("tb", "vertical-rl", true)]
    [InlineData("tb-rl", "vertical-rl", true)]
    [InlineData(" TB-RL ", "vertical-rl", true)]
    [InlineData("Vertical-LR", "vertical-lr", true)]
    // No keywords of the property. Internet Explorer had the first two.
    [InlineData("tb-lr", null, false)]
    [InlineData("bt-rl", null, false)]
    [InlineData("vertical", null, false)]
    [InlineData("inherit", null, false)]
    [InlineData("var(--mode)", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    public void Knows_The_Keywords_And_What_They_Compute_To(string? writingMode, string? computed, bool vertical)
    {
        Assert.Equal(computed, CssWritingMode.Normalize(writingMode));
        Assert.Equal(vertical, CssWritingMode.IsVertical(writingMode));
    }
}
