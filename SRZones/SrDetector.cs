using System;
using System.Collections.Generic;
using System.Linq;

namespace SRZones
{
    public static class SrDetector
    {
        private sealed class PivotCluster
        {
            public readonly List<PivotPoint> Pivots = new List<PivotPoint>();
            public double Center;
        }

        public static List<SrZone> BuildZones(
            SrTimeframe timeframe,
            IReadOnlyList<HistoryBarSnapshot> bars,
            SrComputationSettings settings,
            double tickSize)
        {
            if (bars == null || bars.Count == 0)
                return new List<SrZone>();

            var pivots = ExtractPivots(bars, settings.PivotLeftBars, settings.PivotRightBars, tickSize);
            if (pivots.Count == 0)
                return new List<SrZone>();

            var atr = ComputeAverageTrueRange(bars, 14);
            var tolerance = Math.Max(settings.ClusterToleranceTicks * tickSize, atr * settings.ClusterAtrMultiplier);
            var clusters = ClusterPivots(pivots, tolerance);

            var zones = new List<SrZone>();
            foreach (var cluster in clusters)
            {
                var zone = BuildZone(cluster, timeframe, tickSize, tolerance, settings, bars[bars.Count - 1].Time);
                if (zone.TouchCount < settings.MinTouches)
                    continue;
                if (zone.Score < settings.MinimumScore)
                    continue;

                zones.Add(zone);
            }

            var merged = MergeNearbyZones(zones, settings.MergeDistanceTicks * tickSize);
            return merged
                .OrderByDescending(z => z.Score)
                .ThenByDescending(z => z.LastTouchTime)
                .Take(settings.MaxZonesPerTimeframe)
                .OrderBy(z => z.CenterPrice)
                .ToList();
        }

        private static List<PivotPoint> ExtractPivots(
            IReadOnlyList<HistoryBarSnapshot> bars,
            int leftBars,
            int rightBars,
            double tickSize)
        {
            var pivots = new List<PivotPoint>();
            var minBody = Math.Max(tickSize, 0.0000001);

            for (int i = leftBars; i < bars.Count - rightBars; i++)
            {
                var bar = bars[i];
                bool isHighPivot = true;
                bool isLowPivot = true;

                for (int j = i - leftBars; j <= i + rightBars; j++)
                {
                    if (j == i)
                        continue;

                    if (bars[j].High >= bar.High)
                        isHighPivot = false;
                    if (bars[j].Low <= bar.Low)
                        isLowPivot = false;

                    if (!isHighPivot && !isLowPivot)
                        break;
                }

                if (!isHighPivot && !isLowPivot)
                    continue;

                var body = Math.Max(Math.Abs(bar.Close - bar.Open), minBody);
                var upperWick = Math.Max(0.0, bar.High - Math.Max(bar.Open, bar.Close));
                var lowerWick = Math.Max(0.0, Math.Min(bar.Open, bar.Close) - bar.Low);

                if (isHighPivot)
                {
                    var reversalMagnitude = 0.0;
                    if (i + 1 < bars.Count)
                        reversalMagnitude = Math.Max(0.0, bar.High - bars[i + 1].Close) / minBody;

                    pivots.Add(new PivotPoint
                    {
                        Time = bar.Time,
                        Price = bar.High,
                        IsHigh = true,
                        WickBodyRatio = upperWick / body,
                        ReversalMagnitude = reversalMagnitude
                    });
                }

                if (isLowPivot)
                {
                    var reversalMagnitude = 0.0;
                    if (i + 1 < bars.Count)
                        reversalMagnitude = Math.Max(0.0, bars[i + 1].Close - bar.Low) / minBody;

                    pivots.Add(new PivotPoint
                    {
                        Time = bar.Time,
                        Price = bar.Low,
                        IsHigh = false,
                        WickBodyRatio = lowerWick / body,
                        ReversalMagnitude = reversalMagnitude
                    });
                }
            }

            return pivots;
        }

        private static double ComputeAverageTrueRange(IReadOnlyList<HistoryBarSnapshot> bars, int period)
        {
            if (bars.Count < 2)
                return 0.0;

            int start = Math.Max(1, bars.Count - Math.Max(2, period));
            var sum = 0.0;
            var count = 0;

            for (int i = start; i < bars.Count; i++)
            {
                var current = bars[i];
                var prev = bars[i - 1];
                var tr = Math.Max(current.High - current.Low, Math.Max(Math.Abs(current.High - prev.Close), Math.Abs(current.Low - prev.Close)));
                sum += tr;
                count++;
            }

            return count == 0 ? 0.0 : sum / count;
        }

        private static List<PivotCluster> ClusterPivots(IReadOnlyList<PivotPoint> pivots, double tolerance)
        {
            var clusters = new List<PivotCluster>();
            var ordered = pivots.OrderBy(p => p.Price).ToList();

            foreach (var pivot in ordered)
            {
                PivotCluster target = null;
                var minDistance = double.MaxValue;

                foreach (var cluster in clusters)
                {
                    var distance = Math.Abs(cluster.Center - pivot.Price);
                    if (distance <= tolerance && distance < minDistance)
                    {
                        minDistance = distance;
                        target = cluster;
                    }
                }

                if (target == null)
                {
                    target = new PivotCluster();
                    clusters.Add(target);
                }

                target.Pivots.Add(pivot);
                target.Center = target.Pivots.Average(x => x.Price);
            }

            return clusters;
        }

