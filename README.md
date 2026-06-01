# ZonesAndLevels (Quantower Indicators)

This repository contains two custom Quantower indicators in one project:

- `SRZones` — multi-timeframe support/resistance zone detection and rendering
- `BOLevels` — swing breakout / breakdown levels with separate wick and body lines

Both indicators are compiled into a single DLL:

- `dist/SRZones.dll`

## Quick install

1. Build the project or use the prebuilt DLL from `dist/`.
2. Copy `SRZones.dll` into your Quantower indicators script folder.
3. Restart Quantower (or reload scripts), then add indicators from the chart.

## Project structure

- `SRZones/SRZones.cs` — main `SRZones` indicator
- `SRZones/SrDetector.cs` / `SRZones/SrRenderer.cs` / `SRZones/SrModels.cs`
- `SRZones/BOLevels.cs` — main `BOLevels` indicator
- `SRZones/BoDetector.cs` / `SRZones/BoRenderer.cs` / `SRZones/BoModels.cs`
- `dist/` — release-ready DLL output for GitHub versioning

## Indicator docs

- [`README_SRZones.md`](README_SRZones.md)
- [`README_BOLevels.md`](README_BOLevels.md)
