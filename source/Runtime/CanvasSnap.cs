using System;
using System.Collections.Generic;
using System.Drawing;

namespace QuickShelf
{
    internal sealed class SnapGuide
    {
        public bool Vertical { get; set; }
        public float Position { get; set; }
        public Color Color { get; set; } = Color.Gray;
        public float Width { get; set; } = 2f;
        public bool Dashed { get; set; }
        /// <summary>0 = solid, 1 = dashed, 2 = dotted.</summary>
        public int Style { get; set; }
    }

    internal sealed class WireSnapAlignment
    {
        public PointF MovingPoint { get; set; }
        public PointF TargetPoint { get; set; }
    }

    internal sealed class SnapOptions
    {
        public bool CellsEnabled { get; set; }
        public bool EdgesEnabled { get; set; }
        public bool CentersEnabled { get; set; }
        public float EdgeStrength { get; set; }
        public float CenterStrength { get; set; }
        public float CellSearchRadius { get; set; }
        public bool WiresEnabled { get; set; }
        public float WireStrength { get; set; }
        public bool GroupsEnabled { get; set; }
        public float GroupRadius { get; set; }
        public bool GroupEdgesEnabled { get; set; }
        public float GroupEdgeStrength { get; set; }
        public bool GroupCentersEnabled { get; set; }
        public float GroupCenterStrength { get; set; }
        public Color EdgeColor { get; set; } = Color.Green;
        public Color CenterColor { get; set; } = Color.Magenta;
        public Color WireColor { get; set; } = Color.Red;
        public Color GroupEdgeColor { get; set; } = Color.Green;
        public Color GroupCenterColor { get; set; } = Color.Magenta;
        public float EdgeWidth { get; set; } = 2f;
        public float CenterWidth { get; set; } = 2f;
        public float WireWidth { get; set; } = 2f;
        public float GroupEdgeWidth { get; set; } = 2f;
        public float GroupCenterWidth { get; set; } = 2f;
        public bool EdgeDashed { get; set; }
        public bool CenterDashed { get; set; } = true;
        public bool WireDashed { get; set; } = true;
        public bool GroupEdgeDashed { get; set; }
        public bool GroupCenterDashed { get; set; } = true;
        public int EdgeStyle { get; set; }
        public int CenterStyle { get; set; } = 1;
        public int WireStyleKind { get; set; } = 1;
        public int GroupEdgeStyle { get; set; }
        public int GroupCenterStyle { get; set; } = 1;
        /// <summary>
        /// Treat a group outline as a single snappable unit. Mirrors
        /// Polymita's "编组吸附编组" behaviour.
        /// </summary>
        public bool GroupsAsUnit { get; set; } = true;
        /// <summary>
        /// A group is being dragged, so only other groups may attract it.
        /// Polymita drops wire and battery snapping in this mode.
        /// </summary>
        public bool OnlyGroups { get; set; }
    }

    internal sealed class SnapResult
    {
        public float DeltaX { get; set; }
        public float DeltaY { get; set; }
        public float? GuideX { get; set; }
        public float? GuideY { get; set; }
        public SnapGuide VerticalGuide { get; set; }
        public SnapGuide HorizontalGuide { get; set; }
        public List<SnapGuide> Guides { get; } = new List<SnapGuide>();
        public bool HasSnap => GuideX.HasValue || GuideY.HasValue;
    }

