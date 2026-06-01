using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using TradingPlatform.BusinessLayer;
using TradingPlatform.BusinessLayer.Chart;

namespace SRZones
{
    public sealed class SrRenderer : IDisposable
    {
        private const string NamePrefix = "SRZ_";

        private readonly Indicator owner;
        private object drawingsCollection;
        private MethodInfo addMethod;
        private MethodInfo removeMethod;
        private Type rectangleType;
        private readonly Dictionary<string, object> managedObjects = new Dictionary<string, object>();

        public bool IsDrawingApiHealthy { get; private set; }

        public SrRenderer(Indicator owner)
        {
            this.owner = owner;
            InitializeDrawingApi();
        }

        public void TryRenderRectangles(
            IReadOnlyDictionary<SrTimeframe, List<SrZone>> zonesByTf,
            SrVisualConfig visualConfig,
            DateTime nowUtc)
        {
            if (!InitializeDrawingApi())
            {
                IsDrawingApiHealthy = false;
                return;
            }

            IsDrawingApiHealthy = true;
            var aliveNames = new HashSet<string>();
            var minStartTime = nowUtc.AddMonths(-6);

            foreach (var pair in zonesByTf)
            {
                var color = visualConfig.ColorFor(pair.Key);
                foreach (var zone in pair.Value)
                {
                    var name = zone.Id;
                    aliveNames.Add(name);

                    if (!managedObjects.TryGetValue(name, out var rectangle))
                    {
                        rectangle = Activator.CreateInstance(rectangleType);
                        if (rectangle == null)
                            continue;

                        SetProp(rectangle, "Name", name);
                        managedObjects[name] = rectangle;
                        addMethod?.Invoke(drawingsCollection, new[] { rectangle });
                    }

                    var startTime = zone.FirstTouchTime < minStartTime ? minStartTime : zone.FirstTouchTime;
                    ApplyZoneVisual(rectangle, zone, color, visualConfig.BorderWidth, startTime, nowUtc);
                }
            }

            var toRemove = managedObjects.Keys.Where(n => !aliveNames.Contains(n)).ToList();
            foreach (var stale in toRemove)
            {
                if (removeMethod != null)
                    removeMethod.Invoke(drawingsCollection, new[] { managedObjects[stale] });
                managedObjects.Remove(stale);
            }
        }

        public void RenderFallback(
            PaintChartEventArgs args,
            IReadOnlyDictionary<SrTimeframe, List<SrZone>> zonesByTf,
            SrVisualConfig visualConfig,
            bool onlyVisibleRange,
            int borderOpacityPercent)
        {
            if (args == null || owner.CurrentChart?.MainWindow == null)
                return;

            var window = owner.CurrentChart.MainWindow;
            var converter = window.CoordinatesConverter;
            var rect = args.Rectangle;

            DateTime visibleFrom = DateTime.MinValue;
            DateTime visibleTo = DateTime.MaxValue;

            if (onlyVisibleRange)
            {
                visibleFrom = converter.GetTime(window.ClientRectangle.Left);
                visibleTo = converter.GetTime(window.ClientRectangle.Right);
            }

            foreach (var pair in zonesByTf)
            {
                var zoneColor = visualConfig.ColorFor(pair.Key);
                var borderAlpha = (int)Math.Round(zoneColor.A * (Math.Max(10, Math.Min(100, borderOpacityPercent)) / 100.0));
                var borderColor = Color.FromArgb(Math.Max(0, Math.Min(255, borderAlpha)), zoneColor.R, zoneColor.G, zoneColor.B);

                using (var fill = new SolidBrush(zoneColor))
                using (var pen = new Pen(borderColor, visualConfig.BorderWidth))
                {
                    foreach (var zone in pair.Value)
                    {
                        var startTime = zone.FirstTouchTime;
                        var endTime = DateTime.UtcNow;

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
                        var yTop = (float)converter.GetChartY(zone.UpperPrice);
                        var yBottom = (float)converter.GetChartY(zone.LowerPrice);

                        var left = Math.Min(x1, x2);
                        var width = Math.Max(1.0f, Math.Abs(x2 - x1));
                        var top = Math.Min(yTop, yBottom);
                        var height = Math.Max(1.0f, Math.Abs(yBottom - yTop));

                        if (left > rect.Right || left + width < rect.Left)
                            continue;

                        args.Graphics.FillRectangle(fill, left, top, width, height);
                        args.Graphics.DrawRectangle(pen, left, top, width, height);
                    }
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
            {
                removeMethod.Invoke(drawingsCollection, new[] { pair.Value });
            }
            managedObjects.Clear();
        }

        public void Dispose()
        {
            ClearManagedObjects();
            drawingsCollection = null;
            addMethod = null;
            removeMethod = null;
            rectangleType = null;
        }

        private bool InitializeDrawingApi()
        {
            if (drawingsCollection != null && rectangleType != null && addMethod != null && removeMethod != null)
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
            rectangleType = FindRectangleType(idrawingType);

            return addMethod != null && removeMethod != null && rectangleType != null;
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
            return asm.GetTypes().FirstOrDefault(t => t.IsInterface && t.FullName == "TradingPlatform.BusinessLayer.Chart.IDrawing");
        }

        private static Type FindRectangleType(Type idrawingType)
        {
            var asm = typeof(IChartWindow).Assembly;
            return asm.GetTypes()
                .FirstOrDefault(t =>
                    t.IsClass &&
                    t.Name.IndexOf("Rectangle", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    idrawingType.IsAssignableFrom(t));
        }

        private void ApplyZoneVisual(object rectangle, SrZone zone, Color fillColor, int borderWidth, DateTime startTime, DateTime endTime)
        {
            SetProp(rectangle, "StartTime", startTime);
            SetProp(rectangle, "EndTime", endTime);
            SetProp(rectangle, "TimeFrom", startTime);
            SetProp(rectangle, "TimeTo", endTime);
            SetProp(rectangle, "LeftTime", startTime);
            SetProp(rectangle, "RightTime", endTime);

            SetPriceProps(rectangle, zone.UpperPrice, zone.LowerPrice);
            SetColorProps(rectangle, fillColor);
            SetProp(rectangle, "Thickness", borderWidth);
            SetProp(rectangle, "LineWidth", borderWidth);
            SetProp(rectangle, "IsLocked", true);
        }

        private static void SetPriceProps(object target, double upper, double lower)
        {
            SetProp(target, "High", upper);
            SetProp(target, "Top", upper);
            SetProp(target, "UpperPrice", upper);
            SetProp(target, "Price1", upper);
            SetProp(target, "Y1", upper);

            SetProp(target, "Low", lower);
            SetProp(target, "Bottom", lower);
            SetProp(target, "LowerPrice", lower);
            SetProp(target, "Price2", lower);
            SetProp(target, "Y2", lower);
        }

        private static void SetColorProps(object target, Color color)
        {
            SetProp(target, "Color", color);
            SetProp(target, "FillColor", color);
            SetProp(target, "BackColor", color);
            SetProp(target, "ForegroundColor", color);

            var fillProperty = target.GetType().GetProperty("Fill", BindingFlags.Public | BindingFlags.Instance);
            if (fillProperty != null && fillProperty.PropertyType == typeof(bool))
                fillProperty.SetValue(target, true);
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
