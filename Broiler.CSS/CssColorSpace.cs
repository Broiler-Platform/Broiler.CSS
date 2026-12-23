using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using Triple = (double A, double B, double C);

namespace Broiler.CSS;

/// <summary>
/// A space that the components of a colour are in: that of a function, such as <c>lab()</c>, or one that <c>color()</c>
/// and <c>color-mix()</c> name, such as <c>display-p3</c>. It takes a colour to sRGB and back.
/// </summary>
/// <remarks>
/// The components are the numbers that stand in the function, so that a lightness of 50% is 50 in <c>lab()</c> and 0.5 in
/// <c>oklab()</c>. The channels of sRGB go from 0 to 255 here, and beyond for a colour that sRGB does not have, such as the
/// green of <c>display-p3</c>, whose red is below 0. No conversion holds one to that range, so that nothing of it is lost
/// to a calculation. Only <see cref="Fit"/> does, for one to be seen.
/// </remarks>
internal sealed class CssColorSpace
{
    private readonly double?[] _percentReferences;
    private readonly Func<Triple, Triple> _toRgb;
    private readonly Func<Triple, Triple> _fromRgb;

    private CssColorSpace(
        string channels, double?[] percentReferences, Func<Triple, Triple> toRgb, Func<Triple, Triple> fromRgb)
    {
        Channels = channels;
        _percentReferences = percentReferences;
        _toRgb = toRgb;
        _fromRgb = fromRgb;
    }

    /// <summary>The names of the three components, a letter each. An <c>h</c> is a hue.</summary>
    public string Channels { get; }

    /// <summary>Which of the components is a hue, or -1.</summary>
    public int HueIndex => Channels.IndexOf('h');

    /// <summary>
    /// What 100% is worth in the component at <paramref name="index"/> (CSS Color 4 gives a range for each), or null for a
    /// hue, which takes no percentage. It belongs to the space and not to the channel's name: <c>b</c> is a blue of 255 in
    /// <c>rgb()</c>, a blackness of 100 in <c>hwb()</c>, and an axis of 125 in <c>lab()</c> and of 0.4 in <c>oklab()</c>.
    /// </summary>
    public double? PercentReference(int index) => _percentReferences[index];

    /// <summary>
    /// Whether it has the colours of sRGB, as <c>rgb()</c>, <c>hsl()</c> and <c>hwb()</c> do. What is out of range there
    /// has gone too far in one channel, and is held to the end of it.
    /// </summary>
    public bool IsSrgb { get; private init; }

    /// <summary>The colour with these components.</summary>
    /// <remarks>
    /// CSS Color 4 §8.2/§9.2 clamp lightness to the reference range, and the tests say so directly: oklab-l-over-1-1
    /// asserts <c>oklab(1.5 0.5 0.2)</c> renders as <c>oklab(1 0.5 0.2)</c>. A negative chroma is clamped rather than
    /// reflected through the hue (§9.3). Chromium holds a mix to that as well.
    /// </remarks>
    public (double R, double G, double B) ToRgb(double[] components)
    {
        var (first, second, third) = (components[0], components[1], components[2]);
        if (Channels[0] == 'l')
            first = Math.Clamp(first, 0, _percentReferences[0]!.Value);
        if (Channels[1] == 'c')
            second = Math.Max(second, 0);
        return _toRgb((first, second, third));
    }

    public double[] FromRgb(double r, double g, double b)
    {
        var (first, second, third) = _fromRgb((r, g, b));
        return [first, second, third];
    }

    /// <summary>
    /// What there is to see of a colour from this space, with channels of 0 to 255. It is the last step, when nothing is
    /// calculated with the colour any more.
    /// </summary>
    public (double R, double G, double B) Fit(double r, double g, double b)
    {
        var clipped = (Clip(r), Clip(g), Clip(b));
        if (IsSrgb || clipped == (r, g, b))
            return clipped;

        var linear = RgbToLinear((r, g, b));
        return IsOutsideSrgb(linear) ? GamutMapToSrgb(linear) : clipped;
    }

    private static double Clip(double channel) => double.IsNaN(channel) ? 0 : Math.Clamp(channel, 0, 255);

    // ---------------------------------------------------------------- matrices

    private static readonly Triple D50White = (0.3457 / 0.3585, 1.0, (1.0 - 0.3457 - 0.3585) / 0.3585);

