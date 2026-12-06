COLOUR THEORY
=============

A colour picker for game design: colour harmonies with ratios and guidance,
plus light-aware shading ramps. Works on its own, and plugs into Claude Code.

Windows 10/11 only. Nothing else to install.


1. PUT THE FOLDER SOMEWHERE PERMANENT
--------------------------------------
Copy this whole folder somewhere it can stay, for example:

    C:\Tools\ColourTheory

Keep both .exe files together in the same folder.

Double-click ColourTheory.exe to use the app on its own.
(If Windows SmartScreen warns about an unknown app: click "More info", then "Run anyway".)


2. CONNECT IT TO CLAUDE CODE
-----------------------------
Open a terminal and run this once (change the path if you put the folder elsewhere):

    claude mcp add colour-theory -s user -- C:\Tools\ColourTheory\ColourTheory.Mcp.exe

Then start a new Claude Code session and type /mcp.
"colour-theory" should show as connected.

Optional: to stop Claude Code asking permission every time it uses the tools,
add "mcp__colour-theory" to "permissions" -> "allow" in %USERPROFILE%\.claude\settings.json:

    {
      "permissions": {
        "allow": ["mcp__colour-theory"]
      }
    }


3. TRY IT
---------
Ask Claude Code things like:

    List the colour harmonies you know.
    Give me a split-complementary palette for #3A7BD5 with ratios.
    Make a shading ramp for #FF00B1 under moonlight.
    Open Colour Theory and show me a triadic palette for #2ECC71.
    Shade the colour I have selected under torchlight.

The palette and shading tools work without the app open.
"Open Colour Theory..." starts the app and changes it live in front of you,
and Claude can read whatever colour you've picked in the app.


TROUBLESHOOTING
---------------
- Claude says the app isn't reachable: ask it to open Colour Theory, or start ColourTheory.exe yourself.
- The window title says "Claude link off": another copy of the app is already open. Close the extra one.
- To disconnect from Claude Code:  claude mcp remove colour-theory -s user
