# BOLevels Indicator

## Overview

`BOLevels` marks swing breakout / breakdown levels and tracks their validity over time.

A breakout level becomes active only after close-through confirmation and remains valid until close-back invalidation.

## Current behavior

- Swing detection by configurable `Swing left bars` / `Swing right bars`
- Long breakout: close above last confirmed swing high
- Short breakdown: close below last confirmed swing low

For each breakout event, two independent lines can be tracked:

1. `SwingWick` level:
   - breakout reference on swing extreme (high/low)
2. `BreakoutClose` level (optional):
   - directional swing body edge
   - bullish: `max(swing.Open, swing.Close)`
   - bearish: `min(swing.Open, swing.Close)`

Both levels:

- start from the swing candle time
- can be invalidated independently
- can remain visible after invalidation if enabled

## Key parameters

- `Lookback bars`
- `Max active levels`
- `Swing left bars`
- `Swing right bars`
- `Draw breakout close level`
- `Draw invalidated levels`
- `Enable debug labels`

## Validity rules

- Bullish level invalidates when a later candle closes below the level
- Bearish level invalidates when a later candle closes above the level

If `Draw invalidated levels = true`, line end time is fixed at the invalidating candle.

## Debug mode

Enable `Enable debug labels` to print per-level diagnostics directly on chart:

- direction + level type
- level value
- swing candle time/close
- breakout candle time/close

This helps verify if a level is built from the expected swing and breakout bars.
