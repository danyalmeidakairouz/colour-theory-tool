# Colour Theory

A Windows desktop colour picker for game designers, with a built-in guide to colour harmonies and light-aware shading, plus an MCP server so Claude Code can use it.

![Colour Harmony tab: hue ring, saturation/brightness square and a triadic palette](docs/screenshot.png)

![Shading tab: #FF00B1 under moonlight, with the ramp's arc drawn in the S/B square](docs/shading.png)

## Features

### Colour Harmony tab
- Hue ring with a saturation/brightness square, plus S and B sliders.
- 8 harmonies: Monochromatic, Analogous, Complementary, Split-Complementary, Triadic, Analogous-Complementary, Analogous-Triadic (6-Color) and Analogous-Triadic (9-Color Expanded).
- For each harmony: when to use it in game design, the best colour ratio, and a tip.
- A ratio bar and swatches for every colour in the harmony, with its role and recommended share of the screen.
- Harmony colours shown as dots on the wheel.
- **Painter's RYB wheel.** Harmonies and shading are measured on the red-yellow-blue wheel (see [Colour wheel](#colour-wheel)).

### Shading tab
- Pick a **surface colour** and a **light colour** by clicking the Colour / Light tiles, or use a light preset: Sun, Golden hour, Overcast, Moonlight, Torch / fire, Neon magenta, Toxic glow.
- Get a **9-step ramp** from darkest shadow to highlight:
  - **Step 5 (Base, lit):** your colour as it looks under this light. Dim lights darken and mute it, and lights whose hue is far from your colour's dull it further. A bright white light leaves it unchanged.
  - **Lit steps:** hue shifts toward the light, saturation drops, brightness rises.
  - **Shadow steps:** hue shifts toward the light's complement (ambient or sky light), saturation rises, brightness drops.
  - **Greys and whites:** these take on the light's tint in the lit steps and the ambient tint in the shadows.
- The ramp is drawn as an arc in the S/B square, and its hues as dots on the ring.

### Everywhere
- Values in **HEX** or **RGB**, switched with the radio buttons.
- Type a colour as `#1A8C9E`, `1A8C9E`, `#1AC` or `26, 140, 158`.
- Click a swatch to copy its value, or use **Copy all** for the whole palette or ramp.

## Requirements

- Windows 10 or 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build, or only the .NET 10 Desktop Runtime to run a framework-dependent build

## Project layout

```
ColorHarmonyPicker/        WPF app (builds ColourTheory.exe)
  ColorMath.cs             HSV <-> RGB, hex/RGB parsing and formatting
  Harmonies.cs             the 8 harmonies and their game-design guidance
  Shading.cs               light-aware 9-step shading model
  ColorWheel.cs            custom-drawn hue ring + S/B square
  ApiModel.cs              JSON shapes shared with the MCP server
  LocalApi.cs              localhost API used by the MCP server
  MainWindow.xaml(.cs)     UI
ColourTheory.Mcp/          MCP server for Claude Code (builds ColourTheory.Mcp.exe)
  ColourTools.cs           the MCP tools
  AppClient.cs             talks to the running app
```

The MCP server compiles the app's `ColorMath.cs`, `Harmonies.cs`, `Shading.cs` and `ApiModel.cs` directly, so both always produce the same colours.

## Build and run

```powershell
dotnet build ColorHarmonyPicker -c Release
dotnet build ColourTheory.Mcp -c Release

.\ColorHarmonyPicker\bin\Release\net10.0-windows\ColourTheory.exe
```

To make a self-contained build that runs without .NET installed:

```powershell
dotnet publish ColorHarmonyPicker -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist
dotnet publish ColourTheory.Mcp   -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist
```

## Using it from Claude Code (MCP)

Register the server once (user scope makes it available in every project):

```powershell
claude mcp add colour-theory -s user -- C:\path\to\ColourTheory.Mcp\bin\Release\net10.0-windows\ColourTheory.Mcp.exe
```

If `ColourTheory.exe` is not in the default build layout (for example, you copied both exes into one folder), tell the server where the app is:

```powershell
claude mcp add colour-theory -s user -e COLOUR_THEORY_EXE=C:\Tools\ColourTheory\ColourTheory.exe -- C:\Tools\ColourTheory\ColourTheory.Mcp.exe
```

Start a new Claude Code session, or run `/mcp` and reconnect, and check that `colour-theory` shows as connected. To skip the permission prompt on every call, add `"mcp__colour-theory"` to `permissions.allow` in `~/.claude/settings.json`.

### Tools

| Tool | Needs the app open? | What it does |
|---|---|---|
| `list_harmonies` | No | All harmonies with when to use them, best ratio and a tip |
| `generate_harmony` | No | Palette for a base colour and harmony, with roles and ratio percentages, on the painter's RYB wheel |
| `generate_shading` | No | 9-step ramp for a surface colour under a light (colour or preset name) |
| `list_light_presets` | No | The light presets and their colours |
| `app_open` | Starts it | Opens the app if it isn't running |
| `app_get_state` | Yes | What you currently have selected: colour, light, tab, palette and ramp |
| `app_update` | Yes | Sets colour, light, harmony, tab, edit target, or HEX/RGB display, live in the window |

### Example prompts

- "Give me a split-complementary palette for #3A7BD5 with ratios."
- "Make a shading ramp for #FF00B1 under moonlight."
- "Open Colour Theory and show me a triadic palette for #2ECC71."
- "Shade the colour I have selected under torchlight."
- "Give me a complementary palette for #C0392B on the painter's wheel."

## Local API

While running, the app listens on `http://localhost:47321`:

| Method | Path | Body | Returns |
|---|---|---|---|
| GET | `/health` | | `{ "app": "Colour Theory", "ok": true }` |
| GET | `/state` | | Current colour, light, tab, harmony palette and shading ramp |
| POST | `/update` | `{ "color"?, "light"?, "harmony"?, "tab"?, "editing"?, "format"? }` | The new state, or `{ "error" }` with status 400 |

An update is all-or-nothing: if any field is invalid, nothing changes.

**Security**
- The app only accepts requests addressed to `localhost`.
- Every request must send the header `X-Colour-Theory: 1`.
- Requests that carry an `Origin` header are refused, so web pages in a browser can't read or control the app.

To use a different port, set `COLOUR_THEORY_PORT` for both the app and the MCP server. If the port is busy (for example, a second copy is open), the window title says the Claude link is off.

```powershell
curl -H "X-Colour-Theory: 1" http://localhost:47321/state
curl -H "X-Colour-Theory: 1" -X POST -d "{\"color\":\"#FF00B1\",\"light\":\"Moonlight\",\"tab\":\"shading\"}" http://localhost:47321/update
```

## Colour wheel

The hue ring is the painter's red-yellow-blue (RYB) wheel, and every hue angle in the app is measured on it:

- **Primaries:** red, yellow, blue. **Complements:** red/green, blue/orange, yellow/purple.
- **Harmonies** rotate on this wheel, so a complementary palette for red gives green, not cyan.
- **Shading** pulls lit steps toward the light and shadows toward the light's RYB complement, so a yellow sun gives purple shadows and an orange torch gives blue ones. Ramp hue shifts are reported in RYB degrees.
- Only hue *angles* use RYB. Saturation and brightness are untouched, and every value you copy is still RGB/HEX.
- RYB is approximated with a piecewise-linear hue map. The RYB → RGB hue anchors are: red 0° → 0°, orange 60° → 30°, yellow 120° → 60°, green 180° → 120°, blue 240° → 240°, purple 300° → 280°. Other tools use slightly different maps.

## Notes

- **Hue convention:** the `H` value and the API's `hue` fields are RGB/HSB degrees (Photoshop's wheel), even though the ring is laid out as RYB.
- **Wheel layout:** red sits at 3 o'clock and hue increases counter-clockwise. Shading hue shifts are reported in RYB degrees, with positive meaning counter-clockwise.

## License

MIT. See [LICENSE](LICENSE).
