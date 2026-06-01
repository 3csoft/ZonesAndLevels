using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using TradingPlatform.BusinessLayer;
using TradingPlatform.BusinessLayer.Chart;

namespace SRZones
{
    public sealed class BoRenderer : IDisposable
    {
        private readonly Indicator owner;
        private object drawingsCollection;
        private MethodInfo addMethod;
        private MethodInfo removeMethod;
        private Type lineType;
        private readonly Dictionary<string, object> managedObjects = new Dictionary<string, object>();

        public bool IsDrawingApiHealthy { get; private set; }

        public BoRenderer(Indicator owner)
        {
            this.owner = owner;
            InitializeDrawingApi();
        }

        public void TryRenderLines(
            IReadOnlyList<BoLevel> levels,
            BoVisualConfig visualConfig,
            DateTime nowUtc)
        {
            if (!InitializeDrawingApi())
            {
                IsDrawingApiHealthy = false;
                return;
            }

            IsDrawingApiHealthy = true;
            var aliveNames = new HashSet<string>();

            foreach (var level in levels)
            {
                var name = level.Id;
                aliveNames.Add(name);

                if (!managedObjects.TryGetValue(name, out var line))
                {
                    line = Activator.CreateInstance(lineType);
                    if (line == null)
                        continue;

                    SetProp(line, "Name", name);
                    managedObjects[name] = line;
                    addMethod?.Invoke(drawingsCollection, new[] { line });
                }

                var color = visualConfig.ColorFor(level.Direction);
                var lineEndTime = level.BrokenTime ?? nowUtc;
                ApplyLineVisual(line, level, color, visualConfig.LineWidth, lineEndTime);
            }

            var staleNames = managedObjects.Keys.Where(x => !aliveNames.Contains(x)).ToList();
            foreach (var stale in staleNames)
            {
                if (removeMethod != null)
                    removeMethod.Invoke(drawingsCollection, new[] { managedObjects[stale] });
                managedObjects.Remove(stale);
            }
        }

        public void RenderFallback(
            PaintChartEventArgs args,
            IReadOnlyList<BoLevel> levels,
            BoVisualConfig visualConfig,
            bool onlyVisibleRange)
        {
            if (args == null || owner.CurrentChart?.MainWindow == null)
                return;

            var window = owner.CurrentChart.MainWindow;
            var converter = window.CoordinatesConverter;
            var chartRect = args.Rectangle;

            DateTime visibleFrom = DateTime.MinValue;
            DateTime visibleTo = DateTime.MaxValue;

            if (onlyVisibleRange)
            {
                visibleFrom = converter.GetTime(window.ClientRectangle.Left);
                visibleTo = converter.GetTime(window.ClientRectangle.Right);
            }

            foreach (var level in levels)
            {
                var startTime = level.StartTime;
                var endTime = level.BrokenTime ?? DateTime.UtcNow;
                if (onlyVisibleRange)
                {
                    if (endTime < visibleFrom || startTime > visibleTo)
                        continue;

                    if (startTime < visibleFrom)
                        startTime = visibleFrom;
                    if (endTime > visibleTo)
                        endTime = visibleTo;
                }

                var x1 = (float)converter.GetChartX(startTime);
                var x2 = (float)converter.GetChartX(endTime);
                var y = (float)converter.GetChartY(level.Price);
                if (y < chartRect.Top || y > chartRect.Bottom)
                    continue;

                using (var pen = new Pen(visualConfig.ColorFor(level.Direction), visualConfig.LineWidth))
                {
                    args.Graphics.DrawLine(pen, x1, y, x2, y);
                }
            }
        }

        public void RenderDebugLabels(
            PaintChartEventArgs args,
            IReadOnlyList<BoLevel> levels,
            BoVisualConfig visualConfig,
            bool onlyVisibleRange)
        {
            if (args == null || owner.CurrentChart?.MainWindow == null)
                return;

            var window = owner.CurrentChart.MainWindow;
            var converter = window.CoordinatesConverter;
            var chartRect = args.Rectangle;

            DateTime visibleFrom = DateTime.MinValue;
            DateTime visibleTo = DateTime.MaxValue;

            if (onlyVisibleRange)
            {
                visibleFrom = converter.GetTime(window.ClientRectangle.Left);
                visibleTo = converter.GetTime(window.ClientRectangle.Right);
            }

            foreach (var level in levels)
            {
                var anchorTime = level.SourceBarTime;
                if (onlyVisibleRange && (anchorTime < visibleFrom || anchorTime > visibleTo))
                    continue;

                var x = (float)converter.GetChartX(anchorTime) + 4.0f;
                var y = (float)converter.GetChartY(level.Price);
                if (y < chartRect.Top || y > chartRect.Bottom)
                    continue;

                var label = string.IsNullOrWhiteSpace(level.DebugText)
                    ? $"{level.LevelType} {level.Price:F2}"
                    : level.DebugText;

                using (var brush = new SolidBrush(visualConfig.ColorFor(level.Direction)))
                {
                    args.Graphics.DrawString(label, SystemFonts.DefaultFont, brush, x, y - 14.0f);
                }
            }
        }