    internal static class CanvasSnap
    {
        public static SnapResult Compute(RectangleF moving,
            IEnumerable<RectangleF> targets, bool snapEdges, bool snapCenters,
            float threshold)
        {
            var result = new SnapResult();
            if (moving.Width <= 0f || moving.Height <= 0f ||
                threshold <= 0f || (!snapEdges && !snapCenters))
                return result;

            float centerX = moving.Left + moving.Width / 2f;
            float centerY = moving.Top + moving.Height / 2f;
            var anchorsX = new List<float> { moving.Left, moving.Right };
            var anchorsY = new List<float> { moving.Top, moving.Bottom };
            if (snapCenters)
            {
                anchorsX.Add(centerX);
                anchorsY.Add(centerY);
            }

            float bestX = float.NaN;
            float bestY = float.NaN;
            float bestAnchorX = 0f;
            float bestAnchorY = 0f;
            float bestDx = threshold + 1f;
            float bestDy = threshold + 1f;

            foreach (var target in targets)
            {
                if (target.Width <= 0f || target.Height <= 0f) continue;
                if (snapEdges)
                {
                    ConsiderSimple(target.Left, anchorsX, ref bestDx, ref bestX,
                        ref bestAnchorX);
                    ConsiderSimple(target.Right, anchorsX, ref bestDx, ref bestX,
                        ref bestAnchorX);
                    ConsiderSimple(target.Top, anchorsY, ref bestDy, ref bestY,
                        ref bestAnchorY);
                    ConsiderSimple(target.Bottom, anchorsY, ref bestDy, ref bestY,
                        ref bestAnchorY);
                }
                if (snapCenters)
                {
                    ConsiderSimple(target.Left + target.Width / 2f,
                        new[] { centerX }, ref bestDx, ref bestX, ref bestAnchorX);
                    ConsiderSimple(target.Top + target.Height / 2f,
                        new[] { centerY }, ref bestDy, ref bestY, ref bestAnchorY);
                }
            }

            if (!float.IsNaN(bestX))
            {
                result.GuideX = bestX;
                result.DeltaX = bestX - bestAnchorX;
            }
            if (!float.IsNaN(bestY))
            {
                result.GuideY = bestY;
                result.DeltaY = bestY - bestAnchorY;
            }
            return result;
        }

        public static SnapResult ComputeSmart(RectangleF moving,
            IEnumerable<RectangleF> cells, IEnumerable<RectangleF> groups,
            IEnumerable<WireSnapAlignment> wires, SnapOptions options)
        {
            var result = new SnapResult();
            if (options == null || moving.Width <= 0f || moving.Height <= 0f)
                return result;

            var bestX = new Candidate();
            var bestY = new Candidate();

            if (!options.OnlyGroups && options.CellsEnabled && cells != null &&
                (options.EdgesEnabled || options.CentersEnabled))
            {
                float radius = Math.Min(options.CellSearchRadius,
                    Math.Max(options.EdgeStrength, options.CenterStrength));
                foreach (var cell in cells)
                {
                    if (cell.Width <= 0f || cell.Height <= 0f) continue;
                    if (!Near(moving, cell, radius)) continue;
                    ConsiderRectangle(bestX, bestY, moving, cell,
                        options.EdgesEnabled, options.CentersEnabled,
                        options.EdgeStrength, options.CenterStrength, 1,
                        options.EdgeColor, options.CenterColor,
                        options.EdgeWidth, options.CenterWidth,
                        options.EdgeStyle, options.CenterStyle);
                }
            }

            if (options.GroupsEnabled && groups != null &&
                (options.GroupEdgesEnabled || options.GroupCentersEnabled))
            {
                float radius = Math.Min(options.GroupRadius,
                    Math.Max(options.GroupEdgeStrength,
                        options.GroupCenterStrength));
                foreach (var group in groups)
                {
                    if (group.Width <= 0f || group.Height <= 0f) continue;
                    if (!Near(moving, group, radius)) continue;
                    ConsiderRectangle(bestX, bestY, moving, group,
                        options.GroupEdgesEnabled, options.GroupCentersEnabled,
                        options.GroupEdgeStrength, options.GroupCenterStrength, 2,
                        options.GroupEdgeColor, options.GroupCenterColor,
                        options.GroupEdgeWidth, options.GroupCenterWidth,
                        options.GroupEdgeStyle, options.GroupCenterStyle);
                }
            }

            if (!options.OnlyGroups && options.WiresEnabled && wires != null)
            {
                foreach (var wire in wires)
                {
                    if (wire == null) continue;
                    // Polymita aligns the anchor port row with the port row on
                    // the other side of the wire. That is a pure Y offset.
                    bestY.Consider(wire.TargetPoint.Y - wire.MovingPoint.Y,
                        wire.TargetPoint.Y, 3, options.WireStrength,
                        options.WireColor, options.WireWidth,
                        options.WireStyleKind);
                }
            }

            if (bestX.Found)
            {
                result.GuideX = bestX.Guide;
                result.DeltaX = bestX.Delta;
                result.VerticalGuide = new SnapGuide
                {
                    Vertical = true,
                    Position = bestX.Guide,
                    Color = bestX.Color,
                    Width = bestX.Width,
                    Style = bestX.Style,
                    Dashed = bestX.Style == 1
                };
                result.Guides.Add(result.VerticalGuide);
            }
            if (bestY.Found)
            {
                result.GuideY = bestY.Guide;
                result.DeltaY = bestY.Delta;
                result.HorizontalGuide = new SnapGuide
                {
                    Vertical = false,
                    Position = bestY.Guide,
                    Color = bestY.Color,
                    Width = bestY.Width,
                    Style = bestY.Style,
                    Dashed = bestY.Style == 1
                };
                result.Guides.Add(result.HorizontalGuide);
            }
            return result;
        }

