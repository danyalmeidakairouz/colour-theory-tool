using System;
using System.Collections.Generic;
using System.Linq;

namespace ColorHarmonyPicker;

/// <summary>One color of a generated harmony, with its role and recommended share of the screen (percent).</summary>
public sealed record HarmonyColor(Hsv Color, string Role, int Weight);

public sealed record Harmony(
    string Name,
    string Summary,
    string WhenToUse,
    string Ratio,
    string Tip,
    Func<Hsv, IReadOnlyList<HarmonyColor>> Generator)
{
    /// <summary>Generates the palette; hue offsets are measured on the RYB wheel.</summary>
    public IReadOnlyList<HarmonyColor> Generate(Hsv baseColor) => Generator(baseColor);

    public override string ToString() => Name;
}

public static class Harmonies
{
    /// <summary>Builds a hue-rotation harmony: every color keeps the base saturation/brightness.</summary>
    private static Func<Hsv, IReadOnlyList<HarmonyColor>> Hues(params (double Offset, string Role, int Weight)[] spec) =>
        baseColor => spec
            .Select(s => new HarmonyColor(
                baseColor with { H = s.Offset == 0 ? baseColor.H : Ryb.Rotate(baseColor.H, s.Offset) },
                s.Role, s.Weight))
            .ToArray();

    private static IReadOnlyList<HarmonyColor> Monochromatic(Hsv b) =>
    [
        new(b with { V = b.V * 0.35 }, "Deep shade", 10),
        new(b with { V = b.V * 0.65 }, "Shade", 25),
        new(b, "Base", 45),
        new(b with { S = b.S * 0.6, V = b.V + (1 - b.V) * 0.5 }, "Tint", 15),
        new(b with { S = b.S * 0.3, V = b.V + (1 - b.V) * 0.85 }, "Highlight", 5),
    ];

