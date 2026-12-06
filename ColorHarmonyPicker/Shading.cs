using System;
using System.Collections.Generic;

namespace ColorHarmonyPicker;

/// <summary>One step of a shading ramp. <see cref="HueShift"/> is in RYB-wheel degrees relative to the base hue.</summary>
public sealed record Shade(Hsv Color, int Step, double HueShift, string Label);

public sealed record LightPreset(string Name, Hsv Light);

/// <summary>
/// Builds a 9-step dark→bright ramp for a surface colour under a coloured light.
/// Lit steps drift toward the light's hue, lose saturation and gain brightness; shadow steps drift toward the
/// light's complement (ambient / sky bounce), gain saturation and lose brightness. Plotted on the S/B square,
/// the steps trace an arc rather than a straight line.
/// All hue maths (distances, complements, shifts) runs on the painter's RYB wheel, so a yellow light gives purple
/// shadows and an orange one blue shadows. Inputs and outputs are still RGB/HSB colours.
/// </summary>
public static class Shading
{
    public const int Count = 9;
    private const int Mid = Count / 2;

    public static IReadOnlyList<LightPreset> Presets { get; } =
    [
        new("Sun", new Hsv(48, 0.35, 1)),
        new("Golden hour", new Hsv(32, 0.65, 1)),
        new("Overcast", new Hsv(210, 0.08, 0.85)),
        new("Moonlight", new Hsv(222, 0.45, 0.7)),
        new("Torch / fire", new Hsv(24, 0.8, 1)),
        new("Neon magenta", new Hsv(305, 0.7, 1)),
        new("Toxic glow", new Hsv(95, 0.75, 0.95)),
    ];

    /// <summary>
    /// Fraction of the way the end steps rotate toward the light (highlight) or its complement (darkest shadow).
    /// A strong, saturated light pulls about a third of the way; a neutral or dark light doesn't pull at all.
    /// </summary>
    public static double PullStrength(Hsv light) =>
        0.35 * Math.Sqrt(Math.Clamp(light.S, 0, 1)) * Math.Sqrt(Math.Clamp(light.V, 0, 1));

    /// <summary>
    /// The surface colour as it looks under the light (step 5 of the ramp). A bright white light leaves it unchanged.
    /// A dim light darkens and desaturates it (night scenes read muted), and a coloured light whose hue is far from the
    /// surface's carries little of what the surface reflects, so it mutes and darkens it further. The hue is nudged
    /// toward the light.
    /// </summary>
    public static Hsv LocalColour(Hsv surface, Hsv light) =>
        FromRyb(LocalColourRyb(ToRyb(surface), ToRyb(light)));

    /// <summary><see cref="LocalColour"/> with every hue already on the RYB wheel.</summary>
    private static Hsv LocalColourRyb(Hsv surface, Hsv light)
    {
        double lightS = Math.Clamp(light.S, 0, 1);
        double lightV = Math.Clamp(light.V, 0, 1);
        double delta = ShortestDelta(surface.H, light.H);
        // A grey has no real hue, so its stored hue must not decide how much the light mutes or turns it.
        double hueConfidence = HueConfidence(surface.S);
        double mismatch = Math.Abs(delta) / 180 * hueConfidence;

        double hue = surface.H + delta * PullStrength(light) * 0.5 * hueConfidence * OppositeFade(delta);
        double s = Math.Clamp(surface.S, 0, 1) * (1 - 0.6 * lightS * mismatch) * (0.4 + 0.6 * lightV);
        double v = Math.Clamp(surface.V, 0, 1) * (1 - 0.35 * lightS * mismatch) * (0.45 + 0.55 * lightV);
        return new Hsv(Hsv.WrapHue(hue), Math.Clamp(s, 0, 1), Math.Clamp(v, 0, 1));
    }

    /// <param name="picked">The surface colour as picked (its colour under plain white light).</param>
    /// <returns>Steps as RGB/HSB colours; <see cref="Shade.HueShift"/> is in RYB-wheel degrees.</returns>
    public static IReadOnlyList<Shade> Generate(Hsv picked, Hsv light)
    {
        var shades = GenerateRyb(ToRyb(picked), ToRyb(light));
        for (int i = 0; i < shades.Length; i++) shades[i] = shades[i] with { Color = FromRyb(shades[i].Color) };
        return shades;
    }

