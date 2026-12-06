using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ColorHarmonyPicker;

public sealed record SwatchItem(Brush Fill, string Value, string Caption);

public partial class MainWindow : Window
{
    private enum EditTarget { Surface, Light }

    private static readonly Brush ActiveTileBorder = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
    private static readonly Brush InactiveTileBorder = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));

    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Hsv _color = new(187, 0.85, 0.62);
    private Hsv _light = Shading.Presets[0].Light;
    private EditTarget _target = EditTarget.Surface;
    private ColorFormat _format = ColorFormat.Hex;
    private IReadOnlyList<HarmonyColor> _palette = Array.Empty<HarmonyColor>();
    private IReadOnlyList<Shade> _shades = Array.Empty<Shade>();
    private bool _ready;
    private bool _syncing;
    private LocalApi? _api;

    public MainWindow()
    {
        InitializeComponent();
        _statusTimer.Tick += (_, _) => { StatusText.Text = ""; _statusTimer.Stop(); };

        // Don't open taller than the screen (e.g. laptops at 150% scaling).
        var workArea = SystemParameters.WorkArea;
        MinHeight = Math.Min(MinHeight, workArea.Height);
        Height = Math.Min(Height, workArea.Height);

        HarmonyBox.ItemsSource = Harmonies.All;
        HarmonyBox.SelectedIndex = 0;
        PresetList.ItemsSource = Shading.Presets;

        _ready = true;
        Refresh();

        // Local API used by the Colour Theory MCP server (Claude Code). A second instance just skips it.
        _api = new LocalApi(this);
        if (!_api.TryStart())
        {
            _api.Dispose();
            _api = null;
            Title += $"  (Claude link off: port {ApiModel.Port} is in use, maybe another copy is open)";
        }
        Closed += (_, _) => _api?.Dispose();
    }

    /// <summary>Snapshot for GET /state. Must run on the UI thread.</summary>
    internal object GetApiState() => new
    {
        app = "Colour Theory",
        tab = IsShading ? "shading" : "harmony",
        editing = _target == EditTarget.Light ? "light" : "surface",
        format = _format == ColorFormat.Hex ? "hex" : "rgb",
        color = ApiModel.Info(_color),
        light = ApiModel.Info(_light),
        harmony = ApiModel.DescribeHarmony(_color, SelectedHarmony),
        shading = ApiModel.DescribeShading(_color, _light),
    };

    /// <summary>Applies a POST /update. All fields are validated before anything changes. Must run on the UI thread.</summary>
    internal (string? Error, object? State) ApplyApiUpdate(ApiModel.AppUpdate update)
    {
        var errors = new List<string>();

        Hsv? color = null;
        if (update.Color != null)
        {
            if (ColorText.TryParse(update.Color, out var c)) color = Hsv.FromColor(c, _color.H);
            else errors.Add($"color '{update.Color}' is not a hex (#1A8C9E) or RGB (26, 140, 158) value");
        }

        Hsv? light = null;
        if (update.Light != null)
        {
            if (ApiModel.TryParseLight(update.Light, out var l)) light = l;
            else errors.Add($"light '{update.Light}' is not a colour or a preset ({ApiModel.PresetNames})");
        }

        Harmony? harmony = null;
        if (update.Harmony != null)
        {
            harmony = ApiModel.FindHarmony(update.Harmony);
            if (harmony == null) errors.Add($"harmony '{update.Harmony}' not found; use one of: {ApiModel.HarmonyNames}");
        }

        bool? shadingTab = update.Tab?.Trim().ToLowerInvariant() switch
        {
            null => null,
            "harmony" or "colour harmony" or "color harmony" => false,
            "shading" => true,
            _ => Fail(errors, $"tab '{update.Tab}' must be 'harmony' or 'shading'"),
        };

        EditTarget? target = update.Editing?.Trim().ToLowerInvariant() switch
        {
            null => null,
            "surface" or "colour" or "color" => EditTarget.Surface,
            "light" => EditTarget.Light,
            _ => FailTarget(errors, $"editing '{update.Editing}' must be 'surface' or 'light'"),
        };

        ColorFormat? format = update.Format?.Trim().ToLowerInvariant() switch
        {
            null => null,
            "hex" => ColorFormat.Hex,
            "rgb" => ColorFormat.Rgb,
            _ => FailFormat(errors, $"format '{update.Format}' must be 'hex' or 'rgb'"),
        };

        if (errors.Count > 0) return (string.Join("; ", errors), null);

        _ready = false; // batch: one Refresh at the end
        try
        {
            if (color is { } newColor) _color = newColor;
            if (light is { } newLight) _light = newLight;
            if (harmony != null) HarmonyBox.SelectedItem = harmony;
            if (target is { } newTarget) _target = newTarget;
            if (shadingTab == true) ShadingTab.IsChecked = true;
            if (shadingTab == false) HarmonyTab.IsChecked = true;
            if (format == ColorFormat.Hex) HexRadio.IsChecked = true;
            if (format == ColorFormat.Rgb) RgbRadio.IsChecked = true;
            if (format is { } newFormat) _format = newFormat;
        }
        finally
        {
            _ready = true;
        }
        Refresh();
        return (null, GetApiState());

        static bool? Fail(List<string> e, string m) { e.Add(m); return null; }
        static EditTarget? FailTarget(List<string> e, string m) { e.Add(m); return null; }
        static ColorFormat? FailFormat(List<string> e, string m) { e.Add(m); return null; }
    }

    private bool IsShading => ShadingTab.IsChecked == true;

    private bool EditingLight => IsShading && _target == EditTarget.Light;

    /// <summary>The colour the wheel, sliders and value box are currently editing.</summary>
    private Hsv Active
    {
        get => EditingLight ? _light : _color;
        set
        {
            if (EditingLight) _light = value;
            else _color = value;
        }
    }

    private Harmony SelectedHarmony => (Harmony)HarmonyBox.SelectedItem;

    private string Format(Color c) => ColorText.Format(c, _format);

    /// <summary>Pushes the model to every view; <paramref name="source"/> is the control the change came from.</summary>
    private void Refresh(object? source = null)
    {
        if (!_ready) return;
        var active = Active;
        var activeColor = active.ToColor();

        _syncing = true;
        try
        {
            if (source != Wheel) Wheel.SetColor(active);
            if (source != SatSlider) SatSlider.Value = active.S * 100;
            if (source != BriSlider) BriSlider.Value = active.V * 100;
            if (source != ValueBox)
            {
                ValueBox.Text = Format(activeColor);
                if (ValueBox.IsKeyboardFocused) ValueBox.CaretIndex = ValueBox.Text.Length;
                ValueBox.ClearValue(ForegroundProperty);
            }
        }
        finally
        {
            _syncing = false;
        }

        SatSlider.Background = new LinearGradientBrush((active with { S = 0 }).ToColor(), (active with { S = 1 }).ToColor(), 0);
        BriSlider.Background = new LinearGradientBrush(Colors.Black, (active with { V = 1 }).ToColor(), 0);
        SatValue.Text = $"{active.S * 100:0}%";
        BriValue.Text = $"{active.V * 100:0}%";
        HsbText.Text = $"H {Math.Round(active.H) % 360:0}°   S {active.S * 100:0}%   B {active.V * 100:0}%";

        bool shading = IsShading;
        HarmonyPanel.Visibility = shading ? Visibility.Collapsed : Visibility.Visible;
        ShadingPanel.Visibility = shading ? Visibility.Visible : Visibility.Collapsed;
        Preview.Visibility = shading ? Visibility.Collapsed : Visibility.Visible;
        TargetTiles.Visibility = shading ? Visibility.Visible : Visibility.Collapsed;

        if (shading) RefreshShading();
        else RefreshHarmony();
    }

    private void RefreshHarmony()
    {
        EditorLabel.Text = "BASE COLOUR";
        Preview.Background = new SolidColorBrush(_color.ToColor());

        var harmony = SelectedHarmony;
        HarmonyTitle.Text = harmony.Name;
        HarmonySummary.Text = harmony.Summary;
        WhenText.Text = harmony.WhenToUse;
        RatioText.Text = harmony.Ratio;
        TipText.Text = harmony.Tip;

        _palette = harmony.Generate(_color);
        Wheel.Markers = _palette.Select(p => p.Color).ToArray();
        Wheel.SquarePath = Array.Empty<Hsv>();
        Wheel.LightMarker = null;

        BottomHeader.Text = "PALETTE  ·  click a swatch to copy its value";
        BuildBar(_palette.Select(p => (p.Color.ToColor(), (double)p.Weight,
            p.Weight >= 5 ? $"{p.Weight}%" : "", $"{p.Role}: {p.Weight}%")));
        Swatches.ItemsSource = _palette
            .Select(p =>
            {
                var c = p.Color.ToColor();
                return new SwatchItem(new SolidColorBrush(c), Format(c), $"{p.Role} · {p.Weight}%");
            })
            .ToList();
    }

    private void RefreshShading()
    {
        EditorLabel.Text = EditingLight ? "EDITING: LIGHT COLOUR" : "EDITING: SURFACE COLOUR";
        ColourTile.Background = new SolidColorBrush(_color.ToColor());
        LightTile.Background = new SolidColorBrush(_light.ToColor());
        ColourTile.BorderBrush = EditingLight ? InactiveTileBorder : ActiveTileBorder;
        LightTile.BorderBrush = EditingLight ? ActiveTileBorder : InactiveTileBorder;

        _shades = Shading.Generate(_color, _light);
        var shadeColors = _shades.Select(s => s.Color).ToArray();
        Wheel.Markers = shadeColors;
        // The square shows the light's hue while editing it, so the surface arc would be misleading there.
        Wheel.SquarePath = EditingLight ? Array.Empty<Hsv>() : shadeColors;
        Wheel.LightMarker = EditingLight ? null : _light; // when editing the light, the handle already shows it

        double highShift = _shades[^1].HueShift, lowShift = _shades[0].HueShift;
        LightInfoText.Text = Shading.PullStrength(_light) < 0.03
            ? $"This light is almost neutral (saturation {_light.S * 100:0}%), so the ramp changes mostly in " +
              $"saturation and brightness with very little hue shift. Light brightness ({_light.V * 100:0}%) " +
              "sets how far the highlights can climb."
            : $"Highlights drift toward H {Math.Round(_light.H) % 360:0}° (the light) and shadows toward " +
              $"H {Math.Round(Shading.ShadowHue(_light)) % 360:0}° (its complement, directly opposite on this painter's ring; H values are HSB degrees). " +
              $"For this colour that's {FormatShift(highShift)} at the highlight and {FormatShift(lowShift)} at the darkest " +
              "step: the further the light sits from the colour on the wheel, the bigger the shift, and the more the " +
              $"highlights wash out. The light's saturation ({_light.S * 100:0}%) sets how hard it pulls, and its brightness " +
              $"({_light.V * 100:0}%) how far the highlights can climb. Shifts are measured on this RYB wheel; positive " +
              "turns counter-clockwise.";

        BottomHeader.Text = "SHADING RAMP  ·  deepest shadow → highlight  ·  hue shifts in RYB degrees  ·  click a swatch to copy its value";
        BuildBar(_shades.Select(s => (s.Color.ToColor(), 1d, s.Step.ToString(), $"{s.Step}. {s.Label}")));
        Swatches.ItemsSource = _shades
            .Select(s =>
            {
                var c = s.Color.ToColor();
                return new SwatchItem(new SolidColorBrush(c), Format(c), $"{s.Label} · {FormatShift(s.HueShift)}");
            })
            .ToList();
    }

    private static string FormatShift(double shift)
    {
        double rounded = Math.Round(shift);
        return rounded == 0 ? "±0°" : $"{rounded:+0;−0}°";
    }

    /// <summary>Fills the strip above the swatches: proportional cells for harmonies, equal cells for the ramp.</summary>
    private void BuildBar(IEnumerable<(Color Color, double Weight, string Text, string Tooltip)> cells)
    {
        RatioBar.Children.Clear();
        RatioBar.ColumnDefinitions.Clear();
        int i = 0;
        foreach (var (color, weight, text, tooltip) in cells)
        {
            RatioBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            var cell = new Border { Background = new SolidColorBrush(color), ToolTip = tooltip };
            if (text.Length > 0)
            {
                cell.Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(ColorText.ContrastText(color)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }
            Grid.SetColumn(cell, i++);
            RatioBar.Children.Add(cell);
        }
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void ColourTile_Click(object sender, MouseButtonEventArgs e)
    {
        _target = EditTarget.Surface;
        Keyboard.ClearFocus(); // so typing doesn't silently edit the other colour
        Refresh();
    }

    private void LightTile_Click(object sender, MouseButtonEventArgs e)
    {
        _target = EditTarget.Light;
        Keyboard.ClearFocus();
        Refresh();
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not LightPreset preset) return;
        _light = preset.Light;
        Refresh();
        ShowStatus($"Light: {preset.Name}");
    }

    private void Wheel_ColorChanged(object? sender, EventArgs e)
    {
        Active = new Hsv(Wheel.Hue, Wheel.Saturation, Wheel.Brightness);
        Refresh(Wheel);
    }

    private void SatSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _syncing) return;
        Active = Active with { S = e.NewValue / 100 };
        Refresh(SatSlider);
    }

    private void BriSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _syncing) return;
        Active = Active with { V = e.NewValue / 100 };
        Refresh(BriSlider);
    }

    private void HarmonyBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void Format_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return; // fires during InitializeComponent, before RgbRadio exists
        _format = RgbRadio.IsChecked == true ? ColorFormat.Rgb : ColorFormat.Hex;
        Refresh();
    }

    private void ValueBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _syncing) return;
        if (ColorText.TryParse(ValueBox.Text, out var c))
        {
            ValueBox.ClearValue(ForegroundProperty);
            Active = Hsv.FromColor(c, Active.H);
            Refresh(ValueBox);
        }
        else
        {
            ValueBox.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A));
        }
    }

    private void ValueBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Refresh(); // normalises the text to the current format
        ValueBox.SelectAll();
        e.Handled = true;
    }

    private void ValueBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => Refresh();

    private void Swatch_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SwatchItem item)
            Copy(item.Value, $"Copied {item.Value}");
    }

    private void CopyAll_Click(object sender, RoutedEventArgs e)
    {
        string text;
        if (IsShading)
        {
            var lines = _shades.Select(s => $"{s.Step}. {s.Label} (RYB {FormatShift(s.HueShift)}): {Format(s.Color.ToColor())}");
            text = $"Shading ramp — colour {Format(_color.ToColor())}, light {Format(_light.ToColor())}" +
                   Environment.NewLine + string.Join(Environment.NewLine, lines);
        }
        else
        {
            var lines = _palette.Select(p => $"{p.Role} ({p.Weight}%): {Format(p.Color.ToColor())}");
            text = $"{SelectedHarmony.Name} (RYB wheel)" + Environment.NewLine + string.Join(Environment.NewLine, lines);
        }
        Copy(text, IsShading ? "Copied ramp" : "Copied palette");
    }

    private void Copy(string text, string status)
    {
        try
        {
            Clipboard.SetText(text);
            ShowStatus(status);
        }
        catch (COMException)
        {
            ShowStatus("Clipboard busy, try again");
        }
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }
}
