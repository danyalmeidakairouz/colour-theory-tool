using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace ColorHarmonyPicker;

/// <summary>Hue in degrees [0,360), saturation and value (brightness) in [0,1].</summary>
public readonly record struct Hsv(double H, double S, double V)
{
    public static double WrapHue(double h) => ((h % 360) + 360) % 360;

    public Color ToColor()
    {
        double h = WrapHue(H);
        double s = Math.Clamp(S, 0, 1);
        double v = Math.Clamp(V, 0, 1);
        double c = v * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = v - c;
        (double r, double g, double b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return Color.FromRgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    /// <summary>Converts RGB to HSV. For greys (no hue information) the fallback hue is kept.</summary>
    public static Hsv FromColor(Color color, double fallbackHue = 0)
    {
        double r = color.R / 255d, g = color.G / 255d, b = color.B / 255d;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double h;
        if (delta == 0) h = fallbackHue;
        else if (max == r) h = 60 * ((g - b) / delta);
        else if (max == g) h = 60 * ((b - r) / delta + 2);
        else h = 60 * ((r - g) / delta + 4);

        double s = max == 0 ? 0 : delta / max;
        return new Hsv(WrapHue(h), s, max);
    }

    private static byte ToByte(double d) => (byte)Math.Clamp(Math.Round(d * 255), 0, 255);
}

/// <summary>
/// Converts hues between the RGB/HSB wheel and the painter's RYB wheel, which the app uses for every hue angle
/// (ring layout, harmony rotations, shading). Only the hue is remapped (saturation and brightness are kept), using a
/// piecewise-linear table, so it's an approximation: there's no single standard RYB.
/// </summary>
public static class Ryb
{
    // (RYB hue, RGB hue) anchors: red, orange, yellow, green, blue, purple, red.
    private static readonly (double Ryb, double Rgb)[] Anchors =
    [
        (0, 0), (60, 30), (120, 60), (180, 120), (240, 240), (300, 280), (360, 360),
    ];

    public static double ToRgbHue(double rybHue) => Map(rybHue, a => a.Ryb, a => a.Rgb);

    public static double FromRgbHue(double rgbHue) => Map(rgbHue, a => a.Rgb, a => a.Ryb);

    /// <summary>Rotates an RGB/HSB hue by <paramref name="degrees"/> measured on the RYB wheel.</summary>
    public static double Rotate(double rgbHue, double degrees) => ToRgbHue(FromRgbHue(rgbHue) + degrees);

    private static double Map(double hue, Func<(double Ryb, double Rgb), double> from, Func<(double Ryb, double Rgb), double> to)
    {
        double h = Hsv.WrapHue(hue);
        for (int i = 1; i < Anchors.Length; i++)
        {
            double x1 = from(Anchors[i]);
            if (h > x1) continue;
            double x0 = from(Anchors[i - 1]), y0 = to(Anchors[i - 1]), y1 = to(Anchors[i]);
            return Hsv.WrapHue(y0 + (h - x0) / (x1 - x0) * (y1 - y0));
        }
        return h; // unreachable: WrapHue keeps h below 360
    }
}

public enum ColorFormat { Hex, Rgb }

public static partial class ColorText
{
    public static string Format(Color c, ColorFormat format) => format == ColorFormat.Hex
        ? $"#{c.R:X2}{c.G:X2}{c.B:X2}"
        : $"{c.R}, {c.G}, {c.B}";

    /// <summary>Accepts "#RRGGBB", "RRGGBB", "#RGB", "r, g, b", "rgb(r g b)".</summary>
    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim();

        var hex = HexRegex().Match(t);
        if (hex.Success)
        {
            string digits = hex.Groups[1].Success ? hex.Groups[1].Value : hex.Groups[2].Value;
            if (digits.Length == 3)
                digits = string.Concat(digits[0], digits[0], digits[1], digits[1], digits[2], digits[2]);
            int value = int.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            color = Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
            return true;
        }

        if (!RgbRegex().IsMatch(t)) return false;
        var numbers = NumberRegex().Matches(t);
        if (numbers.Count != 3) return false;
        var parts = new byte[3];
        for (int i = 0; i < 3; i++)
        {
            if (!int.TryParse(numbers[i].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n > 255)
                return false;
            parts[i] = (byte)n;
        }
        color = Color.FromRgb(parts[0], parts[1], parts[2]);
        return true;
    }

    /// <summary>Picks black or white text for readability on the given background.</summary>
    public static Color ContrastText(Color bg) =>
        0.2126 * bg.R + 0.7152 * bg.G + 0.0722 * bg.B > 150 ? Color.FromRgb(20, 20, 20) : Colors.White;

    [GeneratedRegex("^(?:#?([0-9a-fA-F]{6})|#([0-9a-fA-F]{3}))$")]
    private static partial Regex HexRegex();

    [GeneratedRegex(@"^(rgb\s*)?\(?\s*\d{1,3}\s*[,;\s]\s*\d{1,3}\s*[,;\s]\s*\d{1,3}\s*\)?$", RegexOptions.IgnoreCase)]
    private static partial Regex RgbRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberRegex();
}
