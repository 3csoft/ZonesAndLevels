using System;
using System.Drawing;

namespace SRZones
{
    public enum BoDirection
    {
        Bullish,
        Bearish
    }

    public enum BoLevelType
    {
        SwingWick,
        BreakoutClose
    }

    public sealed class BoComputationSettings
    {
        public int LookbackBars { get; set; }
        public int MaxActiveLevels { get; set; }
        public int SwingLeftBars { get; set; }
        public int SwingRightBars { get; set; }
        public bool DrawInvalidatedLevels { get; set; }
        public bool DrawBreakoutCloseLevel { get; set; }
    }

    public sealed class BoVisualConfig
    {
        public Color BullishColor { get; set; }
        public Color BearishColor { get; set; }
        public int LineWidth { get; set; }

        public Color ColorFor(BoDirection direction)
        {
            return direction == BoDirection.Bullish ? BullishColor : BearishColor;
        }
    }

    public sealed class BoLevel
    {
        public string Id { get; set; }
        public BoDirection Direction { get; set; }
        public BoLevelType LevelType { get; set; }
        public double Price { get; set; }
        public DateTime SwingBarTime { get; set; }
        public DateTime SourceBarTime { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime? BrokenTime { get; set; }
        public string DebugText { get; set; }

        public bool IsActive => !BrokenTime.HasValue;
    }
}
