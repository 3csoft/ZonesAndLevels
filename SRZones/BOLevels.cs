using System;
using System.Collections.Generic;
using System.Drawing;
using TradingPlatform.BusinessLayer;

namespace SRZones
{
    public class BOLevels : Indicator
    {
        [InputParameter("Lookback bars", 0, 50, 10000, 10, 0)]
        public int LookbackBars = 1000;

        [InputParameter("Max active levels", 1, 1, 500, 1, 0)]
        public int MaxActiveLevels = 100;

        [InputParameter("Swing left bars", 2, 1, 20, 1, 0)]
        public int SwingLeftBars = 3;

        [InputParameter("Swing right bars", 3, 1, 20, 1, 0)]
        public int SwingRightBars = 3;

        [InputParameter("Draw invalidated levels", 4)]
        public bool DrawInvalidatedLevels = true;

        [InputParameter("Draw breakout close level", 5)]
        public bool DrawBreakoutCloseLevel = true;

        [InputParameter("Rebuild throttle (seconds)", 6, 1, 120, 1, 0)]
        public int RebuildThrottleSeconds = 3;

        [InputParameter("Fallback source timeframe", 7)]
        public Period SourcePeriod = Period.MIN15;

        [InputParameter("Use built-in lines", 8)]
        public bool UseBuiltInLines = true;

        [InputParameter("Enable paint fallback", 9)]
        public bool EnablePaintFallback = true;

        [InputParameter("Only visible range on fallback", 10)]
        public bool FallbackOnlyVisible = true;

        [InputParameter("Enable debug labels", 11)]
        public bool EnableDebugLabels = false;

        [InputParameter("Bullish color", 20)]
        public Color BullishColor = Color.FromArgb(220, 35, 166, 97);

        [InputParameter("Bearish color", 21)]
        public Color BearishColor = Color.FromArgb(220, 231, 76, 60);

        [InputParameter("Line width", 22, 1, 5, 1, 0)]
        public int LineWidth = 1;

        private HistoricalData currentHistory;
        private BoRenderer renderer;
        private readonly List<BoLevel> activeLevels = new List<BoLevel>();

        private DateTime lastRebuildUtc = DateTime.MinValue;
        private bool needsRebuild = true;
        private long lastBarTicks;
        private bool hasLastBarTicks;

        public BOLevels()
            : base()
        {
            Name = "BOLevels";
            Description = "Swing breakout levels that stay valid until close-back invalidation.";
            SeparateWindow = false;
        }

        protected override void OnInit()
        {
            DisposeHistory();
            this.renderer = new BoRenderer(this);
            this.activeLevels.Clear();

            var fromTime = DateTime.UtcNow.AddDays(-90);
            var sourcePeriod = ResolveSourcePeriod();
            this.currentHistory = this.Symbol.GetHistory(sourcePeriod, this.Symbol.HistoryType, fromTime);
            this.needsRebuild = true;
            this.hasLastBarTicks = false;
        }

        protected override void OnUpdate(UpdateArgs args)
        {
            if (!ShouldRebuild())
                return;

            var bars = BuildBars(this.currentHistory);
            var settings = BuildSettings();
            var levels = BoDetector.BuildLevels(bars, settings, this.Symbol.TickSize);

            this.activeLevels.Clear();
            this.activeLevels.AddRange(levels);

            if (UseBuiltInLines)
                this.renderer.TryRenderLines(this.activeLevels, BuildVisualConfig(), DateTime.UtcNow);
            else
                this.renderer.ClearManagedObjects();

            this.lastRebuildUtc = DateTime.UtcNow;
            this.needsRebuild = false;
        }

        public override void OnPaintChart(PaintChartEventArgs args)
        {
            if (this.renderer == null)
                return;

            if (EnableDebugLabels)
                this.renderer.RenderDebugLabels(args, this.activeLevels, BuildVisualConfig(), FallbackOnlyVisible);

            if (!EnablePaintFallback)
                return;
            if (UseBuiltInLines && this.renderer.IsDrawingApiHealthy)
                return;

            this.renderer.RenderFallback(args, this.activeLevels, BuildVisualConfig(), FallbackOnlyVisible);
        }

        public override void Dispose()
        {
            base.Dispose();
            DisposeHistory();
            this.renderer?.Dispose();
        }

        private bool ShouldRebuild()
        {
            var now = DateTime.UtcNow;
            var throttle = TimeSpan.FromSeconds(Math.Max(1, RebuildThrottleSeconds));

            if (this.needsRebuild || now - this.lastRebuildUtc >= throttle)
                return true;

            if (this.currentHistory == null || this.currentHistory.Count == 0)
                return false;

            var latestTicks = this.currentHistory[0].TimeLeft.Ticks;
            if (!this.hasLastBarTicks)
            {
                this.lastBarTicks = latestTicks;
                this.hasLastBarTicks = true;
                this.needsRebuild = true;
                return true;
            }

            if (latestTicks != this.lastBarTicks)
            {
                this.lastBarTicks = latestTicks;
                this.needsRebuild = true;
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

        private BoComputationSettings BuildSettings()
        {
            return new BoComputationSettings
            {
                LookbackBars = Math.Max(50, LookbackBars),
                MaxActiveLevels = Math.Max(1, MaxActiveLevels),
                SwingLeftBars = Math.Max(1, SwingLeftBars),
                SwingRightBars = Math.Max(1, SwingRightBars),
                DrawInvalidatedLevels = DrawInvalidatedLevels,
                DrawBreakoutCloseLevel = DrawBreakoutCloseLevel
            };
        }

        private BoVisualConfig BuildVisualConfig()
        {
            return new BoVisualConfig
            {
                BullishColor = BullishColor,
                BearishColor = BearishColor,
                LineWidth = Math.Max(1, LineWidth)
            };
        }

        private void DisposeHistory()
        {
            this.currentHistory?.Dispose();
            this.currentHistory = null;
        }

        private Period ResolveSourcePeriod()
        {
            var chart = this.CurrentChart;
            if (chart != null)
            {
                var chartType = chart.GetType();
                var directProps = new[] { "TFConfig", "Period", "TimeFrame", "Timeframe" };
                foreach (var propName in directProps)
                {
                    var prop = chartType.GetProperty(propName);
                    if (prop == null)
                        continue;

                    var value = prop.GetValue(chart);
                    if (value is Period periodValue)
                        return periodValue;

                    if (value != null)
                    {
                        var nestedPeriodProp = value.GetType().GetProperty("Period");
                        if (nestedPeriodProp?.GetValue(value) is Period nestedPeriod)
                            return nestedPeriod;
                    }
                }
            }

            return SourcePeriod;
        }
    }
}
