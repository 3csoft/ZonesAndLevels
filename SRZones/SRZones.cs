using System;
using System.Collections.Generic;
using System.Drawing;
using TradingPlatform.BusinessLayer;

namespace SRZones
{
    public class SRZones : Indicator
    {
        [InputParameter("Enable H4", 0)]
        public bool EnableH4 = true;

        [InputParameter("Enable H1", 1)]
        public bool EnableH1 = true;

        [InputParameter("Enable M15", 2)]
        public bool EnableM15 = true;

        [InputParameter("H4 lookback (months)", 10, 1, 12, 1, 0)]
        public int H4LookbackMonths = 3;

        [InputParameter("H1 lookback (weeks)", 11, 1, 12, 1, 0)]
        public int H1LookbackWeeks = 3;

        [InputParameter("M15 lookback (days)", 12, 1, 14, 1, 0)]
        public int M15LookbackDays = 3;

        [InputParameter("Pivot left bars", 20, 1, 20, 1, 0)]
        public int PivotLeftBars = 3;

        [InputParameter("Pivot right bars", 21, 1, 20, 1, 0)]
        public int PivotRightBars = 3;

        [InputParameter("Minimum touches", 22, 2, 10, 1, 0)]
        public int MinTouches = 2;

        [InputParameter("Max zones per TF", 23, 1, 20, 1, 0)]
        public int MaxZonesPerTimeframe = 6;

        [InputParameter("Cluster tolerance (ticks)", 24, 2, 200, 1, 0)]
        public int ClusterToleranceTicks = 20;

        [InputParameter("Cluster ATR multiplier", 25, 0.0, 5.0, 0.1, 2)]
        public double ClusterAtrMultiplier = 0.25;

        [InputParameter("Minimum zone width (ticks)", 26, 2, 200, 1, 0)]
        public int MinZoneWidthTicks = 6;

        [InputParameter("Zone width std multiplier", 27, 0.1, 5.0, 0.1, 2)]
        public double ZoneWidthStdMultiplier = 1.5;

        [InputParameter("Zone width tolerance factor", 28, 0.0, 2.0, 0.05, 2)]
        public double ZoneWidthToleranceFactor = 0.35;

        [InputParameter("Merge distance (ticks)", 29, 1, 200, 1, 0)]
        public int MergeDistanceTicks = 12;

        [InputParameter("Minimum score", 30, 0.0, 200.0, 0.5, 1)]
        public double MinimumScore = 4.0;

        [InputParameter("Touch count weight", 32, 0.1, 20.0, 0.1, 1)]
        public double TouchCountWeight = 1.8;

        [InputParameter("Rejection weight", 33, 0.1, 20.0, 0.1, 1)]
        public double RejectionWeight = 1.0;

        [InputParameter("Recency weight", 34, 0.1, 20.0, 0.1, 1)]
        public double RecencyWeight = 1.5;

        [InputParameter("H4 score multiplier", 35, 0.5, 5.0, 0.1, 1)]
        public double H4ScoreMultiplier = 1.2;

        [InputParameter("H1 score multiplier", 36, 0.5, 5.0, 0.1, 1)]
        public double H1ScoreMultiplier = 1.0;

        [InputParameter("M15 score multiplier", 37, 0.5, 5.0, 0.1, 1)]
        public double M15ScoreMultiplier = 0.85;

        [InputParameter("Use built-in rectangles", 40)]
        public bool UseBuiltInRectangles = true;

        [InputParameter("Enable paint fallback", 41)]
        public bool EnablePaintFallback = true;

        [InputParameter("Only visible range on fallback", 42)]
        public bool FallbackOnlyVisible = true;

        [InputParameter("Rebuild throttle (seconds)", 43, 1, 120, 1, 0)]
        public int RebuildThrottleSeconds = 8;

        [InputParameter("H4 color", 50)]
        public Color H4Color = Color.FromArgb(45, 52, 152, 219);