        private static void ConsiderRectangle(Candidate bestX, Candidate bestY,
            RectangleF moving, RectangleF target, bool edges, bool centers,
            float edgeStrength, float centerStrength, int priority,
            Color edgeColor, Color centerColor, float edgeWidth, float centerWidth,
            int edgeStyle, int centerStyle)
        {
            float movingCenterX = moving.Left + moving.Width / 2f;
            float movingCenterY = moving.Top + moving.Height / 2f;
            float targetCenterX = target.Left + target.Width / 2f;
            float targetCenterY = target.Top + target.Height / 2f;

            if (edges)
            {
                ConsiderEdge(bestX, moving.Left, target.Left, target.Left,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestX, moving.Right, target.Left, target.Left,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestX, moving.Left, target.Right, target.Right,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestX, moving.Right, target.Right, target.Right,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestY, moving.Top, target.Top, target.Top,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestY, moving.Bottom, target.Top, target.Top,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestY, moving.Top, target.Bottom, target.Bottom,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
                ConsiderEdge(bestY, moving.Bottom, target.Bottom, target.Bottom,
                    edgeStrength, priority, edgeColor, edgeWidth, edgeStyle);
            }

            if (centers)
            {
                bestX.Consider(targetCenterX - movingCenterX, targetCenterX,
                    priority, centerStrength, centerColor, centerWidth,
                    centerStyle);
                bestY.Consider(targetCenterY - movingCenterY, targetCenterY,
                    priority, centerStrength, centerColor, centerWidth,
                    centerStyle);
            }
        }

        private static void ConsiderEdge(Candidate candidate, float movingEdge,
            float targetEdge, float guide, float strength, int priority,
            Color color, float width, int style)
        {
            candidate.Consider(targetEdge - movingEdge, guide, priority,
                strength, color, width, style);
        }

        private static bool Near(RectangleF moving, RectangleF target, float radius)
        {
            if (radius <= 0f) return false;
            float dx = Math.Max(0f, Math.Max(target.Left - moving.Right,
                moving.Left - target.Right));
            float dy = Math.Max(0f, Math.Max(target.Top - moving.Bottom,
                moving.Top - target.Bottom));
            return dx * dx + dy * dy <= radius * radius;
        }

        private static void ConsiderSimple(float target, IEnumerable<float> anchors,
            ref float bestDistance, ref float bestLine, ref float bestAnchor)
        {
            foreach (float anchor in anchors)
            {
                float distance = Math.Abs(target - anchor);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                bestLine = target;
                bestAnchor = anchor;
            }
        }

        private sealed class Candidate
        {
            public bool Found { get; private set; }
            public float Distance { get; private set; } = float.MaxValue;
            public int Priority { get; private set; } = -1;
            public float Delta { get; private set; }
            public float Guide { get; private set; }
            public Color Color { get; private set; } = Color.Gray;
            public float Width { get; private set; } = 2f;
            public int Style { get; private set; }

            public void Consider(float delta, float guide, int priority,
                float strength, Color color, float width, int style)
            {
                if (strength <= 0f) return;
                float distance = Math.Abs(delta);
                if (distance > strength) return;
                // Higher priority wins outright; within a priority the
                // closest candidate wins. This is what makes a connected
                // wire beat an edge or centre that is a fraction closer.
                if (Found &&
                    (priority < Priority ||
                     (priority == Priority &&
                      (distance > Distance + 0.001f ||
                       (Math.Abs(distance - Distance) <= 0.001f)))))
                    return;

                Found = true;
                Distance = distance;
                Priority = priority;
                Delta = delta;
                Guide = guide;
                Color = color;
                Width = width;
                Style = style;
            }
        }
    }
}
