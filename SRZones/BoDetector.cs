using System;
using System.Collections.Generic;
using System.Linq;

namespace SRZones
{
    public static class BoDetector
    {
        private sealed class SwingPoint
        {
            public int Index { get; set; }
            public double Price { get; set; }
            public bool IsHigh { get; set; }
        }

        public static List<BoLevel> BuildLevels(
            IReadOnlyList<HistoryBarSnapshot> bars,
            BoComputationSettings settings,
            double tickSize)
        {
            if (bars == null || bars.Count < 2)
                return new List<BoLevel>();

            var orderedBars = bars.OrderBy(x => x.Time).ToList();
            int safeLookback = Math.Max(50, settings.LookbackBars);
            int startIndex = Math.Max(1, orderedBars.Count - safeLookback);
            var allLevels = new List<BoLevel>();
            var swings = ExtractSwings(orderedBars, settings.SwingLeftBars, settings.SwingRightBars);

            for (int i = startIndex; i < orderedBars.Count; i++)
            {
                var current = orderedBars[i];
                var previous = orderedBars[i - 1];

                var lastSwingHigh = GetLastConfirmedSwing(swings, i, true, settings.SwingRightBars);
                if (lastSwingHigh != null && previous.Close <= lastSwingHigh.Price && current.Close > lastSwingHigh.Price)
                    AddBreakoutLevels(
                        allLevels,
                        current,
                        orderedBars[lastSwingHigh.Index],
                        BoDirection.Bullish,
                        lastSwingHigh.Price,
                        settings,
                        tickSize);

                var lastSwingLow = GetLastConfirmedSwing(swings, i, false, settings.SwingRightBars);
                if (lastSwingLow != null && previous.Close >= lastSwingLow.Price && current.Close < lastSwingLow.Price)
                    AddBreakoutLevels(
                        allLevels,
                        current,
                        orderedBars[lastSwingLow.Index],
                        BoDirection.Bearish,
                        lastSwingLow.Price,
                        settings,
                        tickSize);

                InvalidateByCloseBack(allLevels, current);
            }

            IEnumerable<BoLevel> filtered = settings.DrawInvalidatedLevels
                ? allLevels
                : allLevels.Where(x => x.IsActive);

            return filtered
                .OrderByDescending(x => x.SourceBarTime)
                .Take(Math.Max(1, settings.MaxActiveLevels))
                .OrderBy(x => x.StartTime)
                .ThenBy(x => x.Price)
                .ToList();
        }

        private static List<SwingPoint> ExtractSwings(
            IReadOnlyList<HistoryBarSnapshot> bars,
            int leftBars,
            int rightBars)
        {
            var swings = new List<SwingPoint>();
            int left = Math.Max(1, leftBars);
            int right = Math.Max(1, rightBars);

            for (int i = left; i < bars.Count - right; i++)
            {
                var current = bars[i];
                bool isSwingHigh = true;
                bool isSwingLow = true;

                for (int j = i - left; j <= i + right; j++)
                {
                    if (j == i)
                        continue;

                    if (bars[j].High >= current.High)
                        isSwingHigh = false;
                    if (bars[j].Low <= current.Low)
                        isSwingLow = false;

                    if (!isSwingHigh && !isSwingLow)
                        break;
                }

                if (isSwingHigh)
                {
                    swings.Add(new SwingPoint
                    {
                        Index = i,
                        Price = current.High,
                        IsHigh = true
                    });
                }

                if (isSwingLow)
                {
                    swings.Add(new SwingPoint
                    {
                        Index = i,
                        Price = current.Low,
                        IsHigh = false
                    });
                }
            }

            return swings;
        }

        private static SwingPoint GetLastConfirmedSwing(
            IReadOnlyList<SwingPoint> swings,
            int currentBarIndex,
            bool isHigh,
            int rightBars)
        {
            int minConfirmedIndex = currentBarIndex - Math.Max(1, rightBars);
            for (int i = swings.Count - 1; i >= 0; i--)
            {
                var swing = swings[i];
                if (swing.IsHigh != isHigh)
                    continue;
                if (swing.Index > minConfirmedIndex)
                    continue;
                return swing;
            }

            return null;
        }

        private static void AddBreakoutLevels(
            List<BoLevel> levels,
            HistoryBarSnapshot breakoutBar,
            HistoryBarSnapshot swingBar,
            BoDirection direction,
            double swingPrice,
            BoComputationSettings settings,
            double tickSize)
        {
            AddLevel(levels, direction, BoLevelType.SwingWick, swingPrice, breakoutBar, swingBar, tickSize);

            if (settings.DrawBreakoutCloseLevel)
            {
                var bodyBreakPrice = direction == BoDirection.Bullish
                    ? Math.Max(swingBar.Open, swingBar.Close)
                    : Math.Min(swingBar.Open, swingBar.Close);

                AddLevel(levels, direction, BoLevelType.BreakoutClose, bodyBreakPrice, breakoutBar, swingBar, tickSize);
            }
        }

        private static void AddLevel(
            List<BoLevel> levels,
            BoDirection direction,
            BoLevelType type,
            double price,
            HistoryBarSnapshot breakoutBar,
            HistoryBarSnapshot swingBar,
            double tickSize)
        {
            double duplicateTolerance = Math.Max(tickSize * 0.1, 0.00000001);
            if (levels.Any(x =>
                x.IsActive &&
                x.Direction == direction &&
                x.LevelType == type &&
                Math.Abs(x.Price - price) <= duplicateTolerance))
            {
                return;
            }

            levels.Add(new BoLevel
            {
                Id = BuildLevelId(direction, type, price, breakoutBar.Time),
                Direction = direction,
                LevelType = type,
                Price = price,
                SwingBarTime = swingBar.Time,
                SourceBarTime = breakoutBar.Time,
                StartTime = swingBar.Time,
                BrokenTime = null,
                DebugText = BuildDebugText(direction, type, price, swingBar, breakoutBar)
            });
        }

        private static void InvalidateByCloseBack(List<BoLevel> levels, HistoryBarSnapshot bar)
        {
            if (levels.Count == 0)
                return;

            for (int i = 0; i < levels.Count; i++)
            {
                var level = levels[i];
                if (!level.IsActive)
                    continue;
                if (bar.Time <= level.StartTime)
                    continue;

                bool invalidated =
                    (level.Direction == BoDirection.Bullish && bar.Close < level.Price) ||
                    (level.Direction == BoDirection.Bearish && bar.Close > level.Price);

                if (invalidated)
                    level.BrokenTime = bar.Time;
            }
        }

        private static string BuildLevelId(BoDirection direction, BoLevelType type, double price, DateTime time)
        {
            var directionKey = direction == BoDirection.Bullish ? "BULL" : "BEAR";
            var typeKey = type.ToString().ToUpperInvariant();
            var priceKey = Math.Round(price, 6).ToString("F6").Replace('.', '_');
            return $"BOL_{directionKey}_{typeKey}_{priceKey}_{time:yyyyMMddHHmmss}";
        }

        private static string BuildDebugText(
            BoDirection direction,
            BoLevelType type,
            double levelPrice,
            HistoryBarSnapshot swingBar,
            HistoryBarSnapshot breakoutBar)
        {
            var dir = direction == BoDirection.Bullish ? "BULL" : "BEAR";
            return $"{dir} {type} | L:{levelPrice:F2} | S:{swingBar.Time:MM-dd HH:mm} C:{swingBar.Close:F2} | B:{breakoutBar.Time:MM-dd HH:mm} C:{breakoutBar.Close:F2}";
        }
    }
}
