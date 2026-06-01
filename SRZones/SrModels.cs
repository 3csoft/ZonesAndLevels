using System;
using System.Drawing;

namespace SRZones
{
    public enum SrTimeframe
    {
        H4,
        H1,
        M15
    }

    public sealed class SrComputationSettings
    {
        public int PivotLeftBars { get; set; }
        public int PivotRightBars { get; set; }
        public int MinTouches { get; set; }
        public int MaxZonesPerTimeframe { get; set; }
        public int ClusterToleranceTicks { get; set; }
        public double ClusterAtrMultiplier { get; set; }
        public int MinZoneWidthTicks { get; set; }
        public double ZoneWidthStdMultiplier { get; set; }
        public double ZoneWidthToleranceFactor { get; set; }
        public int MergeDistanceTicks { get; set; }
        public double MinimumScore { get; set; }
        public double TouchCountWeight { get; set; }
        public double RejectionWeight { get; set; }
        public double RecencyWeight { get; set; }
        public double H4ScoreMultiplier { get; set; }
        public double H1ScoreMultiplier { get; set; }
        public double M15ScoreMultiplier { get; set; }

        public double GetTimeframeScoreMultiplier(SrTimeframe tf)
        {
            switch (tf)
            {
                case SrTimeframe.H4:
                    return H4ScoreMultiplier;
                case SrTimeframe.H1:
                    return H1ScoreMultiplier;
                default:
                    return M15ScoreMultiplier;
            }
        }
    }

    public sealed class SrVisualConfig
    {
        public Color H4Color { get; set; }
        public Color H1Color { get; set; }
        public Color M15Color { get; set; }
        public int BorderWidth { get; set; }

        public Color ColorFor(SrTimeframe tf)
        {
            switch (tf)
            {
                case SrTimeframe.H4:
                    return H4Color;
                case SrTimeframe.H1:
                    return H1Color;
                default:
                    return M15Color;
            }
        }
    }

    public readonly struct HistoryBarSnapshot
    {
        public HistoryBarSnapshot(DateTime time, double open, double high, double low, double close)
        {
            Time = time;
            Open = open;
            High = high;
            Low = low;
            Close = close;
        }

        public DateTime Time { get; }
        public double Open { get; }
        public double High { get; }
        public double Low { get; }
        public double Close { get; }
    }

    public sealed class PivotPoint
    {
        public DateTime Time { get; set; }
        public double Price { get; set; }
        public bool IsHigh { get; set; }
        public double WickBodyRatio { get; set; }
        public double ReversalMagnitude { get; set; }
    }

    public sealed class SrZone
    {
        public string Id { get; set; }
        public SrTimeframe Timeframe { get; set; }
        public double LowerPrice { get; set; }
        public double UpperPrice { get; set; }
        public double CenterPrice { get; set; }
        public int TouchCount { get; set; }
        public int HighPivotCount { get; set; }
        public int LowPivotCount { get; set; }
        public double Score { get; set; }
        public DateTime FirstTouchTime { get; set; }
        public DateTime LastTouchTime { get; set; }
    }
}
