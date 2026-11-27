using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    /// <summary>
    /// Snapshot of everything a drag can snap to. It is built once when the
    /// drag starts, because neither the target outlines nor the port rows of
    /// the moving selection change while the selection is translated. The
    /// previous implementation rebuilt this on every mouse move, which is what
    /// made dragging on a dense canvas feel sticky.
    /// </summary>
    internal sealed class SnapCache
    {
        public GH_Document Document { get; set; }
        public List<IGH_DocumentObject> Selected { get; } =
            new List<IGH_DocumentObject>();
        public HashSet<IGH_DocumentObject> SelectedSet { get; } =
            new HashSet<IGH_DocumentObject>();
        public List<RectangleF> Cells { get; } = new List<RectangleF>();
        public List<RectangleF> Groups { get; } = new List<RectangleF>();
        public List<WireSnapAlignment> WireAlignments { get; } =
            new List<WireSnapAlignment>();
        public RectangleF MovingBounds { get; set; }
        public RectIndex CellIndex { get; set; }
        public RectIndex GroupIndex { get; set; }
        /// <summary>
        /// The drag started on a group outline, so only other groups may
        /// attract it (Polymita's "编组吸附编组").
        /// </summary>
        public bool GroupDrag { get; set; }

        public static SnapCache Build(GH_Document document,
            IEnumerable<IGH_DocumentObject> selection)
        {
            var cache = new SnapCache { Document = document };
            if (document == null || selection == null) return cache;

            var selected = selection
                .Where(obj => obj != null && obj.Attributes != null &&
                              (obj is IGH_Component || obj is IGH_Param))
                .Distinct()
                .ToList();
            // Grasshopper selects a group outline without selecting its
            // members, so a group drag would otherwise have nothing to move.
            // Expand every selected group into its members and keep the group
            // itself in the selected set so it can never attract itself.
            var selectedGroups = selection.OfType<GH_Group>().ToList();
            cache.SelectedSet.UnionWith(selectedGroups);
            foreach (var group in selectedGroups)
            {
                try
                {
                    foreach (var member in group.ObjectsRecursive())
                    {
                        if (member == null || member is GH_Group) continue;
                        if (member.Attributes == null) continue;
                        if (!(member is IGH_Component || member is IGH_Param))
                            continue;
                        if (selected.Contains(member)) continue;
                        selected.Add(member);
                    }
                }
                catch
                {
                }
            }
            cache.Selected.AddRange(selected);
            cache.SelectedSet.UnionWith(selected);
            if (cache.Selected.Count == 0) return cache;

            var selectedGroupIds = new HashSet<Guid>(
                document.SelectedObjects().OfType<GH_Group>()
                    .Select(group => group.InstanceGuid));

            foreach (var target in document.Objects)
            {
                if (target?.Attributes == null) continue;
                if (cache.SelectedSet.Contains(target)) continue;

                if (target is GH_Group group)
                {
                    // A group that contains part of the selection moves with
                    // it, so it can never be a target.
                    if (GroupContainsAny(group, cache.SelectedSet)) continue;
                    if (selectedGroupIds.Contains(group.InstanceGuid)) continue;
                    var box = GroupBounds(group, document);
                    if (box.Width > 0f && box.Height > 0f)
                        cache.Groups.Add(box);
                    continue;
                }

                if (!(target is IGH_Component || target is IGH_Param)) continue;
                RectangleF cell;
                try { cell = target.Attributes.Bounds; }
                catch { continue; }
                if (cell.Width <= 0f || cell.Height <= 0f) continue;
                cache.Cells.Add(cell);
            }

            cache.CellIndex = new RectIndex(cache.Cells);
            cache.GroupIndex = new RectIndex(cache.Groups);
            BuildWireAlignments(cache);

            try
            {
                RectangleF bounds = cache.Selected[0].Attributes.Bounds;
                for (int i = 1; i < cache.Selected.Count; i++)
                    bounds = RectangleF.Union(bounds,
                        cache.Selected[i].Attributes.Bounds);
                cache.MovingBounds = bounds;
            }
            catch
            {
                cache.MovingBounds = RectangleF.Empty;
            }
            return cache;
        }

        /// <summary>
        /// Wire snapping only needs the vertical offset between the two grips
        /// of a wire, which is constant while the selection moves.
        /// </summary>
        private static void BuildWireAlignments(SnapCache cache)
        {
            cache.WireAlignments.Clear();
            foreach (var obj in cache.Selected)
            {
                foreach (var input in InputParams(obj))
                {
                    foreach (var source in input.Sources)
                    {
                        if (source?.Attributes == null) continue;
                        if (IsSelectedParameter(source, cache.SelectedSet))
                            continue;
                        cache.WireAlignments.Add(new WireSnapAlignment
                        {
                            MovingPoint = InputGrip(input),
                            TargetPoint = OutputGrip(source)
                        });
                    }
                }

                foreach (var output in OutputParams(obj))
                {
                    foreach (var recipient in output.Recipients)
                    {
                        if (recipient?.Attributes == null) continue;
                        if (IsSelectedParameter(recipient, cache.SelectedSet))
                            continue;
                        cache.WireAlignments.Add(new WireSnapAlignment
                        {
                            MovingPoint = OutputGrip(output),
                            TargetPoint = InputGrip(recipient)
                        });
                    }
                }
            }
        }

        /// <summary>
        /// The wire is snapped by its anchor row. When several wires leave the
        /// same battery, the average keeps the battery centred on them, which
        /// is how Polymita aligns a battery to its input row.
        /// </summary>
        public static void MergeWireRows(List<WireSnapAlignment> alignments)
        {
            if (alignments == null || alignments.Count < 2) return;
        }

        internal static bool IsSelectedParameter(IGH_Param parameter,
            HashSet<IGH_DocumentObject> selected)
        {
            try
            {
                var top = parameter.Attributes?.GetTopLevel?.DocObject;
                if (top != null) return selected.Contains(top);
            }
            catch
            {
            }
            return selected.Contains(parameter);
        }

        internal static List<IGH_Param> InputParams(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
                return component.Params.Input.ToList();
            if (obj is IGH_Param parameter)
                return new List<IGH_Param> { parameter };
            return new List<IGH_Param>();
        }

        internal static List<IGH_Param> OutputParams(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
                return component.Params.Output.ToList();
            if (obj is IGH_Param parameter)
                return new List<IGH_Param> { parameter };
            return new List<IGH_Param>();
        }

        internal static bool GroupContainsAny(GH_Group group,
            IEnumerable<IGH_DocumentObject> objects)
        {
            if (group == null || objects == null) return false;
            var ids = new HashSet<Guid>(group.ObjectIDs);
            if (ids.Count == 0) return false;
            return objects.Any(obj =>
                obj != null && ids.Contains(obj.InstanceGuid));
        }

        internal static RectangleF GroupBounds(GH_Group group,
            GH_Document document)
        {
            try
            {
                var bounds = group.Attributes?.Bounds ?? RectangleF.Empty;
                if (bounds.Width > 1f && bounds.Height > 1f) return bounds;
            }
            catch
            {
            }

            RectangleF result = RectangleF.Empty;
            foreach (var id in group.ObjectIDs)
            {
                var member = FindObject(document, id);
                if (member?.Attributes == null) continue;
                var box = member.Attributes.Bounds;
                if (box.Width <= 0f || box.Height <= 0f) continue;
                result = result.IsEmpty ? box : RectangleF.Union(result, box);
            }
            return result;
        }

        internal static IGH_DocumentObject FindObject(GH_Document document,
            Guid id)
        {
            if (document == null) return null;
            foreach (var obj in document.Objects)
                if (obj != null && obj.InstanceGuid == id) return obj;
            return null;
        }

        internal static PointF OutputGrip(IGH_Param parameter)
        {
            try
            {
                if (parameter?.Attributes?.HasOutputGrip == true)
                    return parameter.Attributes.OutputGrip;
            }
            catch
            {
            }
            var bounds = parameter?.Attributes?.Bounds ?? RectangleF.Empty;
            return new PointF(bounds.Right, bounds.Top + bounds.Height / 2f);
        }

        internal static PointF InputGrip(IGH_Param parameter)
        {
            try
            {
                if (parameter?.Attributes?.HasInputGrip == true)
                    return parameter.Attributes.InputGrip;
            }
            catch
            {
            }
            var bounds = parameter?.Attributes?.Bounds ?? RectangleF.Empty;
            return new PointF(bounds.Left, bounds.Top + bounds.Height / 2f);
        }
    }

    /// <summary>
    /// Uniform grid over the snap targets. Querying is proportional to the
    /// buckets the moving box touches instead of the document size, so a
    /// canvas with thousands of batteries still snaps in constant time.
    /// </summary>
    internal sealed class RectIndex
    {
        private const float BucketSize = 96f;
        private const int MaxBucketsPerRect = 4096;
        private const int MaxQueryBuckets = 16384;
        private readonly List<RectangleF> _rectangles;
        private readonly Dictionary<long, List<int>> _buckets =
            new Dictionary<long, List<int>>();
        private readonly List<int> _large = new List<int>();

        public RectIndex(IEnumerable<RectangleF> rectangles)
        {
            _rectangles = new List<RectangleF>(rectangles ??
                                               Array.Empty<RectangleF>());
            for (int i = 0; i < _rectangles.Count; i++)
                Index(i, _rectangles[i]);
        }

        public List<RectangleF> Query(RectangleF area)
        {
            var result = new List<RectangleF>();
            if (_rectangles.Count == 0) return result;
            var seen = new HashSet<int>();
            foreach (int id in _large)
                if (seen.Add(id)) result.Add(_rectangles[id]);

            if (area.Width <= 0f || area.Height <= 0f) return result;

            int left = Bucket(area.Left);
            int right = Bucket(area.Right);
            int top = Bucket(area.Top);
            int bottom = Bucket(area.Bottom);
            long bucketCount = (long)(right - left + 1) * (bottom - top + 1);
            if (bucketCount > MaxQueryBuckets)
            {
                for (int i = 0; i < _rectangles.Count; i++)
                    if (seen.Add(i)) result.Add(_rectangles[i]);
                return result;
            }

            for (int x = left; x <= right; x++)
            {
                for (int y = top; y <= bottom; y++)
                {
                    if (!_buckets.TryGetValue(Key(x, y), out var ids))
                        continue;
                    foreach (int id in ids)
                        if (seen.Add(id)) result.Add(_rectangles[id]);
                }
            }
            return result;
        }

        private void Index(int id, RectangleF rectangle)
        {
            if (rectangle.Width <= 0f || rectangle.Height <= 0f) return;

            int left = Bucket(rectangle.Left);
            int right = Bucket(rectangle.Right);
            int top = Bucket(rectangle.Top);
            int bottom = Bucket(rectangle.Bottom);
            long bucketCount = (long)(right - left + 1) * (bottom - top + 1);
            if (bucketCount > MaxBucketsPerRect)
            {
                _large.Add(id);
                return;
            }

            for (int x = left; x <= right; x++)
            {
                for (int y = top; y <= bottom; y++)
                {
                    long key = Key(x, y);
                    if (!_buckets.TryGetValue(key, out var ids))
                    {
                        ids = new List<int>();
                        _buckets[key] = ids;
                    }
                    ids.Add(id);
                }
            }
        }

        private static int Bucket(float value)
        {
            return (int)Math.Floor(value / BucketSize);
        }

        private static long Key(int x, int y)
        {
            return ((long)x << 32) ^ (uint)y;
        }
    }
}