        [InputParameter("H1 color", 51)]
        public Color H1Color = Color.FromArgb(45, 231, 126, 35);

        [InputParameter("M15 color", 52)]
        public Color M15Color = Color.FromArgb(40, 231, 76, 60);

        [InputParameter("Rectangle border width", 53, 1, 5, 1, 0)]
        public int BorderWidth = 1;

        [InputParameter("Fallback border opacity (%)", 54, 10, 100, 5, 0)]
        public int FallbackBorderOpacityPercent = 70;

        private HistoricalData h4History;
        private HistoricalData h1History;
        private HistoricalData m15History;

        private readonly Dictionary<SrTimeframe, List<SrZone>> activeZones = new Dictionary<SrTimeframe, List<SrZone>>();
        private readonly Dictionary<SrTimeframe, long> lastBarTicks = new Dictionary<SrTimeframe, long>();

        private SrRenderer renderer;
        private DateTime lastRebuildUtc = DateTime.MinValue;
        private bool needsRebuild = true;

        public SRZones()
            : base()
        {
            Name = "SRZones";
            Description = "Multi-timeframe SR zones for H4/H1/M15 with weighted clustering.";
            SeparateWindow = false;
        }

        protected override void OnInit()
        {
            DisposeHistories();

            this.renderer = new SrRenderer(this);
            this.activeZones.Clear();
            this.lastBarTicks.Clear();

            if (EnableH4)
                this.h4History = this.Symbol.GetHistory(Period.HOUR4, this.Symbol.HistoryType, DateTime.UtcNow.AddMonths(-Math.Max(1, H4LookbackMonths)));

            if (EnableH1)
                this.h1History = this.Symbol.GetHistory(Period.HOUR1, this.Symbol.HistoryType, DateTime.UtcNow.AddDays(-(Math.Max(1, H1LookbackWeeks) * 7)));

            if (EnableM15)
                this.m15History = this.Symbol.GetHistory(Period.MIN15, this.Symbol.HistoryType, DateTime.UtcNow.AddDays(-Math.Max(1, M15LookbackDays)));

            this.needsRebuild = true;
        }

        protected override void OnUpdate(UpdateArgs args)
        {
            if (!ShouldRebuild())
                return;

            var settings = BuildSettings();
            var barsByTf = new Dictionary<SrTimeframe, List<HistoryBarSnapshot>>();

            if (EnableH4)
                barsByTf[SrTimeframe.H4] = BuildBars(this.h4History);
            if (EnableH1)
                barsByTf[SrTimeframe.H1] = BuildBars(this.h1History);
            if (EnableM15)
                barsByTf[SrTimeframe.M15] = BuildBars(this.m15History);

            this.activeZones.Clear();

            foreach (var entry in barsByTf)
            {
                if (entry.Value.Count < settings.PivotLeftBars + settings.PivotRightBars + 3)
                    continue;

                var zones = SrDetector.BuildZones(entry.Key, entry.Value, settings, this.Symbol.TickSize);
                this.activeZones[entry.Key] = zones;
            }

            if (UseBuiltInRectangles)
                this.renderer.TryRenderRectangles(this.activeZones, BuildVisualConfig(), DateTime.UtcNow);
            else
                this.renderer.ClearManagedObjects();

            this.lastRebuildUtc = DateTime.UtcNow;
            this.needsRebuild = false;
        }

        public override void OnPaintChart(PaintChartEventArgs args)
        {
            if (!EnablePaintFallback)
                return;

            if (this.renderer == null)
                return;

            if (UseBuiltInRectangles && this.renderer.IsDrawingApiHealthy)
                return;

            this.renderer.RenderFallback(args, this.activeZones, BuildVisualConfig(), FallbackOnlyVisible, Math.Max(10, Math.Min(100, FallbackBorderOpacityPercent)));
        }

