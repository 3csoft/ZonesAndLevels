# SRZones Indicator

## Overview

`SRZones` detects and renders support/resistance zones from multiple timeframes (`H4`, `H1`, `M15`) using pivot clustering and weighted scoring.

## Core logic

- Extract pivot highs/lows from historical bars
- Cluster nearby pivots with ATR + tick tolerance
- Score each zone by:
  - touch count
  - wick/rejection behavior
  - recency
  - timeframe multiplier
- Merge nearby zones and keep top-ranked zones

## Main features

- Per-timeframe enable/disable (`H4`, `H1`, `M15`)
- Configurable lookback per timeframe
- Configurable pivot settings (left/right bars)
- Zone width / merge / tolerance controls
- Minimum score filtering
- Built-in rectangle drawing + paint fallback mode

## Typical workflow

1. Add `SRZones` to chart.
2. Enable only timeframes you want to trade from.
3. Tune `Minimum score` and `Max zones per TF`.
4. Use zones as confluence areas for entries/exits.

## Notes

- Rendering can use built-in drawing API (`Use built-in rectangles`).
- If chart drawing API is unavailable, fallback painting can still display zones.
