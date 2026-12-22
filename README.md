[**Download for Windows x64**](https://github.com/EpictetaLupercal/Coat/raw/refs/heads/main/Coat-2.0.0-Windows-x64.zip) · [User guide](docs/README-English.md) · [Guide français](docs/Guide-Francais.md)

# Coat 2.0

Coat is a 2D and 3D level editor for Windows by **Epicteta Lupercal**. Sketch a floor plan on a grid, turn filled areas into floors and walls, then refine the geometry and textures in 3D. Work side by side or put each view on its own monitor.

![Coat’s 2D workspace with a floor plan, drawing tools and level inspector](docs/images/coat-interface.png)

## Get started

1. Install the [.NET 8 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
2. Extract the Windows ZIP and run **Coat.exe**.
3. Open a `.map` or `.coat` file, or start a new level. Move in 3D with **WASD** or **ZQSD** and hold **Shift** to move faster.

## Save your work

Use **File → Save As** to choose a format. **Ctrl+S** updates the active file.

- **`.coat`** keeps the complete project, including editable plans, groups, annotations and parametric arches.
- **`.map`** saves brushes, materials, UVs and supported entities and patches in Valve 220 format.

To keep editing your Coat project while testing a map in another tool, use **File → Export to .map**.

## Build from source

Install the [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) and run `./build.ps1` in PowerShell from the project folder. Launch `app/Coat.exe`.

[Lua plugins](docs/LUA-PLUGINS.md) · [Release notes](docs/CHANGELOG-English.md)