        public override void Dispose()
        {
            base.Dispose();
            DisposeHistories();
            this.renderer?.Dispose();
        }

        private bool ShouldRebuild()
        {
            var now = DateTime.UtcNow;
            var throttle = TimeSpan.FromSeconds(Math.Max(1, RebuildThrottleSeconds));

            if (this.needsRebuild || now - this.lastRebuildUtc >= throttle)
                return true;

            return HasAnyNewBar();
        }

        private bool HasAnyNewBar()
        {
            bool changed = false;
            changed |= HasNewBar(this.h4History, SrTimeframe.H4);
            changed |= HasNewBar(this.h1History, SrTimeframe.H1);
            changed |= HasNewBar(this.m15History, SrTimeframe.M15);

            if (changed)
                this.needsRebuild = true;

            return changed;
        }

        private bool HasNewBar(HistoricalData history, SrTimeframe timeframe)
        {
            if (history == null || history.Count == 0)
                return false;

            var latestTicks = history[0].TimeLeft.Ticks;
            if (!this.lastBarTicks.TryGetValue(timeframe, out var previous))
            {
                this.lastBarTicks[timeframe] = latestTicks;
                return true;
            }

            if (latestTicks != previous)
            {
                this.lastBarTicks[timeframe] = latestTicks;
                return true;
            }

            return false;
        }

        private List<HistoryBarSnapshot> BuildBars(HistoricalData history)
        {
            var result = new List<HistoryBarSnapshot>();
            if (history == null || history.Count == 0)
                return result;

            for (int i = 0; i < history.Count; i++)
            {
                var item = history[i, SeekOriginHistory.Begin];
                if (item == null)
                    continue;

                result.Add(new HistoryBarSnapshot(
                    item.TimeLeft,
                    item[PriceType.Open],
                    item[PriceType.High],
                    item[PriceType.Low],
                    item[PriceType.Close]));
            }

            return result;
        }

        private SrComputationSettings BuildSettings()
        {
            return new SrComputationSettings
            {
                PivotLeftBars = Math.Max(1, PivotLeftBars),
                PivotRightBars = Math.Max(1, PivotRightBars),
                MinTouches = Math.Max(2, MinTouches),
                MaxZonesPerTimeframe = Math.Max(1, MaxZonesPerTimeframe),
                ClusterToleranceTicks = Math.Max(1, ClusterToleranceTicks),
                ClusterAtrMultiplier = Math.Max(0.0, ClusterAtrMultiplier),
                MinZoneWidthTicks = Math.Max(1, MinZoneWidthTicks),
                ZoneWidthStdMultiplier = Math.Max(0.1, ZoneWidthStdMultiplier),
                ZoneWidthToleranceFactor = Math.Max(0.0, ZoneWidthToleranceFactor),
                MergeDistanceTicks = Math.Max(1, MergeDistanceTicks),
                MinimumScore = Math.Max(0.0, MinimumScore),
                TouchCountWeight = Math.Max(0.01, TouchCountWeight),
                RejectionWeight = Math.Max(0.01, RejectionWeight),
                RecencyWeight = Math.Max(0.01, RecencyWeight),
                H4ScoreMultiplier = Math.Max(0.1, H4ScoreMultiplier),
                H1ScoreMultiplier = Math.Max(0.1, H1ScoreMultiplier),
                M15ScoreMultiplier = Math.Max(0.1, M15ScoreMultiplier)
            };
        }

        private SrVisualConfig BuildVisualConfig()
        {
            return new SrVisualConfig
            {
                H4Color = H4Color,
                H1Color = H1Color,
                M15Color = M15Color,
                BorderWidth = Math.Max(1, BorderWidth)
            };
        }

        private void DisposeHistories()
        {
            this.h4History?.Dispose();
            this.h1History?.Dispose();
            this.m15History?.Dispose();

            this.h4History = null;
            this.h1History = null;
            this.m15History = null;
        }
    }
}