        private static SrZone BuildZone(
            PivotCluster cluster,
            SrTimeframe timeframe,
            double tickSize,
            double tolerance,
            SrComputationSettings settings,
            DateTime latestBarTime)
        {
            var prices = cluster.Pivots.Select(p => p.Price).ToList();
            var center = prices.Average();
            var std = StdDev(prices);

            var highCount = cluster.Pivots.Count(p => p.IsHigh);
            var lowCount = cluster.Pivots.Count - highCount;
            var touchCount = cluster.Pivots.Count;
            var wickScore = cluster.Pivots.Average(p => p.WickBodyRatio + (0.35 * p.ReversalMagnitude));

            var lastTouch = cluster.Pivots.Max(p => p.Time);
            var firstTouch = cluster.Pivots.Min(p => p.Time);
            var daysSinceTouch = Math.Max(0.0, (latestBarTime - lastTouch).TotalDays);
            var recencyScore = 1.0 / (1.0 + (daysSinceTouch / 7.0));

            var timeframeMultiplier = settings.GetTimeframeScoreMultiplier(timeframe);
            var rawScore =
                (settings.TouchCountWeight * touchCount) +
                (settings.RejectionWeight * wickScore) +
                (settings.RecencyWeight * recencyScore);
            var score = rawScore * timeframeMultiplier;

            var halfWidth = Math.Max(
                settings.MinZoneWidthTicks * tickSize,
                (std * settings.ZoneWidthStdMultiplier) + (tolerance * settings.ZoneWidthToleranceFactor));
            var lower = center - halfWidth;
            var upper = center + halfWidth;

            return new SrZone
            {
                Id = BuildZoneId(timeframe, center, touchCount, firstTouch),
                Timeframe = timeframe,
                LowerPrice = lower,
                UpperPrice = upper,
                CenterPrice = center,
                TouchCount = touchCount,
                HighPivotCount = highCount,
                LowPivotCount = lowCount,
                Score = score,
                FirstTouchTime = firstTouch,
                LastTouchTime = lastTouch
            };
        }

        private static List<SrZone> MergeNearbyZones(List<SrZone> zones, double maxDistance)
        {
            if (zones.Count <= 1)
                return zones;

            var ordered = zones.OrderBy(z => z.CenterPrice).ToList();
            var merged = new List<SrZone>();
            var current = CloneZone(ordered[0]);

            for (int i = 1; i < ordered.Count; i++)
            {
                var next = ordered[i];
                if (Math.Abs(next.CenterPrice - current.CenterPrice) <= maxDistance)
                {
                    var totalTouches = current.TouchCount + next.TouchCount;
                    var weightedCenter = ((current.CenterPrice * current.TouchCount) + (next.CenterPrice * next.TouchCount)) / Math.Max(1, totalTouches);
                    current.CenterPrice = weightedCenter;
                    current.LowerPrice = Math.Min(current.LowerPrice, next.LowerPrice);
                    current.UpperPrice = Math.Max(current.UpperPrice, next.UpperPrice);
                    current.TouchCount = totalTouches;
                    current.HighPivotCount += next.HighPivotCount;
                    current.LowPivotCount += next.LowPivotCount;
                    current.Score = Math.Max(current.Score, next.Score) + (Math.Min(current.Score, next.Score) * 0.25);
                    current.LastTouchTime = current.LastTouchTime > next.LastTouchTime ? current.LastTouchTime : next.LastTouchTime;
                    current.FirstTouchTime = current.FirstTouchTime < next.FirstTouchTime ? current.FirstTouchTime : next.FirstTouchTime;
                    current.Id = BuildZoneId(current.Timeframe, current.CenterPrice, current.TouchCount, current.FirstTouchTime);
                }
                else
                {
                    merged.Add(current);
                    current = CloneZone(next);
                }
            }

            merged.Add(current);
            return merged;
        }

        private static SrZone CloneZone(SrZone source)
        {
            return new SrZone
            {
                Id = source.Id,
                Timeframe = source.Timeframe,
                LowerPrice = source.LowerPrice,
                UpperPrice = source.UpperPrice,
                CenterPrice = source.CenterPrice,
                TouchCount = source.TouchCount,
                HighPivotCount = source.HighPivotCount,
                LowPivotCount = source.LowPivotCount,
                Score = source.Score,
                FirstTouchTime = source.FirstTouchTime,
                LastTouchTime = source.LastTouchTime
            };
        }

        private static double StdDev(IReadOnlyList<double> values)
        {
            if (values.Count <= 1)
                return 0.0;

            var avg = values.Average();
            var variance = values.Select(v => (v - avg) * (v - avg)).Average();
            return Math.Sqrt(variance);
        }

        private static string BuildZoneId(SrTimeframe timeframe, double center, int touches, DateTime firstTouch)
        {
            var priceKey = Math.Round(center, 3).ToString("F3").Replace('.', '_');
            return $"SRZ_{timeframe}_{priceKey}_{touches}_{firstTouch:yyyyMMddHHmm}";
        }
    }
}
