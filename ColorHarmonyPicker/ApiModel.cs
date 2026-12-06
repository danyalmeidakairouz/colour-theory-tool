using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ColorHarmonyPicker;

/// <summary>
/// JSON shapes and lookups shared by the app's local API and the Colour Theory MCP server
/// (the MCP project links this file), so both describe colours identically.
/// </summary>
public static class ApiModel
{
    public const int DefaultPort = 47321;

    /// <summary>Every API request must carry this header. Browsers can't add it cross-origin without a CORS preflight, which the app never approves.</summary>
    public const string ClientHeader = "X-Colour-Theory";

    public static int Port =>
        int.TryParse(Environment.GetEnvironmentVariable("COLOUR_THEORY_PORT"), out int p) && p is > 0 and < 65536
            ? p
            : DefaultPort;

    public static JsonSerializerOptions Json { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep °, ·, — readable
    };

    public sealed record ColorInfo(string Hex, string Rgb, double Hue, double SaturationPercent, double BrightnessPercent);

    /// <summary>Partial update sent to the running app. Null fields are left unchanged.</summary>
    public sealed record AppUpdate(
        string? Color = null,
        string? Light = null,
        string? Harmony = null,
        string? Tab = null,
        string? Editing = null,
        string? Format = null);

    public static ColorInfo Info(Hsv c)
    {
        var color = c.ToColor();
        return new ColorInfo(
            ColorText.Format(color, ColorFormat.Hex),
            ColorText.Format(color, ColorFormat.Rgb),
            Math.Round(Hsv.WrapHue(c.H), 1),
            Math.Round(Math.Clamp(c.S, 0, 1) * 100, 1),
            Math.Round(Math.Clamp(c.V, 0, 1) * 100, 1));
    }

    public static object DescribeHarmonyInfo(Harmony h) => new
    {
        name = h.Name,
        summary = h.Summary,
        whenToUse = h.WhenToUse,
        bestRatio = h.Ratio,
        gameDesignTip = h.Tip,
    };

    public static object DescribeHarmony(Hsv baseColor, Harmony h) => new
    {
        name = h.Name,
        wheelNote = WheelNote,
        baseColor = Info(baseColor),
        summary = h.Summary,
        whenToUse = h.WhenToUse,
        bestRatio = h.Ratio,
        gameDesignTip = h.Tip,
        colors = h.Generate(baseColor).Select(p => new { role = p.Role, ratioPercent = p.Weight, color = Info(p.Color) }),
    };

    public static object DescribeShading(Hsv surface, Hsv light) => new
    {
        surface = Info(surface),
        light = Info(light),
        lightPreset = Shading.Presets.FirstOrDefault(p => p.Light == light)?.Name,
        litBase = Info(Shading.LocalColour(surface, light)),
        explanation = "9 steps from darkest shadow (1) to highlight (9). Step 5 (litBase) is the surface colour as it " +
                      "looks under this light: dim lights darken and desaturate it, and lights far from its hue mute it " +
                      "further; a bright white light leaves it unchanged. Lit steps rotate toward the light's hue, lose " +
                      "saturation and gain brightness; shadows rotate toward the light's complement on the painter's RYB " +
                      "wheel (yellow light → purple shadows, orange → blue), gain saturation and lose brightness. " +
                      "hueShift is in RYB-wheel degrees relative to the surface hue (positive = counter-clockwise); the " +
                      "'hue' values are still RGB/HSB degrees.",
        shadowHue = Hsv.WrapHue(Math.Round(Shading.ShadowHue(light), 1)),
        steps = Shading.Generate(surface, light).Select(s => new
        {
            step = s.Step,
            label = s.Label,
            hueShift = Math.Round(s.HueShift),
            color = Info(s.Color),
        }),
    };

    /// <summary>Matches a harmony by name, ignoring case, spaces and punctuation ("split complementary", "analogous triadic 9").</summary>
    public static Harmony? FindHarmony(string? name)
    {
        string key = Normalize(name);
        if (key.Length == 0) return null;
        return Harmonies.All.FirstOrDefault(h => Normalize(h.Name) == key)
            ?? Unique(Harmonies.All.Where(h => Normalize(h.Name).StartsWith(key, StringComparison.Ordinal)))
            ?? Unique(Harmonies.All.Where(h => Normalize(h.Name).Contains(key, StringComparison.Ordinal)));
    }

    /// <summary>Accepts a colour (hex / "r, g, b") or a light preset name ("Sun", "moonlight").</summary>
    public static bool TryParseLight(string? text, out Hsv light)
    {
        light = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string key = Normalize(text);
        var preset = Shading.Presets.FirstOrDefault(p => Normalize(p.Name) == key)
            ?? Unique(Shading.Presets.Where(p => Normalize(p.Name).StartsWith(key, StringComparison.Ordinal)));
        if (preset != null)
        {
            light = preset.Light;
            return true;
        }
        if (!ColorText.TryParse(text, out var c)) return false;
        light = Hsv.FromColor(c);
        return true;
    }

    /// <summary>Every hue angle (harmony offsets, shading shifts) is measured on the painter's RYB wheel.</summary>
    public const string WheelNote =
        "Hue offsets are measured on the painter's RYB wheel (red/green, blue/orange, yellow/purple are " +
        "complements). The 'hue' values are still RGB/HSB degrees.";

    public static string HarmonyNames => string.Join(", ", Harmonies.All.Select(h => h.Name));

    public static string PresetNames => string.Join(", ", Shading.Presets.Select(p => p.Name));

    private static T? Unique<T>(IEnumerable<T> matches) where T : class
    {
        var list = matches.Take(2).ToList();
        return list.Count == 1 ? list[0] : null;
    }

    private static string Normalize(string? s) =>
        s == null ? "" : new string(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