    private static readonly double[,] SrgbToXyzD65 =
    {
        { 0.41239079926595934, 0.357584339383878, 0.1804807884018343 },
        { 0.21263900587151027, 0.715168678767756, 0.07219231536073371 },
        { 0.01933081871559182, 0.11919477979462598, 0.9505321522496607 },
    };

    private static readonly double[,] XyzD65ToSrgb =
    {
        { 3.2409699419045226, -1.537383177570094, -0.4986107602930034 },
        { -0.9692436362808796, 1.8759675015077202, 0.04155505740717559 },
        { 0.05563007969699366, -0.20397695888897652, 1.0569715142428786 },
    };

    private static readonly double[,] BradfordD50ToD65 =
    {
        { 0.9554734527042182, -0.023098536874261423, 0.0632593086610217 },
        { -0.028369706963208136, 1.0099954580058226, 0.021041398966943008 },
        { 0.012314001688319899, -0.020507696433477912, 1.3303659366080753 },
    };

    private static readonly double[,] BradfordD65ToD50 =
    {
        { 1.0479298208405488, 0.022946793341019088, -0.05019222954313557 },
        { 0.029627815688159344, 0.990434484573249, -0.01707382502938514 },
        { -0.009243058152591178, 0.015055144896577895, 0.7518742899580008 },
    };

    private static readonly double[,] DisplayP3ToXyzD65 =
    {
        { 0.4865709486482162, 0.26566769316909306, 0.1982172852343625 },
        { 0.2289745640697488, 0.6917385218365064, 0.079286914093745 },
        { 0.0000000000000000, 0.04511338185890264, 1.043944368900976 },
    };

    private static readonly double[,] A98ToXyzD65 =
    {
        { 0.5766690429101305, 0.1855582379065463, 0.1882286462349947 },
        { 0.2973449752505361, 0.6273635662554661, 0.0752914584939978 },
        { 0.0270313613864123, 0.0706888525358272, 0.9913375368376388 },
    };

    private static readonly double[,] ProPhotoToXyzD50 =
    {
        { 0.7977604896723027, 0.13518583717574031, 0.0313493495815248 },
        { 0.2880711282292934, 0.7118432178101014, 0.00008565396060525902 },
        { 0.0000000000000000, 0.0000000000000000, 0.8251046025104601 },
    };

    private static readonly double[,] Rec2020ToXyzD65 =
    {
        { 0.6369580483012914, 0.14461690358620832, 0.1688809751641721 },
        { 0.2627002120112671, 0.6779980715188708, 0.05930171646986196 },
        { 0.0000000000000000, 0.028072693049087428, 1.060985057710791 },
    };

    // ---------------------------------------------------------------- the spaces

    private static readonly FrozenDictionary<string, CssColorSpace> Functions = new Dictionary<string, CssColorSpace>
    {
        ["rgb"] = new("rgb", [255, 255, 255], static rgb => rgb, static rgb => rgb) { IsSrgb = true },
        ["hsl"] = new("hsl", [null, 100, 100], HslToRgb, RgbToHsl) { IsSrgb = true },
        ["hwb"] = new("hwb", [null, 100, 100], HwbToRgb, RgbToHwb) { IsSrgb = true },
        ["lab"] = new("lab", [100, 125, 125],
            static lab => XyzD50ToRgb(LabToXyzD50(lab)), static rgb => XyzD50ToLab(RgbToXyzD50(rgb))),
        ["lch"] = new("lch", [100, 150, null],
            static lch => XyzD50ToRgb(LabToXyzD50(FromPolar(lch))),
            static rgb => ToPolar(XyzD50ToLab(RgbToXyzD50(rgb)))),
        ["oklab"] = new("lab", [1, 0.4, 0.4],
            static lab => LinearToRgb(OkLabToLinear(lab)), static rgb => LinearToOkLab(RgbToLinear(rgb))),
        ["oklch"] = new("lch", [1, 0.4, null],
            static lch => LinearToRgb(OkLabToLinear(FromPolar(lch))),
            static rgb => ToPolar(LinearToOkLab(RgbToLinear(rgb)))),
    }.ToFrozenDictionary();

