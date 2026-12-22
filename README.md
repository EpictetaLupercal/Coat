[**Coat 2  Windows x64**]([https://github.com/EpictetaLupercal/Coat/releases](https://github.com/EpictetaLupercal/Coat/blob/main/Coat-2.0.0-Windows-x64.zip)) · Local package: `dist/Coat-2.0.0-Windows-x64.zip`

# Coat 2.0.0

<img src="docs/images/coat-logo.png" width="128" alt="Coat logo">

Coat is a 2D and 3D level editor by Epicteta Lupercal. Sketch a plan, build and texture convex brushes, and edit the same level from both views. Open and save Quake maps in Valve 220 format or keep a complete editable project in a `.coat` file.

![Coat showing a level plan, the drawing toolbar and the level inspector](docs/images/coat-interface.png)

Extract the Windows ZIP, keep its files together and run **Coat.exe**. The application requires the [.NET 8 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).

## Release highlights

Use **File → Save As** to choose a Coat project or a Valve 220 map. **Ctrl+S** updates the active file. Use **.coat** for editable 2D plans, groups, annotations, parametric arches, embedded images and project progress. A **.map** stores brush geometry, material references, UVs and supported entities and patches. **Export to .map** writes a separate copy and keeps the current project active.

## 3D keyboard controls

Choose **Preferences → Keyboard Shortcuts → Keyboard layout**. Automatic follows Windows. Use ZQSD on AZERTY or WASD on QWERTY. Hold Shift to move 50% faster, up to 4×. Ctrl+G groups the selection and Ctrl+Shift+G ungroups it in either view. Choose Custom to restore your own movement keys.

[English user guide](docs/README-English.md) · [Guide français](docs/Guide-Francais.md) · [Full release notes](docs/CHANGELOG-English.md)

To build the current source on Windows x64, install the .NET 8 SDK and run `./build.ps1`. Run `./test.ps1` for regression checks.