    public static IReadOnlyList<Harmony> All { get; } =
    [
        new(
            "Monochromatic",
            "One hue, varied only in brightness and saturation.",
            "Best for building a strong, cohesive mood: a single biome or level identity (ice cave, toxic swamp, " +
            "haunted manor), flashbacks, noir or horror scenes, and clean minimal UI skins. Because there is no hue " +
            "contrast, value (light vs. dark) carries all the readability, so it is also a great way to test whether " +
            "your scene reads in grayscale.",
            "≈45% mid tone for the environment, 25% shade for shadows and silhouettes, 15% tint for lit surfaces " +
            "and UI, and keep the extremes (10% deep shade, 5% highlight) for depth and focal points.",
            "Reserve the brightest and darkest values for gameplay-critical objects (player, hazards, pickups) " +
            "so they don't blend into the scene.",
            Monochromatic),

        new(
            "Analogous",
            "Three neighbouring hues (±30°) on the wheel.",
            "Feels natural, calm and comfortable for long play sessions. Ideal for environments and backgrounds: " +
            "forests, deserts, sunsets, lava caverns, underwater levels. Great for establishing time-of-day or " +
            "temperature (warm vs. cool areas) without visual tension.",
            "60-30-10: the center hue dominates (~60%), one neighbour supports (~30%), the other is a small " +
            "accent (~10%).",
            "Hue contrast is low, so separate gameplay layers with value and saturation, or switch to " +
            "Analogous-Complementary to get a contrasting pop for interactables.",
            Hues((-30, "Support", 30), (0, "Dominant", 60), (30, "Accent", 10))),

        new(
            "Complementary",
            "The base hue and its direct opposite (180°).",
            "Maximum contrast and visual pop. Use it to make the player, enemies, pickups or objectives stand out " +
            "from the environment, for opposing factions or teams (hero vs. villain, red vs. blue), damage/heal " +
            "feedback, and call-to-action UI buttons.",
            "≈75% dominant hue, ≈25% complement. For a pure focal accent go 90/10. Never 50/50 — the two hues " +
            "fight for attention and vibrate.",
            "Desaturate or darken the dominant hue for the world, keep the complement saturated for the things " +
            "the player must notice.",
            Hues((0, "Dominant", 75), (180, "Complement", 25))),

        new(
            "Split-Complementary",
            "The base hue plus the two hues beside its complement (150° and 210°).",
            "Strong contrast with less tension than a pure complement — the most forgiving high-contrast scheme. " +
            "Great for character and costume design (one main color + two accents), stylized colorful worlds, and " +
            "UIs that need several distinct but friendly highlight colors.",
            "60-30-10: base hue ~60%, one split hue ~30%, the other ~10% as an accent.",
            "Use the warmer of the two split hues for interactive elements; warm colors advance and draw the eye.",
            Hues((0, "Dominant", 60), (150, "Secondary", 30), (210, "Accent", 10))),

        new(
            "Triadic",
            "Three hues evenly spaced at 120°.",
            "Vibrant, playful and balanced. Perfect for casual, kids' and cartoon-styled games, platformers, and " +
            "for systems that need three clearly separate identities: three factions or classes, health / mana / " +
            "stamina, elemental types, rock-paper-scissors mechanics.",
            "60-30-10: pick one hue to dominate (~60%), one to support (~30%) and one as accent (~10%).",
            "Triads get garish fast — soften the two non-dominant hues (lower saturation or tint them) and keep " +
            "full saturation for small accents only.",
            Hues((0, "Dominant", 60), (120, "Secondary", 30), (240, "Accent", 10))),

        new(
            "Analogous-Complementary",
            "An analogous trio plus the complement of the center hue.",
            "Combines the harmony of an analogous world with one contrasting pop. Ideal for guiding the player's " +
            "eye: an orange autumn forest with a blue magic portal, a teal underwater level with pink coral " +
            "treasure, a green jungle with a red objective marker.",
            "≈90% analogous group (50% center, 20% each neighbour), ≈10% complement reserved strictly for points " +
            "of interest.",
            "The less the complement is used, the more powerful it becomes — treat it as your \"look here\" color.",
            Hues((-30, "Support", 20), (0, "Dominant", 50), (30, "Support", 20), (180, "Focal accent", 10))),

        new(
            "Analogous-Triadic (6-Color)",
            "Each of the three triadic hues paired with its analogous neighbour (+30°).",
            "A larger, still-harmonious palette for full projects: world maps with several biomes, faction systems " +
            "where each faction needs a main color and a variant, card games and rarity tiers, and UIs with many " +
            "states. Every pair gives you a main hue plus a related secondary.",
            "One pair dominates (~60%: 40 + 20), the second pair supports (~25%: 15 + 10), the third pair is the " +
            "accent family (~15%: 10 + 5).",
            "Assign one pair per gameplay meaning (e.g. friendly / hostile / neutral) and keep the meaning " +
            "consistent across HUD, VFX and world art.",
            Hues(
                (0, "A · main", 40), (30, "A · variant", 20),
                (120, "B · main", 15), (150, "B · variant", 10),
                (240, "C · main", 10), (270, "C · variant", 5))),

        new(
            "Analogous-Triadic (9-Color Expanded)",
            "Each of the three triadic hues flanked by both analogous neighbours (±30°).",
            "A complete style-guide palette for big games: RPGs, strategy and open-world titles with many regions, " +
            "elemental systems, item rarity, and large UI kits. Each triad family becomes a region, faction or " +
            "element with three internal shades to play with.",
            "Dominant family ~60%, secondary family ~30%, accent family ~10%. Inside each family the center hue " +
            "takes about half, its neighbours split the rest.",
            "Nine hues at full saturation is noisy — vary brightness and saturation per family so each one reads " +
            "as a group rather than nine separate colors.",
            Hues(
                (-30, "A · −30°", 15), (0, "A · main", 30), (30, "A · +30°", 15),
                (90, "B · −30°", 8), (120, "B · main", 14), (150, "B · +30°", 8),
                (210, "C · −30°", 3), (240, "C · main", 4), (270, "C · +30°", 3))),
    ];
}