    // CSS Color 4 §10.
    private static readonly FrozenDictionary<string, CssColorSpace> Predefined = new Dictionary<string, CssColorSpace>
    {
        ["srgb"] = new("rgb", [1, 1, 1],
            static c => (c.A * 255.0, c.B * 255.0, c.C * 255.0), static rgb => (rgb.A / 255.0, rgb.B / 255.0, rgb.C / 255.0)),
        ["srgb-linear"] = new("rgb", [1, 1, 1], LinearToRgb, RgbToLinear),
        ["display-p3"] = OfPrimaries(DisplayP3ToXyzD65, SrgbToLinear, LinearToSrgb),
        ["display-p3-linear"] = OfPrimaries(DisplayP3ToXyzD65, static c => c, static c => c),
        ["a98-rgb"] = OfPrimaries(A98ToXyzD65, A98ToLinear, LinearToA98),
        ["prophoto-rgb"] = OfPrimaries(ProPhotoToXyzD50, ProPhotoToLinear, LinearToProPhoto, isD50: true),
        ["rec2020"] = OfPrimaries(Rec2020ToXyzD65, Rec2020ToLinear, LinearToRec2020),
        ["xyz"] = new("xyz", [1, 1, 1], XyzD65ToRgb, RgbToXyzD65),
        ["xyz-d65"] = new("xyz", [1, 1, 1], XyzD65ToRgb, RgbToXyzD65),
        ["xyz-d50"] = new("xyz", [1, 1, 1], XyzD50ToRgb, RgbToXyzD50),
    }.ToFrozenDictionary();

    /// <summary>The space of the function with that name, in lower case, or null if it has none.</summary>
    public static CssColorSpace? OfFunction(string name) =>
        Functions.GetValueOrDefault(name switch { "rgba" => "rgb", "hsla" => "hsl", _ => name });

    /// <summary>The space that <c>color()</c> knows by that name, in lower case, or null.</summary>
    public static CssColorSpace? OfName(string name) => Predefined.GetValueOrDefault(name);

    /// <summary>
    /// A space with primaries of its own: the matrix that takes their light to XYZ, and the functions that take a channel
    /// to its light and back.
    /// </summary>
    private static CssColorSpace OfPrimaries(
        double[,] toXyz, Func<double, double> toLinear, Func<double, double> fromLinear, bool isD50 = false)
    {
        var fromXyz = Invert(toXyz);
        return new("rgb", [1, 1, 1],
            c =>
            {
                var xyz = Transform(toXyz, (toLinear(c.A), toLinear(c.B), toLinear(c.C)));
                return isD50 ? XyzD50ToRgb(xyz) : XyzD65ToRgb(xyz);
            },
            rgb =>
            {
                var (r, g, b) = Transform(fromXyz, isD50 ? RgbToXyzD50(rgb) : RgbToXyzD65(rgb));
                return (fromLinear(r), fromLinear(g), fromLinear(b));
            });
    }

    // ---------------------------------------------------------------- hsl() and hwb()

    /// <summary>How far apart the channels of a grey may be, on a scale of 1, from rounding alone.</summary>
    public const double GreyTolerance = 1e-6;