        public void ClearManagedObjects()
        {
            if (drawingsCollection == null || removeMethod == null)
            {
                managedObjects.Clear();
                return;
            }

            foreach (var pair in managedObjects.ToList())
                removeMethod.Invoke(drawingsCollection, new[] { pair.Value });

            managedObjects.Clear();
        }

        public void Dispose()
        {
            ClearManagedObjects();
            drawingsCollection = null;
            addMethod = null;
            removeMethod = null;
            lineType = null;
        }

        private bool InitializeDrawingApi()
        {
            if (drawingsCollection != null && addMethod != null && removeMethod != null && lineType != null)
                return true;

            var chart = owner.CurrentChart;
            if (chart == null)
                return false;

            drawingsCollection = FindDrawingsCollection(chart) ?? FindDrawingsCollection(chart.MainWindow);
            if (drawingsCollection == null)
                return false;

            var idrawingType = FindIdrawingType();
            if (idrawingType == null)
                return false;

            addMethod = drawingsCollection.GetType().GetMethod("Add", new[] { idrawingType });
            removeMethod = drawingsCollection.GetType().GetMethod("Remove", new[] { idrawingType });
            lineType = FindLineType(idrawingType);

            return addMethod != null && removeMethod != null && lineType != null;
        }

        private static object FindDrawingsCollection(object target)
        {
            if (target == null)
                return null;

            var type = target.GetType();
            var names = new[] { "Drawings", "ChartDrawings", "DrawingsCollection", "ChartObjects" };
            foreach (var name in names)
            {
                var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (property == null)
                    continue;

                var value = property.GetValue(target);
                if (value == null)
                    continue;

                if (ImplementsByName(value.GetType(), "TradingPlatform.BusinessLayer.Chart.IChartDrawingsCollection"))
                    return value;
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!ImplementsByName(property.PropertyType, "TradingPlatform.BusinessLayer.Chart.IChartDrawingsCollection"))
                    continue;

                var value = property.GetValue(target);
                if (value != null)
                    return value;
            }

            return null;
        }

        private static bool ImplementsByName(Type type, string interfaceName)
        {
            return type.GetInterfaces().Any(i => i.FullName == interfaceName);
        }

        private static Type FindIdrawingType()
        {
            var asm = typeof(IChartWindow).Assembly;
            return asm.GetTypes().FirstOrDefault(t =>
                t.IsInterface && t.FullName == "TradingPlatform.BusinessLayer.Chart.IDrawing");
        }

        private static Type FindLineType(Type idrawingType)
        {
            var asm = typeof(IChartWindow).Assembly;
            return asm.GetTypes().FirstOrDefault(t =>
                    t.IsClass &&
                    t.Name.IndexOf("HorizontalLine", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    idrawingType.IsAssignableFrom(t))
                ?? asm.GetTypes().FirstOrDefault(t =>
                    t.IsClass &&
                    t.Name.IndexOf("Line", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    idrawingType.IsAssignableFrom(t));
        }

        private static void ApplyLineVisual(object line, BoLevel level, Color color, int lineWidth, DateTime endTime)
        {
            SetProp(line, "StartTime", level.StartTime);
            SetProp(line, "EndTime", endTime);
            SetProp(line, "TimeFrom", level.StartTime);
            SetProp(line, "TimeTo", endTime);
            SetProp(line, "LeftTime", level.StartTime);
            SetProp(line, "RightTime", endTime);

            SetProp(line, "Price", level.Price);
            SetProp(line, "Price1", level.Price);
            SetProp(line, "Price2", level.Price);
            SetProp(line, "Y", level.Price);
            SetProp(line, "Y1", level.Price);
            SetProp(line, "Y2", level.Price);

            SetProp(line, "Color", color);
            SetProp(line, "LineColor", color);
            SetProp(line, "Thickness", lineWidth);
            SetProp(line, "LineWidth", lineWidth);
            SetProp(line, "IsLocked", true);
        }

        private static void SetProp(object target, string propertyName, object value)
        {
            if (target == null)
                return;

            var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null || !prop.CanWrite)
                return;

            try
            {
                if (value == null || prop.PropertyType.IsAssignableFrom(value.GetType()))
                {
                    prop.SetValue(target, value);
                    return;
                }

                if (prop.PropertyType.IsEnum && value is string enumRaw)
                {
                    var enumValue = Enum.Parse(prop.PropertyType, enumRaw, true);
                    prop.SetValue(target, enumValue);
                    return;
                }

                var converted = Convert.ChangeType(value, prop.PropertyType);
                prop.SetValue(target, converted);
            }
            catch
            {
                // Reflection compatibility best-effort only.
            }
        }
    }
}
