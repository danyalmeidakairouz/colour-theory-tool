using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ColorHarmonyPicker;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ColourTheory.Mcp;

[McpServerToolType]
public static class ColourTools
{
    private const string ColorFormatHelp = "hex like '#1A8C9E' / '1A8C9E' / '#1AC', or RGB like '26, 140, 158'";

    // ---- Colour theory (works without the app) ----

    [McpServerTool(Name = "list_harmonies", ReadOnly = true, Idempotent = true)]
    [Description("Lists the colour harmonies Colour Theory knows (Monochromatic, Analogous, Complementary, " +
                 "Split-Complementary, Triadic, Analogous-Complementary, Analogous-Triadic 6 and 9) with when to use " +
                 "each in game design, the best colour ratio and a tip.")]
    public static string ListHarmonies() =>
        ToJson(Harmonies.All.Select(ApiModel.DescribeHarmonyInfo));

    [McpServerTool(Name = "generate_harmony", ReadOnly = true, Idempotent = true)]
    [Description("Generates a colour harmony palette from a base colour, with hue offsets measured on the painter's RYB " +
                 "wheel (red/green, blue/orange, yellow/purple are complements). Returns each colour (hex, rgb, HSB) with " +
                 "its role and recommended screen-ratio percentage, plus guidance on when to use the harmony.")]
    public static string GenerateHarmony(
        [Description("Base colour: " + ColorFormatHelp)] string color,
        [Description("Harmony name, e.g. 'Triadic', 'split complementary', 'analogous triadic 9'. See list_harmonies.")] string harmony)
    {
        var baseColor = ParseColor(color, "color");
        var h = ApiModel.FindHarmony(harmony)
            ?? throw new McpException($"Unknown harmony '{harmony}'. Use one of: {ApiModel.HarmonyNames}");
        return ToJson(ApiModel.DescribeHarmony(baseColor, h));
    }

    [McpServerTool(Name = "generate_shading", ReadOnly = true, Idempotent = true)]
    [Description("Generates a 9-step shading ramp (darkest shadow → highlight) for a surface colour under a light. " +
                 "Lit steps hue-shift toward the light, lose saturation and gain brightness; shadows hue-shift toward " +
                 "the light's complement on the painter's RYB wheel (yellow light → purple shadows), gain saturation " +
                 "and lose brightness.")]
    public static string GenerateShading(
        [Description("Surface colour: " + ColorFormatHelp)] string color,
        [Description("Light colour (" + ColorFormatHelp + ") or a preset name: Sun, Golden hour, Overcast, Moonlight, " +
                     "Torch / fire, Neon magenta, Toxic glow. Defaults to Sun.")] string light = "Sun")
    {
        var surface = ParseColor(color, "color");
        if (!ApiModel.TryParseLight(light, out var l))
            throw new McpException($"light '{light}' is not a colour ({ColorFormatHelp}) or a preset ({ApiModel.PresetNames}).");
        return ToJson(ApiModel.DescribeShading(surface, l));
    }

    [McpServerTool(Name = "list_light_presets", ReadOnly = true, Idempotent = true)]
    [Description("Lists the light presets available for shading (Sun, Moonlight, Torch, ...) with their colours.")]
    public static string ListLightPresets() =>
        ToJson(Shading.Presets.Select(p => new { name = p.Name, color = ApiModel.Info(p.Light) }));

    // ---- Driving the Colour Theory desktop app ----

    [McpServerTool(Name = "app_open", Idempotent = true)]
    [Description("Opens the Colour Theory desktop app if it isn't running, so the user can see colours you set with app_update.")]
    public static Task<string> AppOpen(CancellationToken ct) => AppClient.OpenAsync(ct);

    [McpServerTool(Name = "app_get_state", ReadOnly = true)]
    [Description("Reads what the user currently has in the Colour Theory app: the selected colour and light, active tab, " +
                 "harmony (with its generated palette) and the shading ramp. Use it when the user refers to " +
                 "'my colour' or 'what I picked'.")]
    public static Task<string> AppGetState(CancellationToken ct) => AppClient.GetStateAsync(ct);

    [McpServerTool(Name = "app_update")]
    [Description("Changes what the Colour Theory app shows, live in front of the user. Only the parameters you pass " +
                 "change. Returns the app's new state. Opens nothing: call app_open first if the app isn't running.")]
    public static Task<string> AppUpdate(
        [Description("Base / surface colour: " + ColorFormatHelp)] string? color = null,
        [Description("Light colour (" + ColorFormatHelp + ") or a light preset name, for the Shading tab.")] string? light = null,
        [Description("Harmony to select, e.g. 'Triadic'. See list_harmonies.")] string? harmony = null,
        [Description("Tab to show: 'harmony' or 'shading'.")] string? tab = null,
        [Description("In the Shading tab, which colour the picker edits: 'surface' or 'light'.")] string? editing = null,
        [Description("How values are displayed: 'hex' or 'rgb'.")] string? format = null,
        CancellationToken ct = default)
    {
        if (color is null && light is null && harmony is null && tab is null && editing is null && format is null)
            throw new McpException("Pass at least one of: color, light, harmony, tab, editing, format.");
        return AppClient.UpdateAsync(new ApiModel.AppUpdate(color, light, harmony, tab, editing, format), ct);
    }

    private static Hsv ParseColor(string text, string parameter) =>
        ColorText.TryParse(text, out var c)
            ? Hsv.FromColor(c)
            : throw new McpException($"{parameter} '{text}' isn't a colour. Use {ColorFormatHelp}.");

    private static string ToJson(object value) => JsonSerializer.Serialize(value, ApiModel.Json);
}