    private static Triple HslToRgb(Triple hsl)
    {
        var (hue, saturation, lightness) = (NormalizeDegrees(hsl.A) / 30.0, hsl.B / 100.0, hsl.C / 100.0);
        var a = saturation * Math.Min(lightness, 1 - lightness);

        double Channel(double n)
        {
            var k = (n + hue) % 12;
            return (lightness - (a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)))) * 255.0;
        }

        return (Channel(0), Channel(8), Channel(4));
    }

    private static Triple RgbToHsl(Triple rgb)
    {
        var (hue, whiteness, blackness) = RgbToHwb(rgb);
        var (max, min) = (1 - (blackness / 100.0), whiteness / 100.0);
        var lightness = (max + min) / 2.0;
        if (max - min < GreyTolerance || lightness is 0 or 1)
            return (0, 0, lightness * 100.0);

        // It is below 0 for a colour that is brighter than white or darker than black. The opposite hue with as much above
        // 0 is the same colour, and the one to mix with others.
        var saturation = (max - lightness) / Math.Min(lightness, 1 - lightness);
        return saturation < 0
            ? (NormalizeDegrees(hue + 180), -saturation * 100.0, lightness * 100.0)
            : (hue, saturation * 100.0, lightness * 100.0);
    }

    /// <summary>CSS Color 4 §8: whiteness and blackness that together reach or exceed 100% name a grey, and the hue drops
    /// out entirely.</summary>
    private static Triple HwbToRgb(Triple hwb)
    {
        var (whiteness, blackness) = (hwb.B / 100.0, hwb.C / 100.0);
        if (whiteness + blackness >= 1)
        {
            var grey = whiteness / (whiteness + blackness) * 255.0;
            return (grey, grey, grey);
        }

        var (r, g, b) = HslToRgb((hwb.A, 100, 50));
        var scale = 1 - whiteness - blackness;
        whiteness *= 255.0;
        return ((r * scale) + whiteness, (g * scale) + whiteness, (b * scale) + whiteness);
    }

    private static Triple RgbToHwb(Triple rgb)
    {
        var (r, g, b) = (rgb.A / 255.0, rgb.B / 255.0, rgb.C / 255.0);
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double hue;
        if (delta < GreyTolerance)
            hue = 0;
        else if (max == r)
            hue = ((g - b) / delta % 6) * 60;
        else if (max == g)
            hue = (((b - r) / delta) + 2) * 60;
        else
            hue = (((r - g) / delta) + 4) * 60;

        return (NormalizeDegrees(hue), min * 100.0, (1 - max) * 100.0);
    }

    // ---------------------------------------------------------------- lab() and oklab()

    private static Triple LabToXyzD50(Triple lab)
    {
        const double Kappa = 24389.0 / 27.0;
        const double Epsilon = 216.0 / 24389.0;

        var (lightness, a, b) = lab;
        var fy = (lightness + 16.0) / 116.0;
        var fx = fy + (a / 500.0);
        var fz = fy - (b / 200.0);

        var x = Math.Pow(fx, 3) > Epsilon ? Math.Pow(fx, 3) : ((116.0 * fx) - 16.0) / Kappa;
        var y = lightness > Kappa * Epsilon ? Math.Pow((lightness + 16.0) / 116.0, 3) : lightness / Kappa;
        var z = Math.Pow(fz, 3) > Epsilon ? Math.Pow(fz, 3) : ((116.0 * fz) - 16.0) / Kappa;

        return (x * D50White.A, y * D50White.B, z * D50White.C);
    }

    private static Triple XyzD50ToLab(Triple xyz)
    {
        const double Kappa = 24389.0 / 27.0;
        const double Epsilon = 216.0 / 24389.0;

        static double F(double t) => t > Epsilon ? Math.Cbrt(t) : ((Kappa * t) + 16.0) / 116.0;

        var fx = F(xyz.A / D50White.A);
        var fy = F(xyz.B / D50White.B);
        var fz = F(xyz.C / D50White.C);

        return ((116.0 * fy) - 16.0, 500.0 * (fx - fy), 200.0 * (fy - fz));
    }

    private static Triple LinearToOkLab(Triple linear)
    {
        var l = Math.Cbrt((0.4122214708 * linear.A) + (0.5363325363 * linear.B) + (0.0514459929 * linear.C));
        var m = Math.Cbrt((0.2119034982 * linear.A) + (0.6806995451 * linear.B) + (0.1073969566 * linear.C));
        var s = Math.Cbrt((0.0883024619 * linear.A) + (0.2817188376 * linear.B) + (0.6299787005 * linear.C));

        return (
            (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s),
            (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s),
            (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
    }

    private static Triple OkLabToLinear(Triple lab)
    {
        var (lightness, a, b) = lab;
        var l_ = lightness + (0.3963377774 * a) + (0.2158037573 * b);
        var m_ = lightness - (0.1055613458 * a) - (0.0638541728 * b);
        var s_ = lightness - (0.0894841775 * a) - (1.2914855480 * b);

        var l = l_ * l_ * l_;
        var m = m_ * m_ * m_;
        var s = s_ * s_ * s_;

        return (
            (4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s),
            (-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s),
            (-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s));
    }

    /// <summary>Rectangular a/b to polar chroma/hue, keeping the lightness in place — the shared
    /// tail of Lab→LCH and OKLab→OKLCH.</summary>
    private static Triple ToPolar(Triple lab)
    {
        var chroma = Math.Sqrt((lab.B * lab.B) + (lab.C * lab.C));
        return (lab.A, chroma, NormalizeDegrees(Math.Atan2(lab.C, lab.B) * 180.0 / Math.PI));
    }

    private static Triple FromPolar(Triple lch)
    {
        var radians = lch.C * Math.PI / 180.0;
        return (lch.A, lch.B * Math.Cos(radians), lch.B * Math.Sin(radians));
    }

    public static double NormalizeDegrees(double degrees)
    {
        degrees %= 360;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    // ---------------------------------------------------------------- the way to sRGB

    private static Triple RgbToLinear(Triple rgb) =>
        (SrgbToLinear(rgb.A / 255.0), SrgbToLinear(rgb.B / 255.0), SrgbToLinear(rgb.C / 255.0));

    private static Triple RgbToXyzD65(Triple rgb) => Transform(SrgbToXyzD65, RgbToLinear(rgb));

    private static Triple RgbToXyzD50(Triple rgb) => Transform(BradfordD65ToD50, RgbToXyzD65(rgb));

    private static Triple XyzD65ToRgb(Triple xyz) => LinearToRgb(Transform(XyzD65ToSrgb, xyz));

    private static Triple XyzD50ToRgb(Triple xyz) => XyzD65ToRgb(Transform(BradfordD50ToD65, xyz));

    private static Triple LinearToRgb(Triple linear) =>
        (LinearToSrgb(linear.A) * 255.0, LinearToSrgb(linear.B) * 255.0, LinearToSrgb(linear.C) * 255.0);

    // ---------------------------------------------------------------- colours outside sRGB

    private static bool IsOutsideSrgb(Triple linear)
    {
        const double Tolerance = 1e-6;
        return linear.A < -Tolerance || linear.A > 1 + Tolerance ||
            linear.B < -Tolerance || linear.B > 1 + Tolerance ||
            linear.C < -Tolerance || linear.C > 1 + Tolerance;
    }

    /// <summary>
    /// CSS Color 4 §13.2's gamut mapping: reduce OKLCH chroma, binary-searching for the least
    /// reduction whose naive clip is within one just-noticeable difference of the colour asked for.
    /// </summary>
    /// <remarks>
    /// The alternative — clipping each channel independently, which is what the naive conversion
    /// does — shifts hue as well as saturation, and does it most on exactly the colours authors
    /// reach for a wide-gamut notation to express. <c>oklch(0.8 0.4 0)</c> clips to a flat
    /// <c>rgb(255, 0, 179)</c>; mapped, it keeps its hue. Chromium 158 clips all the same, and so fails
    /// lch-009, lch-010 and oklch-010 of WPT, where a lightness of 100% is white and one of 0% is black. Only
    /// out-of-gamut colours take this path, so nothing sRGB can already show moves.
    /// </remarks>
    private static Triple GamutMapToSrgb(Triple linear)
    {
        const double JustNoticeableDifference = 0.02;
        const double Epsilon = 0.0001;

        var lab = LinearToOkLab(linear);
        var (lightness, chroma, hue) = ToPolar(lab);
        if (lightness >= 1.0)
            return (255, 255, 255);
        if (lightness <= 0.0)
            return (0, 0, 0);

        static Triple Clipped(Triple value)
        {
            var (r, g, b) = LinearToRgb(value);
            return (Clip(r), Clip(g), Clip(b));
        }

        // The distance the search minimises is measured in OKLab, where a Euclidean step is
        // perceptually even — that is the whole reason the algorithm works in this space.
        static double DeltaEOk(Triple x, Triple y)
        {
            var dl = x.A - y.A;
            var da = x.B - y.B;
            var db = x.C - y.C;
            return Math.Sqrt((dl * dl) + (da * da) + (db * db));
        }

        var clipped = Clipped(linear);
        if (DeltaEOk(LinearToOkLab(RgbToLinear(clipped)), lab) < JustNoticeableDifference)
            return clipped;

        double min = 0, max = chroma;
        var minInGamut = true;
        while (max - min > Epsilon)
        {
            var candidateChroma = (min + max) / 2;
            var candidate = FromPolar((lightness, candidateChroma, hue));
            var candidateLinear = OkLabToLinear(candidate);

            if (minInGamut && !IsOutsideSrgb(candidateLinear))
            {
                min = candidateChroma;
                continue;
            }

            clipped = Clipped(candidateLinear);
            var difference = DeltaEOk(LinearToOkLab(RgbToLinear(clipped)), candidate);
            if (difference < JustNoticeableDifference)
            {
                if (JustNoticeableDifference - difference < Epsilon)
                    return clipped;

                minInGamut = false;
                min = candidateChroma;
            }
            else
            {
                max = candidateChroma;
            }
        }

        return clipped;
    }

    // ---------------------------------------------------------------- transfer functions

    private static double SrgbToLinear(double channel)
    {
        var magnitude = Math.Abs(channel);
        var sign = channel < 0 ? -1.0 : 1.0;
        return magnitude <= 0.04045
            ? channel / 12.92
            : sign * Math.Pow((magnitude + 0.055) / 1.055, 2.4);
    }

    private static double LinearToSrgb(double channel)
    {
        var magnitude = Math.Abs(channel);
        var sign = channel < 0 ? -1.0 : 1.0;
        return magnitude <= 0.0031308
            ? channel * 12.92
            : sign * ((1.055 * Math.Pow(magnitude, 1 / 2.4)) - 0.055);
    }

    private static double A98ToLinear(double channel)
    {
        var sign = channel < 0 ? -1.0 : 1.0;
        return sign * Math.Pow(Math.Abs(channel), 563.0 / 256.0);
    }

    private static double LinearToA98(double channel)
    {
        var sign = channel < 0 ? -1.0 : 1.0;
        return sign * Math.Pow(Math.Abs(channel), 256.0 / 563.0);
    }

    private static double ProPhotoToLinear(double channel)
    {
        var magnitude = Math.Abs(channel);
        var sign = channel < 0 ? -1.0 : 1.0;
        return magnitude <= 16.0 / 512.0 ? channel / 16.0 : sign * Math.Pow(magnitude, 1.8);
    }

    private static double LinearToProPhoto(double channel)
    {
        var magnitude = Math.Abs(channel);
        var sign = channel < 0 ? -1.0 : 1.0;
        return magnitude <= 1.0 / 512.0 ? channel * 16.0 : sign * Math.Pow(magnitude, 1 / 1.8);
    }

    private static double Rec2020ToLinear(double channel)
    {
        const double Alpha = 1.09929682680944;
        const double Beta = 0.018053968510807;
        var magnitude = Math.Abs(channel);
        var sign = channel < 0 ? -1.0 : 1.0;
        return magnitude < Beta * 4.5
            ? channel / 4.5
            : sign * Math.Pow((magnitude + Alpha - 1) / Alpha, 1 / 0.45);
    }

    private static double LinearToRec2020(double channel)
    {
        const double Alpha = 1.09929682680944;
        const double Beta = 0.018053968510807;
        var magnitude = Math.Abs(channel);
        var sign = channel < 0 ? -1.0 : 1.0;
        return magnitude < Beta
            ? channel * 4.5
            : sign * ((Alpha * Math.Pow(magnitude, 0.45)) - (Alpha - 1));
    }

    // ---------------------------------------------------------------- arithmetic

    private static Triple Transform(double[,] matrix, Triple v) => (
        (matrix[0, 0] * v.A) + (matrix[0, 1] * v.B) + (matrix[0, 2] * v.C),
        (matrix[1, 0] * v.A) + (matrix[1, 1] * v.B) + (matrix[1, 2] * v.C),
        (matrix[2, 0] * v.A) + (matrix[2, 1] * v.B) + (matrix[2, 2] * v.C));

    /// <summary>Inverts a 3×3 primary matrix, so each predefined space needs only its forward
    /// constants and the reverse direction cannot drift out of step with them.</summary>
    private static double[,] Invert(double[,] m)
    {
        var determinant =
            (m[0, 0] * ((m[1, 1] * m[2, 2]) - (m[1, 2] * m[2, 1]))) -
            (m[0, 1] * ((m[1, 0] * m[2, 2]) - (m[1, 2] * m[2, 0]))) +
            (m[0, 2] * ((m[1, 0] * m[2, 1]) - (m[1, 1] * m[2, 0])));

        var inverse = new double[3, 3];
        inverse[0, 0] = ((m[1, 1] * m[2, 2]) - (m[1, 2] * m[2, 1])) / determinant;
        inverse[0, 1] = ((m[0, 2] * m[2, 1]) - (m[0, 1] * m[2, 2])) / determinant;
        inverse[0, 2] = ((m[0, 1] * m[1, 2]) - (m[0, 2] * m[1, 1])) / determinant;
        inverse[1, 0] = ((m[1, 2] * m[2, 0]) - (m[1, 0] * m[2, 2])) / determinant;
        inverse[1, 1] = ((m[0, 0] * m[2, 2]) - (m[0, 2] * m[2, 0])) / determinant;
        inverse[1, 2] = ((m[0, 2] * m[1, 0]) - (m[0, 0] * m[1, 2])) / determinant;
        inverse[2, 0] = ((m[1, 0] * m[2, 1]) - (m[1, 1] * m[2, 0])) / determinant;
        inverse[2, 1] = ((m[0, 1] * m[2, 0]) - (m[0, 0] * m[2, 1])) / determinant;
        inverse[2, 2] = ((m[0, 0] * m[1, 1]) - (m[0, 1] * m[1, 0])) / determinant;
        return inverse;
    }
}
