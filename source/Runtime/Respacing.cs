using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper.Kernel;

namespace QuickShelf
{
    /// <summary>
    /// Horizontal re-spacing ported from Polymita.
    ///
    /// Only the X axis is touched. Each battery starts after every battery
    /// that feeds it, a gap wider than four times the spacing is left exactly
    /// as it was (so deliberately spread out parts of a definition are not
    /// compressed), and batteries that share a vertical span are pushed apart
    /// so nothing overlaps. That is the behaviour behind "整理水平间距" and
    /// behind keeping spacing when full names are shown.
    /// </summary>
    internal static class Respacing
    {
        internal static float KeepWider(float spacing)
        {
            return Math.Max(80f, spacing * 4f);
        }

        /// <summary>
        /// Returns the X delta for every object. <paramref name="wires"/> holds
        /// (sourceIndex, targetIndex) pairs into the same list.
        /// </summary>
        internal static float[] Plan(IList<RectangleF> before,
            IList<RectangleF> after, IList<int[]> wires, float spacing,
            float keepWider)
        {
            if (before == null || after == null ||
                before.Count != after.Count)
                throw new ArgumentException("每个物件都需要有前后的范围。");

            int count = before.Count;
            var deltas = new float[count];
            if (count == 0) return deltas;

            var sources = new List<int>[count];
            if (wires != null)
            {
                foreach (var wire in wires)
                {
                    if (wire == null || wire.Length < 2) continue;
                    int source = wire[0];
                    int target = wire[1];
                    if (source < 0 || target < 0 || source >= count ||
                        target >= count || source == target)
                        continue;
                    if (sources[target] == null)
                        sources[target] = new List<int>();
                    if (!sources[target].Contains(source))
                        sources[target].Add(source);
                }
            }

            // Left to right, then top to bottom. Stable so equal boxes keep
            // the caller's order.
            int[] order = Enumerable.Range(0, count)
                .OrderBy(index => before[index].Left)
                .ThenBy(index => before[index].Top)
                .ThenBy(index => index)
                .ToArray();
            var rank = new int[count];
            for (int i = 0; i < count; i++) rank[order[i]] = i;

            var rights = new float[count];
            for (int step = 0; step < count; step++)
            {
                int index = order[step];
                RectangleF box = before[index];
                float wanted = float.NaN;

                if (sources[index] != null)
                {
                    foreach (int source in sources[index])
                    {
                        RectangleF upstream = before[source];
                        if (rank[source] >= step || !LeftOf(upstream, box))
                            continue;
                        float gap = box.Left - upstream.Right;
                        float candidate = rights[source] +
                                          (gap <= keepWider ? spacing : gap);
                        if (float.IsNaN(wanted) || candidate > wanted)
                            wanted = candidate;
                    }
                }

                float target = float.IsNaN(wanted) ? after[index].Left : wanted;

                // Anything to the left that shares a vertical span must not
                // be overlapped, even when there is no wire between them.
                var blockers = new List<int>();
                for (int previous = step - 1; previous >= 0; previous--)
                {
                    RectangleF other = before[order[previous]];
                    // Polymita only treats a battery as "left of" another
                    // when the overlap is smaller than half its width. That
                    // guard is there to keep stacked batteries in one column,
                    // but it also let two batteries that overlap almost
                    // completely slide through untouched, which is why the
                    // horizontal spacing command appeared to do nothing.
                    if (Shared(other, box) > 0.5f &&
                        (LeftOf(other, box) || Overlaps(other, box)))
                        blockers.Add(previous);
                }

                for (int b = 0; b < blockers.Count; b++)
                {
                    int otherIndex = order[blockers[b]];
                    float top = Math.Max(before[otherIndex].Top, box.Top);
                    float bottom = Math.Min(before[otherIndex].Bottom, box.Bottom);
                    var covered = new List<float[]>();
                    for (int m = 0; m < b; m++)
                    {
                        RectangleF earlier = before[order[blockers[m]]];
                        float spanTop = Math.Max(earlier.Top, top);
                        float spanBottom = Math.Min(earlier.Bottom, bottom);
                        if (spanBottom - spanTop > 0.5f)
                            covered.Add(new[] { spanTop, spanBottom });
                    }
                    if (Covers(covered, top, bottom)) continue;

                    float gap = box.Left - before[otherIndex].Right;
                    float candidate = rights[otherIndex] +
                                      (gap < 0f
                                          ? spacing
                                          : Math.Min(gap, spacing));
                    if (candidate > target) target = candidate;
                }

                deltas[index] = target - after[index].Left;
                rights[index] = after[index].Right + deltas[index];
            }
            return deltas;
        }

        private static bool LeftOf(RectangleF a, RectangleF b)
        {
            if (a.Left + a.Width / 2f < b.Left + b.Width / 2f)
                return a.Right - b.Left < 0.5f * Math.Min(a.Width, b.Width);
            return false;
        }

        private static bool Overlaps(RectangleF a, RectangleF b)
        {
            return a.Left < b.Right - 0.5f && b.Left < a.Right - 0.5f;
        }

        private static bool Covers(List<float[]> spans, float top, float bottom)
        {
            float cursor = top;
            foreach (var span in spans.OrderBy(item => item[0]))
            {
                if (span[0] > cursor + 0.5f) return false;
                cursor = Math.Max(cursor, span[1]);
            }
            return cursor >= bottom - 0.5f;
        }

        private static float Shared(RectangleF a, RectangleF b)
        {
            return Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        }

        /// <summary>
        /// Wires the plan needs, expressed as indices into
        /// <paramref name="objects"/>.
        /// </summary>
        internal static List<int[]> Wires(IList<IGH_DocumentObject> objects,
            IDictionary<IGH_DocumentObject, int> index)
        {
            var result = new List<int[]>();
            for (int i = 0; i < objects.Count; i++)
            {
                var obj = objects[i];
                foreach (var input in SnapCache.InputParams(obj))
                {
                    if (input == null) continue;
                    foreach (var source in input.Sources)
                    {
                        if (source == null) continue;
                        IGH_DocumentObject top;
                        try
                        {
                            top = source.Attributes?.GetTopLevel?.DocObject ??
                                  source;
                        }
                        catch
                        {
                            top = source;
                        }
                        if (top == null) continue;
                        if (index.TryGetValue(top, out int sourceIndex) &&
                            sourceIndex != i)
                            result.Add(new[] { sourceIndex, i });
                    }
                }
            }
            return result;
        }
    }
}
