using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    /// <summary>
    /// Auto arrange modelled on TravelingLight's implementation.
    ///
    /// Differences that matter compared with a naive "group by depth" layout:
    /// columns are positioned by their pivot and the widest member of the
    /// previous column, so a wide battery never overlaps the next column; a
    /// selected group is treated as one unit and is arranged recursively from
    /// the inside out; and the input aligned mode positions each battery on
    /// the average row of the ports that feed it.
    /// </summary>
    internal static class CanvasArrange
    {
        internal sealed class Unit
        {
            public IGH_DocumentObject Source;
            public GH_Group Group;
            public List<IGH_DocumentObject> Inner;
            public RectangleF Bounds;

            public float Width => Bounds.Width;
            public float Height => Bounds.Height;
            public float PivotX => Bounds.Left + Bounds.Width / 2f;
            public float PivotY => Bounds.Top + Bounds.Height / 2f;

            public bool IsGroup => Group != null;
        }

        internal static bool Run(GH_Document document, ArrangeMode mode,
            bool includeGroupMembers)
        {
            if (document == null) return false;
            var selection = document.SelectedObjects()?.ToList() ??
                            new List<IGH_DocumentObject>();
            if (selection.Count == 0)
                selection = document.Objects.ToList();

            var units = BuildUnits(document, selection, includeGroupMembers);
            if (units.Count < 2)
            {
                Host.Toast("请先选择至少两个可排列的电池、参数或编组。");
                return false;
            }

            RefreshUnits(units);
            var live = units.Where(unit => unit.Width > 0f && unit.Height > 0f)
                .ToList();
            if (live.Count < 2)
            {
                Host.Toast("所选对象没有可排列的边界。");
                return false;
            }

            RectangleF origin = live[0].Bounds;
            foreach (var unit in live.Skip(1))
                origin = RectangleF.Union(origin, unit.Bounds);
            if (origin.Width <= 0f || origin.Height <= 0f)
            {
                Host.Toast("所选对象没有可排列的边界。");
                return false;
            }

            float spacingX = Math.Max(4f, SettingsStore.Current.LayoutXSpacing);
            float spacingY = Math.Max(4f, SettingsStore.Current.LayoutYSpacing);
            var dependencies = BuildUpstream(live);
            var levels = ComputeLevels(live, dependencies);
            var columns = Enumerable.Range(0, levels.Values.DefaultIfEmpty(0).Max() + 1)
                .Select(level => live.Where(unit => levels[unit] == level).ToList())
                .Where(column => column.Count > 0)
                .ToList();
            if (columns.Count == 0) return false;

            var columnWidths = columns
                .Select(column => column.Max(unit => unit.Width))
                .ToArray();
            var columnPivots = new float[columns.Count];
            columnPivots[0] = live.Min(unit => unit.PivotX);
            for (int i = 1; i < columns.Count; i++)
            {
                columnPivots[i] = columnPivots[i - 1] +
                                  columnWidths[i - 1] / 2f + spacingX +
                                  columnWidths[i] / 2f;
            }

            RecordPivots(document, live, "QuickShelf 自动排列");

            if (mode == ArrangeMode.AlignInput)
                ArrangeByInput(document, columns, columnPivots, dependencies,
                    origin, spacingY);
            else
                ArrangeStacked(document, columns, columnPivots, origin, mode,
                    spacingY);

            TrySolve(document);
            Invalidate();
            Host.Toast("已自动排列 " + live.Count + " 个对象。");
            return true;
        }

        // ----------------------------------------------------------------
        // Units
        // ----------------------------------------------------------------

        private static List<Unit> BuildUnits(GH_Document document,
            List<IGH_DocumentObject> selection, bool includeGroupMembers)
        {
            var units = new List<Unit>();
            var selectedGroups = selection.OfType<GH_Group>().ToList();
            var merged = MergeGroups(selectedGroups, document, includeGroupMembers);

            var consumed = new HashSet<Guid>();
            foreach (var unit in merged)
                foreach (var inner in unit.Inner)
                    consumed.Add(inner.InstanceGuid);

            foreach (var obj in selection)
            {
                if (obj is GH_Group) continue;
                if (obj?.Attributes == null) continue;
                if (!(obj is IGH_Component || obj is IGH_Param)) continue;
                if (consumed.Contains(obj.InstanceGuid)) continue;
                if (!includeGroupMembers &&
                    document.Objects.OfType<GH_Group>()
                        .Any(group => group.ObjectIDs.Contains(obj.InstanceGuid)))
                    continue;
                units.Add(new Unit { Source = obj });
            }

            units.AddRange(merged);
            return units;
        }

        /// <summary>
        /// Groups that share members are merged into a single unit, exactly
        /// like TravelingLight's GroupMerger, so nested or overlapping groups
        /// never get arranged twice and torn apart.
        /// </summary>
        private static List<Unit> MergeGroups(List<GH_Group> groups,
            GH_Document document, bool recursive)
        {
            var result = new List<Unit>();
            if (groups == null || groups.Count == 0) return result;

            var members = new Dictionary<GH_Group, HashSet<Guid>>();
            foreach (var group in groups)
            {
                var ids = new HashSet<Guid>();
                try
                {
                    foreach (var obj in group.ObjectsRecursive())
                        if (obj?.Attributes != null) ids.Add(obj.InstanceGuid);
                }
                catch
                {
                }
                members[group] = ids;
            }

            var parent = new Dictionary<GH_Group, GH_Group>();
            GH_Group Find(GH_Group group)
            {
                if (!parent.TryGetValue(group, out var root)) root = group;
                while (!ReferenceEquals(root, group))
                {
                    group = root;
                    if (!parent.TryGetValue(group, out root)) root = group;
                }
                return root;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                for (int j = i + 1; j < groups.Count; j++)
                {
                    if (!members[groups[i]].Overlaps(members[groups[j]])) continue;
                    var a = Find(groups[i]);
                    var b = Find(groups[j]);
                    if (!ReferenceEquals(a, b)) parent[b] = a;
                }
            }

            foreach (var cluster in groups.GroupBy(Find))
            {
                var ids = new HashSet<Guid>();
                foreach (var group in cluster)
                    ids.UnionWith(members[group]);

                var inner = new List<IGH_DocumentObject>();
                foreach (var id in ids)
                {
                    var obj = SnapCache.FindObject(document, id);
                    if (obj?.Attributes == null) continue;
                    if (obj is GH_Group) continue;
                    inner.Add(obj);
                }
                if (inner.Count == 0) continue;

                if (recursive && inner.Count > 1)
                {
                    ArrangeInsideGroup(document, inner);
                    foreach (var group in cluster)
                        UpdateGroupBounds(group);
                }

                result.Add(new Unit
                {
                    Group = cluster.First(),
                    Inner = inner
                });
            }
            return result;
        }

        /// <summary>
        /// Arranges the members of one group using the same rules, but inside
        /// the group's own area. TravelingLight calls this the recursive mode.
        /// </summary>
        private static void ArrangeInsideGroup(GH_Document document,
            List<IGH_DocumentObject> inner)
        {
            var units = inner.Select(obj => new Unit { Source = obj }).ToList();
            RefreshUnits(units);
            units = units.Where(unit => unit.Width > 0f && unit.Height > 0f)
                .ToList();
            if (units.Count < 2) return;

            float spacingX = Math.Max(4f, SettingsStore.Current.LayoutXSpacing);
            float spacingY = Math.Max(4f, SettingsStore.Current.LayoutYSpacing);
            var dependencies = BuildUpstream(units);
            var levels = ComputeLevels(units, dependencies);
            var columns = Enumerable.Range(0, levels.Values.DefaultIfEmpty(0).Max() + 1)
                .Select(level => units.Where(unit => levels[unit] == level).ToList())
                .Where(column => column.Count > 0)
                .ToList();
            if (columns.Count == 0) return;

            RectangleF origin = units[0].Bounds;
            foreach (var unit in units.Skip(1))
                origin = RectangleF.Union(origin, unit.Bounds);

            var columnWidths = columns
                .Select(column => column.Max(unit => unit.Width))
                .ToArray();
            var columnPivots = new float[columns.Count];
            columnPivots[0] = units.Min(unit => unit.PivotX);
            for (int i = 1; i < columns.Count; i++)
            {
                columnPivots[i] = columnPivots[i - 1] +
                                  columnWidths[i - 1] / 2f + spacingX +
                                  columnWidths[i] / 2f;
            }

            ArrangeStacked(document, columns, columnPivots, origin,
                ArrangeMode.AlignMiddle, spacingY);
        }

        private static void UpdateGroupBounds(GH_Group group)
        {
            if (group == null) return;
            RectangleF box = RectangleF.Empty;
            try
            {
                foreach (var obj in group.ObjectsRecursive())
                {
                    if (obj?.Attributes == null) continue;
                    if (obj is GH_Group) continue;
                    obj.Attributes.PerformLayout();
                    var bounds = obj.Attributes.Bounds;
                    if (bounds.Width <= 0f || bounds.Height <= 0f) continue;
                    box = box.IsEmpty ? bounds : RectangleF.Union(box, bounds);
                }
            }
            catch
            {
                return;
            }
            if (box.Width <= 0f || box.Height <= 0f) return;
            try
            {
                group.Attributes.Bounds = box;
                group.Attributes.ExpireLayout();
            }
            catch
            {
            }
        }

        private static void RefreshUnits(IEnumerable<Unit> units)
        {
            foreach (var unit in units)
            {
                if (unit.IsGroup)
                {
                    RectangleF box = RectangleF.Empty;
                    foreach (var inner in unit.Inner)
                    {
                        if (inner?.Attributes == null) continue;
                        try
                        {
                            inner.Attributes.ExpireLayout();
                            inner.Attributes.PerformLayout();
                        }
                        catch
                        {
                        }
                        var bounds = inner.Attributes.Bounds;
                        if (bounds.Width <= 0f || bounds.Height <= 0f) continue;
                        box = box.IsEmpty ? bounds : RectangleF.Union(box, bounds);
                    }
                    unit.Bounds = box;
                }
                else
                {
                    if (unit.Source?.Attributes == null) continue;
                    try
                    {
                        unit.Source.Attributes.ExpireLayout();
                        unit.Source.Attributes.PerformLayout();
                    }
                    catch
                    {
                    }
                    unit.Bounds = unit.Source.Attributes.Bounds;
                }
            }
        }

        // ----------------------------------------------------------------
        // Graph
        // ----------------------------------------------------------------

        private static Dictionary<Unit, List<Unit>> BuildUpstream(List<Unit> units)
        {
            var byObject = new Dictionary<IGH_DocumentObject, Unit>();
            var byInner = new Dictionary<IGH_DocumentObject, Unit>();
            foreach (var unit in units)
            {
                if (unit.IsGroup)
                {
                    foreach (var inner in unit.Inner)
                        byInner[inner] = unit;
                }
                else if (unit.Source != null)
                {
                    byObject[unit.Source] = unit;
                }
            }

            var result = new Dictionary<Unit, List<Unit>>();
            foreach (var unit in units)
            {
                var sources = new List<Unit>();
                var seen = new HashSet<Unit>();
                var members = unit.IsGroup
                    ? unit.Inner
                    : new List<IGH_DocumentObject> { unit.Source };
                foreach (var member in members)
                {
                    if (member == null) continue;
                    foreach (var upstream in UpstreamObjects(member))
                    {
                        if (upstream == null) continue;
                        Unit found = null;
                        if (byObject.TryGetValue(upstream, out var direct))
                            found = direct;
                        else if (byInner.TryGetValue(upstream, out var grouped))
                            found = grouped;
                        if (found == null || ReferenceEquals(found, unit)) continue;
                        if (seen.Add(found)) sources.Add(found);
                    }
                }
                result[unit] = sources;
            }
            return result;
        }

        private static IEnumerable<IGH_DocumentObject> UpstreamObjects(
            IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
            {
                foreach (var input in component.Params.Input)
                {
                    if (input == null) continue;
                    foreach (var source in input.Sources)
                    {
                        var top = TopLevel(source);
                        if (top != null) yield return top;
                    }
                }
                yield break;
            }
            if (obj is IGH_Param parameter)
            {
                foreach (var source in parameter.Sources)
                {
                    var top = TopLevel(source);
                    if (top != null) yield return top;
                }
            }
        }

        private static IGH_DocumentObject TopLevel(IGH_Param param)
        {
            try
            {
                return param?.Attributes?.GetTopLevel?.DocObject ?? param;
            }
            catch
            {
                return param;
            }
        }

        private static Dictionary<Unit, int> ComputeLevels(List<Unit> units,
            Dictionary<Unit, List<Unit>> dependencies)
        {
            var levels = new Dictionary<Unit, int>();
            var visiting = new HashSet<Unit>();

            int Depth(Unit unit)
            {
                if (levels.TryGetValue(unit, out int value)) return value;
                if (!visiting.Add(unit)) return 0;
                int depth = 0;
                if (dependencies.TryGetValue(unit, out var sources))
                {
                    foreach (var source in sources)
                        depth = Math.Max(depth, Depth(source) + 1);
                }
                visiting.Remove(unit);
                levels[unit] = depth;
                return depth;
            }

            foreach (var unit in units) Depth(unit);
            return levels;
        }

        // ----------------------------------------------------------------
        // Placement
        // ----------------------------------------------------------------

        private static void ArrangeStacked(GH_Document document,
            List<List<Unit>> columns, float[] columnPivots, RectangleF origin,
            ArrangeMode mode, float spacingY)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                var column = columns[i];
                if (column.Count == 0) continue;

                // TravelingLight orders each column by the row of the ports
                // feeding it, which keeps wires from crossing.
                var ordered = i == 0
                    ? column.OrderBy(unit => unit.PivotY).ToList()
                    : column.OrderBy(unit => UpstreamRow(unit)).ThenBy(unit =>
                        unit.PivotY).ToList();

                float total = ordered.Sum(unit => unit.Height) +
                              spacingY * (ordered.Count - 1);
                float top = mode == ArrangeMode.AlignTop
                    ? origin.Top
                    : mode == ArrangeMode.AlignBottom
                        ? origin.Bottom - total
                        : origin.Top + (origin.Height - total) / 2f;

                float cursor = top;
                foreach (var unit in ordered)
                {
                    Place(unit, columnPivots[i], cursor + unit.Height / 2f);
                    cursor += unit.Height + spacingY;
                }
            }
        }

        private static float UpstreamRow(Unit unit)
        {
            try
            {
                var rows = new List<float>();
                var members = unit.IsGroup
                    ? unit.Inner
                    : new List<IGH_DocumentObject> { unit.Source };
                foreach (var member in members)
                {
                    foreach (var input in Inputs(member))
                    {
                        if (input == null) continue;
                        foreach (var source in input.Sources)
                        {
                            var grip = SnapCache.OutputGrip(source);
                            if (!float.IsNaN(grip.Y)) rows.Add(grip.Y);
                        }
                    }
                }
                return rows.Count > 0 ? rows.Min() : float.MaxValue;
            }
            catch
            {
                return float.MaxValue;
            }
        }

        /// <summary>
        /// Input aligned mode: each battery is moved so its average connected
        /// input row matches the average output row of its sources.
        /// </summary>
        private static void ArrangeByInput(GH_Document document,
            List<List<Unit>> columns, float[] columnPivots,
            Dictionary<Unit, List<Unit>> dependencies, RectangleF origin,
            float spacingY)
        {
            var first = columns[0].OrderBy(unit => unit.PivotY).ToList();
            float cursor = first[0].PivotY;
            foreach (var unit in first)
            {
                Place(unit, columnPivots[0], cursor);
                cursor += unit.Height / 2f + spacingY + unit.Height / 2f;
            }
            TrySolve(document);
            Invalidate();
            float topLimit = first[0].PivotY - first[0].Height / 2f;

            for (int i = 1; i < columns.Count; i++)
            {
                var column = columns[i];
                var desired = new Dictionary<Unit, float>();
                foreach (var unit in column)
                {
                    var rows = new List<float>();
                    var members = unit.IsGroup
                        ? unit.Inner
                        : new List<IGH_DocumentObject> { unit.Source };
                    foreach (var member in members)
                    {
                        foreach (var input in Inputs(member))
                        {
                            if (input == null) continue;
                            foreach (var source in input.Sources)
                            {
                                var top = TopLevel(source);
                                if (top == null) continue;
                                if (!dependencies[unit].Any(dep =>
                                        DependsOn(dep, top))) continue;
                                rows.Add(SnapCache.OutputGrip(source).Y);
                            }
                        }
                    }
                    desired[unit] = rows.Count > 0
                        ? rows.Average()
                        : unit.PivotY;
                }

                var ordered = column.OrderBy(unit => desired[unit]).ToList();
                float previous = float.MinValue;
                for (int index = 0; index < ordered.Count; index++)
                {
                    var unit = ordered[index];
                    float wanted = desired[unit];
                    if (index == 0)
                    {
                        wanted = Math.Max(wanted, topLimit + unit.Height / 2f);
                    }
                    else
                    {
                        float minimum = previous +
                                        ordered[index - 1].Height / 2f +
                                        spacingY + unit.Height / 2f;
                        if (wanted < minimum) wanted = minimum;
                    }
                    Place(unit, columnPivots[i], wanted);
                    previous = wanted;
                }
                TrySolve(document);
                Invalidate();
            }
        }

        private static bool DependsOn(Unit unit, IGH_DocumentObject obj)
        {
            var members = unit.IsGroup
                ? unit.Inner
                : new List<IGH_DocumentObject> { unit.Source };
            return members.Contains(obj);
        }

        private static IEnumerable<IGH_Param> Inputs(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component) return component.Params.Input;
            if (obj is IGH_Param param)
                return new[] { param };
            return Array.Empty<IGH_Param>();
        }

        private static void Place(Unit unit, float pivotX, float pivotY)
        {
            if (unit == null || unit.Width <= 0f || unit.Height <= 0f) return;
            float deltaX = pivotX - unit.PivotX;
            float deltaY = pivotY - unit.PivotY;
            if (Math.Abs(deltaX) < 0.01f && Math.Abs(deltaY) < 0.01f) return;

            if (unit.IsGroup)
            {
                foreach (var inner in unit.Inner)
                {
                    if (inner?.Attributes == null) continue;
                    var pivot = inner.Attributes.Pivot;
                    inner.Attributes.Pivot = new PointF(pivot.X + deltaX,
                        pivot.Y + deltaY);
                    inner.Attributes.ExpireLayout();
                    inner.Attributes.PerformLayout();
                }
                var bounds = unit.Group.Attributes.Bounds;
                unit.Group.Attributes.Bounds = new RectangleF(
                    bounds.X + deltaX, bounds.Y + deltaY,
                    bounds.Width, bounds.Height);
                unit.Group.Attributes.ExpireLayout();
                unit.Group.Attributes.PerformLayout();
                unit.Bounds = new RectangleF(unit.Bounds.X + deltaX,
                    unit.Bounds.Y + deltaY, unit.Bounds.Width,
                    unit.Bounds.Height);
                return;
            }

            var target = unit.Source;
            if (target?.Attributes == null) return;
            // Place by bounds rather than by pivot so that batteries with an
            // unusual attribute origin still land exactly on the column.
            for (int pass = 0; pass < 2; pass++)
            {
                var box = target.Attributes.Bounds;
                if (box.Width <= 0f || box.Height <= 0f) return;
                float dx = pivotX - (box.Left + box.Width / 2f);
                float dy = pivotY - (box.Top + box.Height / 2f);
                if (Math.Abs(dx) < 0.01f && Math.Abs(dy) < 0.01f) break;
                var pivot = target.Attributes.Pivot;
                target.Attributes.Pivot = new PointF(pivot.X + dx, pivot.Y + dy);
                target.Attributes.ExpireLayout();
                target.Attributes.PerformLayout();
            }
            unit.Bounds = target.Attributes.Bounds;
        }

        private static void RecordPivots(GH_Document document,
            IEnumerable<Unit> units, string name)
        {
            var objects = new List<IGH_DocumentObject>();
            foreach (var unit in units)
            {
                if (unit.IsGroup)
                {
                    objects.Add(unit.Group);
                    objects.AddRange(unit.Inner);
                }
                else if (unit.Source != null)
                {
                    objects.Add(unit.Source);
                }
            }
            try
            {
                document.UndoUtil.RecordPivotEvent(name, objects.Distinct());
            }
            catch
            {
            }
        }

        private static void TrySolve(GH_Document document)
        {
            try { document.NewSolution(false); } catch { }
        }

        private static void Invalidate()
        {
            try
            {
                var canvas = Grasshopper.Instances.ActiveCanvas;
                canvas?.Invalidate();
            }
            catch
            {
            }
        }
    }
}