    /// <summary>The ramp with every hue (inputs, outputs and shifts) on the RYB wheel.</summary>
    private static Shade[] GenerateRyb(Hsv picked, Hsv light)
    {
        // Build the ramp around the colour as it actually looks under this light.
        var surface = LocalColourRyb(picked, light);
        double baseShift = ShortestDelta(picked.H, surface.H);
        double pull = PullStrength(light);
        double lightV = Math.Clamp(light.V, 0, 1);
        double lightS = Math.Clamp(light.S, 0, 1);
        double baseS = Math.Clamp(surface.S, 0, 1);
        double baseV = Math.Clamp(surface.V, 0, 1);

        // How much the surface's own hue means: greys/whites have no real hue, so they take on the light's
        // hue in the lit steps and the ambient (complement) hue in the shadows. Judged on the picked colour, since a
        // dim light lowers the adapted saturation without turning a real colour into a grey.
        double hueConfidence = HueConfidence(picked.S);

        // How bright the top highlight can get: a dim light can't push highlights all the way up.
        double ceiling = 0.6 + 0.4 * lightV;
        double topV = baseV + (Math.Max(baseV, ceiling) - baseV) * 0.9;
        // Shadows gain saturation (more when the colour has room to grow). For greys this is only the
        // ambient tint, so a neutral light keeps grey shadows grey.
        double satGain = (1 - baseS) * 0.55 * (lightS + (1 - lightS) * hueConfidence);
        // Highlights wash out. A coloured light close to the surface's hue keeps them rich; one far away on the
        // wheel mixes toward grey (like complementary paints), so the highlights lose much more saturation.
        // (LocalColour already muted the whole colour for the mismatch, so this extra term is kept mild.)
        double lightDelta = ShortestDelta(surface.H, light.H);
        // Direction and the ambiguity fades are judged on the picked hue: LocalColour has already nudged the base
        // toward the light, which would otherwise hide how close to "exactly opposite" the light really is.
        double pickedDelta = ShortestDelta(picked.H, light.H);
        double mismatch = Math.Abs(lightDelta) / 180;
        double satLoss = Math.Clamp(0.7 + lightS * (0.25 * mismatch - 0.3), 0, 0.95);
        // Greys pick up a tint of the light in their lit steps.
        double litTint = (1 - hueConfidence) * lightS * 0.3;
        // Extra rotation allowed for greys, so they adopt the light/ambient hue. Only a coloured light can do that.
        double greySnap = 180 * (1 - hueConfidence) * Math.Min(1, lightS * 4) * Math.Sqrt(lightV);

        var shades = new Shade[Count];
        for (int i = 0; i < Count; i++)
        {
            double t = (i - Mid) / (double)Mid; // -1 (darkest) .. +1 (brightest)
            double a = Math.Abs(t);

            // Lit steps head for the light's hue; shadows head the other way round the wheel, to its complement.
            // Where the direction is ambiguous (light on or opposite the surface hue) the pull fades to zero, so a
            // tiny nudge of either colour can't flip the ramp.
            double delta, fade;
            if (t >= 0)
            {
                delta = lightDelta;
                fade = OppositeFade(pickedDelta);
            }
            else
            {
                double direction = pickedDelta == 0 ? 1 : -Math.Sign(pickedDelta);
                delta = direction * (180 - Math.Abs(lightDelta));
                fade = Math.Min(1, Math.Abs(pickedDelta) / FadeDegrees);
            }
            // Coloured surfaces rotate a share of the way toward the target, so where the light sits on the wheel
            // matters. Greys snap to the light/ambient hue, since their own hue is meaningless.
            double shiftLimit = Math.Abs(delta) * pull * a * fade + greySnap * Math.Min(1, a * 2);
            double shift = a == 0 ? 0 : Math.Sign(delta) * Math.Min(Math.Abs(delta), shiftLimit);

            double s, v;
            if (t < 0)
            {
                v = baseV * (1 - 0.8 * Math.Pow(a, 1.1));
                // Peaks around two-thirds of the way down, then eases off: this bends the path into an arc.
                s = baseS + satGain * Math.Sin(a * Math.PI * 0.75);
            }
            else
            {
                v = baseV + (topV - baseV) * Math.Sin(a * Math.PI / 2);
                s = baseS * (1 - satLoss * Math.Pow(a, 1.3)) + litTint * a;
            }

            s = Math.Clamp(s, 0, 1);
            var color = new Hsv(Hsv.WrapHue(surface.H + shift), s, Math.Clamp(v, 0, 1));
            // Report the shift relative to the picked colour; an invisible shift on a pure grey isn't worth reporting.
            double totalShift = s < 0.02 ? 0 : shift + baseShift;
            shades[i] = new Shade(color, i + 1, totalShift, LabelFor(i));
        }
        return shades;
    }

    private const double FadeDegrees = 15;

    /// <summary>The light's complement on the RYB wheel (where the shadows head), as an RGB/HSB hue.</summary>
    public static double ShadowHue(Hsv light) => Ryb.Rotate(light.H, 180);

    private static Hsv ToRyb(Hsv c) => c with { H = Ryb.FromRgbHue(c.H) };

    private static Hsv FromRyb(Hsv c) => c with { H = Ryb.ToRgbHue(c.H) };

    /// <summary>1 normally, easing to 0 as the light gets within a few degrees of exactly opposite the hue.</summary>
    private static double OppositeFade(double delta) => Math.Min(1, (180 - Math.Abs(delta)) / FadeDegrees);

    private static double HueConfidence(double saturation) => SmoothStep(Math.Clamp(saturation / 0.25, 0, 1));

    /// <summary>Signed shortest angle (degrees, in [-180, 180)) to rotate <paramref name="from"/> onto <paramref name="to"/>.</summary>
    public static double ShortestDelta(double from, double to) => Hsv.WrapHue(to - from + 180) - 180;

    private static double SmoothStep(double x) => x * x * (3 - 2 * x);

    private static string LabelFor(int i) => i switch
    {
        0 => "Darkest",
        < Mid => "Shadow",
        Mid => "Base (lit)",
        Count - 1 => "Highlight",
        _ => "Lit",
    };
}
