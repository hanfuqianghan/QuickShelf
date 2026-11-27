using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    internal enum AlignMode
    {
        Left,
        CenterHorizontal,
        Right,
        Top,
        CenterVertical,
        Bottom,
        DistributeHorizontal,
        DistributeVertical
    }

    internal enum ArrangeMode
    {
        AlignTop,
        AlignMiddle,
        AlignBottom,
        AlignInput
    }

    internal static class CanvasTools
    {
        public static void Align(AlignMode mode)
        {
            AlignDocument(Instances.ActiveCanvas?.Document, mode);
        }

        internal static bool AlignDocument(GH_Document document, AlignMode mode)
        {
            if (document == null) return false;

            var objects = Movable(document.SelectedObjects());
            if (objects.Count < 2)
            {
                Host.Toast("请先选择至少两个组件或参数。");
                return false;
            }
            RefreshLayouts(objects);

            var bounds = objects.ToDictionary(obj => obj, BoundsOf);
            var valid = objects.Where(obj => bounds[obj].Width > 0f &&
                                             bounds[obj].Height > 0f).ToList();
            if (valid.Count < 2)
            {
                Host.Toast("所选对象没有可对齐的边界。");
                return false;
            }

            if (mode == AlignMode.DistributeHorizontal ||
                mode == AlignMode.DistributeVertical)
            {
                return Distribute(document, valid, bounds,
                    mode == AlignMode.DistributeHorizontal);
            }

            float left = valid.Min(obj => bounds[obj].Left);
            float right = valid.Max(obj => bounds[obj].Right);
            float top = valid.Min(obj => bounds[obj].Top);
            float bottom = valid.Max(obj => bounds[obj].Bottom);
            float centerX = (left + right) / 2f;
            float centerY = (top + bottom) / 2f;

            RecordPivots(document, valid, "QuickShelf 对齐");
            foreach (var obj in valid)
            {
                var box = bounds[obj];
                float? wantedLeft = null;
                float? wantedTop = null;
                switch (mode)
                {
                    case AlignMode.Left:
                        wantedLeft = left;
                        break;
                    case AlignMode.CenterHorizontal:
                        wantedLeft = centerX - box.Width / 2f;
                        break;
                    case AlignMode.Right:
                        wantedLeft = right - box.Width;
                        break;
                    case AlignMode.Top:
                        wantedTop = top;
                        break;
                    case AlignMode.CenterVertical:
                        wantedTop = centerY - box.Height / 2f;
                        break;
                    case AlignMode.Bottom:
                        wantedTop = bottom - box.Height;
                        break;
                }
                PlaceAt(obj, wantedLeft, wantedTop);
            }
            Finish(document, "已对齐 " + valid.Count + " 个对象。");
            return true;
        }

        private static bool Distribute(GH_Document document,
            IList<IGH_DocumentObject> objects,
            IDictionary<IGH_DocumentObject, RectangleF> bounds, bool horizontal)
        {
            if (objects.Count < 3)
            {
                Host.Toast("分布至少需要三个对象。");
                return false;
            }

            var ordered = objects
                .OrderBy(obj => horizontal
                    ? bounds[obj].Left + bounds[obj].Width / 2f
                    : bounds[obj].Top + bounds[obj].Height / 2f)
                .ToList();
            RefreshLayouts(ordered);
            var first = bounds[ordered[0]];
            var last = bounds[ordered[ordered.Count - 1]];
            float span = horizontal
                ? last.Right - first.Left
                : last.Bottom - first.Top;
            float total = ordered.Sum(obj => horizontal
                ? bounds[obj].Width
                : bounds[obj].Height);
            float gap = (span - total) / (ordered.Count - 1);

            RecordPivots(document, ordered, "QuickShelf 分布");
            float cursor = horizontal ? first.Left : first.Top;
            for (int i = 0; i < ordered.Count; i++)
            {
                var obj = ordered[i];
                var box = bounds[obj];
                if (i > 0 && i < ordered.Count - 1)
                {
                    PlaceAt(obj, horizontal ? cursor : (float?)null,
                        horizontal ? (float?)null : cursor);
                }
                cursor += (horizontal ? box.Width : box.Height) + gap;
            }
            Finish(document, horizontal
                ? "已水平分布 " + ordered.Count + " 个对象。"
                : "已垂直分布 " + ordered.Count + " 个对象。");
            return true;
        }

        public static void Arrange(ArrangeMode mode, bool includeGroupMembers)
        {
            ArrangeDocument(Instances.ActiveCanvas?.Document, mode, includeGroupMembers);
        }

        internal static bool ArrangeDocument(GH_Document document, ArrangeMode mode,
            bool includeGroupMembers)
        {
            if (document == null) return false;
            return CanvasArrange.Run(document, mode, includeGroupMembers);
        }

        public static void TidySpacing()
        {
            TidySpacing(Instances.ActiveCanvas?.Document);
        }

        /// <summary>
        /// Polymita's "显示全名" behaviour: switching Grasshopper's full names
        /// on or off changes every battery's width, so the definition has to
        /// be re-spaced or the columns overlap. Only the X axis moves, the
        /// connected gap is preserved and deliberately wide gaps are left
        /// alone, which is the same rule as 整理水平间距.
        /// </summary>
        public static void ToggleFullNames()
        {
            var document = Instances.ActiveCanvas?.Document;
            if (document == null)
            {
                Host.Toast("请先打开 Grasshopper 定义。");
                return;
            }
            ToggleFullNames(document, SettingsStore.Current
                .ShowFullNamesKeepSpacing);
        }

        internal static bool ToggleFullNames(GH_Document document,
            bool respace)
        {
            if (document == null) return false;
            bool enable = !CentralSettings.CanvasFullNames;
            var objects = document.Objects
                .Where(obj => obj?.Attributes != null && !(obj is GH_Group) &&
                              !(obj is GH_Markup))
                .ToList();
            RefreshLayouts(objects);
            var before = objects.Select(BoundsOf).ToList();

            try
            {
                CentralSettings.CanvasFullNames = enable;
                if (enable) document.ConvertNickNamesToFullNames();
                else document.ConvertFullNamesToNickNames();
            }
            catch (Exception ex)
            {
                Host.Toast("切换显示全名失败：" + ex.GetBaseException().Message);
                return false;
            }

            RefreshLayouts(objects);
            var after = objects.Select(BoundsOf).ToList();
            if (respace)
            {
                var index = new Dictionary<IGH_DocumentObject, int>();
                for (int i = 0; i < objects.Count; i++) index[objects[i]] = i;
                float spacing = Math.Max(4f,
                    SettingsStore.Current.NameSpacing);
                var wires = Respacing.Wires(objects, index);
                var deltas = Respacing.Plan(before, after, wires, spacing,
                    Respacing.KeepWider(spacing));
                RecordPivots(document, objects, enable
                    ? "QuickShelf 显示全名"
                    : "QuickShelf 显示简称");
                int moved = 0;
                for (int i = 0; i < objects.Count; i++)
                {
                    float delta = deltas[i];
                    if (float.IsNaN(delta) || float.IsInfinity(delta) ||
                        Math.Abs(delta) < 0.01f)
                        continue;
                    var pivot = objects[i].Attributes.Pivot;
                    SetPivot(objects[i], new PointF(pivot.X + delta, pivot.Y));
                    moved++;
                }
                Finish(document, (enable ? "已显示全名" : "已显示简称") +
                    (moved > 0 ? "，并调整了 " + moved + " 个电池的间距。"
                               : "。"));
                return true;
            }

            Finish(document, enable ? "已显示全名。" : "已显示简称。");
            return true;
        }

        internal static bool TidySpacing(GH_Document document)
        {
            if (document == null) return false;
            var selected = ResolveObjects(document);
            if (selected.Count == 0)
            {
                Host.Toast("请先选择要整理水平间距的电池或参数。");
                return false;
            }

            RefreshLayouts(selected);
            var settings = SettingsStore.Current;
            float spacing = Math.Max(4, settings.ShowFullNamesKeepSpacing
                ? settings.NameSpacing
                : settings.LayoutXSpacing);

            var valid = selected.Where(obj => obj?.Attributes != null)
                .Where(obj => BoundsOf(obj).Width > 0f &&
                              BoundsOf(obj).Height > 0f)
                .ToList();
            if (valid.Count < 2)
            {
                Host.Toast("请先选择至少两个可整理的电池或参数。");
                return false;
            }

            var index = new Dictionary<IGH_DocumentObject, int>();
            for (int i = 0; i < valid.Count; i++) index[valid[i]] = i;
            var before = valid.Select(BoundsOf).ToList();
            var after = valid.Select(BoundsOf).ToList();
            var wires = Respacing.Wires(valid, index);
            var deltas = Respacing.Plan(before, after, wires, spacing,
                Respacing.KeepWider(spacing));

            RecordPivots(document, valid, "QuickShelf 整理水平间距");
            int moved = 0;
            for (int i = 0; i < valid.Count; i++)
            {
                float delta = deltas[i];
                if (float.IsNaN(delta) || float.IsInfinity(delta) ||
                    Math.Abs(delta) < 0.01f)
                    continue;
                var pivot = valid[i].Attributes.Pivot;
                valid[i].Attributes.Pivot = new PointF(pivot.X + delta,
                    pivot.Y);
                valid[i].Attributes.ExpireLayout();
                valid[i].Attributes.PerformLayout();
                moved++;
            }

            Finish(document, moved > 0
                ? "已整理 " + moved + " 个电池的整体水平间距。"
                : "无需整理，水平间距已经正确。");
            return true;
        }

        private static List<IGH_DocumentObject> ResolveObjects(GH_Document document)
        {
            if (document == null) return new List<IGH_DocumentObject>();
            var selected = Movable(document.SelectedObjects());
            return selected.Count > 0
                ? selected
                : document.Objects.Where(obj => obj != null &&
                                                (obj is IGH_Component || obj is IGH_Param) &&
                                                obj.Attributes != null)
                    .Distinct()
                    .ToList();
        }

        private static List<IGH_DocumentObject> ArrangeSelection(GH_Document document,
            bool includeGroupMembers)
        {
            var selected = document.SelectedObjects()?.ToList() ??
                           new List<IGH_DocumentObject>();
            if (selected.Count == 0)
                selected = document.Objects.ToList();

            var movable = Movable(selected);
            var groups = selected.OfType<GH_Group>().ToList();
            if (includeGroupMembers && groups.Count > 0)
            {
                foreach (var group in groups)
                {
                    foreach (var id in group.ObjectIDs)
                    {
                        var obj = FindObject(document, id);
                        if (obj != null) movable.Add(obj);
                    }
                }
            }
            movable = movable.Where(obj => obj != null && obj.Attributes != null)
                .Distinct()
                .ToList();

            if (!includeGroupMembers)
            {
                var grouped = new HashSet<Guid>(document.Objects.OfType<GH_Group>()
                    .SelectMany(group => group.ObjectIDs));
                movable = movable.Where(obj => !grouped.Contains(obj.InstanceGuid))
                    .ToList();
            }
            return movable;
        }

        private static Dictionary<IGH_DocumentObject, List<IGH_DocumentObject>>
            BuildDependencies(IEnumerable<IGH_DocumentObject> objects)
        {
            var result = new Dictionary<IGH_DocumentObject, List<IGH_DocumentObject>>();
            foreach (var obj in objects.Distinct())
            {
                var deps = new List<IGH_DocumentObject>();
                foreach (var input in InputParams(obj))
                {
                    if (input == null) continue;
                    foreach (var source in input.Sources)
                    {
                        var top = TopLevel(source);
                        if (top == null || top.Attributes == null ||
                            ReferenceEquals(top, obj)) continue;
                        if (!deps.Contains(top)) deps.Add(top);
                    }
                }
                result[obj] = deps;
            }
            return result;
        }

        private static Dictionary<IGH_DocumentObject, int> BuildLayers(
            IEnumerable<IGH_DocumentObject> objects,
            IDictionary<IGH_DocumentObject, List<IGH_DocumentObject>> dependencies)
        {
            var ordered = objects.Distinct().ToList();
            var set = new HashSet<IGH_DocumentObject>(ordered);
            var memo = new Dictionary<IGH_DocumentObject, int>();
            var visiting = new HashSet<IGH_DocumentObject>();

            int Depth(IGH_DocumentObject obj)
            {
                if (memo.TryGetValue(obj, out int value)) return value;
                if (!visiting.Add(obj)) return 0;
                int depth = 0;
                if (dependencies.TryGetValue(obj, out var sources))
                {
                    foreach (var source in sources)
                    {
                        if (!set.Contains(source)) continue;
                        depth = Math.Max(depth, Depth(source) + 1);
                    }
                }
                visiting.Remove(obj);
                memo[obj] = depth;
                return depth;
            }

            foreach (var obj in ordered) Depth(obj);
            return memo;
        }

        private static List<IGH_DocumentObject> TopologicalOrder(
            IEnumerable<IGH_DocumentObject> objects,
            IDictionary<IGH_DocumentObject, List<IGH_DocumentObject>> dependencies,
            HashSet<IGH_DocumentObject> set)
        {
            var result = new List<IGH_DocumentObject>();
            var visited = new HashSet<IGH_DocumentObject>();
            var visiting = new HashSet<IGH_DocumentObject>();
            void Visit(IGH_DocumentObject obj)
            {
                if (obj == null || !set.Contains(obj) || !visited.Add(obj)) return;
                if (!visiting.Add(obj)) return;
                if (dependencies.TryGetValue(obj, out var sources))
                {
                    foreach (var source in sources
                                 .Where(source => source != null)
                                 .OrderBy(source => BoundsOf(source).Left)
                                 .ThenBy(source => BoundsOf(source).Top))
                        Visit(source);
                }
                visiting.Remove(obj);
                result.Add(obj);
            }

            foreach (var obj in objects.Where(obj => obj != null)
                         .OrderBy(obj => BoundsOf(obj).Left)
                         .ThenBy(obj => BoundsOf(obj).Top))
                Visit(obj);
            return result;
        }

        public static bool InsertRelays()
        {
            return InsertRelays(Instances.ActiveCanvas?.Document);
        }

        internal static bool InsertRelays(GH_Document document)
        {
            if (document == null) return false;

            var selected = document.SelectedObjects();
            if (selected == null || selected.Count == 0)
            {
                Host.Toast("请先选择要整理连线的组件。");
                return false;
            }

            var targets = new List<IGH_Param>();
            foreach (var obj in selected)
            {
                if (obj is IGH_Component component)
                    targets.AddRange(component.Params.Input);
                else if (obj is IGH_Param param)
                    targets.Add(param);
            }
            targets = targets.Where(param => param != null &&
                                             param.SourceCount > 0)
                .Distinct().ToList();
            if (targets.Count == 0)
            {
                Host.Toast("所选对象没有可插入中继器的输入连线。");
                return false;
            }

            int inserted = 0;
            int offset = 0;
            foreach (var target in targets)
            {
                var sources = target.Sources.Where(source => source != null)
                    .ToList();
                foreach (var source in sources)
                {
                    if (source is GH_Relay || target is GH_Relay) continue;
                    PointF from = OutputGrip(source);
                    PointF to = InputGrip(target);
                    var mid = new PointF((from.X + to.X) / 2f,
                        (from.Y + to.Y) / 2f);
                    mid.Y += (offset % 3) * 16f;
                    offset++;

                    var relay = new GH_Relay();
                    try { relay.CreateAttributes(); } catch { }
                    var size = relay.Attributes?.Bounds.Size ?? new SizeF(24f, 24f);
                    if (size.Width <= 0f) size.Width = 24f;
                    if (size.Height <= 0f) size.Height = 24f;
                    if (relay.Attributes != null)
                        relay.Attributes.Pivot = new PointF(mid.X - size.Width / 2f,
                            mid.Y - size.Height / 2f);

                    try
                    {
                        document.UndoUtil.RecordAddObjectEvent(
                            "QuickShelf 插入中继器", relay);
                        document.UndoUtil.RecordWireEvent(
                            "QuickShelf 插入中继器",
                            new IGH_Param[] { source, target });
                        document.AddObject(relay, false, document.ObjectCount);
                        target.RemoveSource(source);
                        relay.AddSource(source);
                        target.AddSource(relay);
                        relay.ExpireSolution(true);
                        target.ExpireSolution(true);
                        inserted++;
                    }
                    catch (Exception ex)
                    {
                        try
                        {
                            if (target.Sources.Contains(relay))
                                target.RemoveSource(relay);
                            if (!target.Sources.Contains(source))
                                target.AddSource(source);
                            document.RemoveObject(relay, false);
                        }
                        catch
                        {
                        }
                        Host.Toast("插入中继器失败：" + ex.Message);
                    }
                }
            }

            if (inserted == 0)
            {
                Host.Toast("没有插入新的中继器。");
                return false;
            }
            document.NewSolution(false);
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Host.Toast("已插入 " + inserted + " 个中继器。");
            return true;
        }

        public static void SelectSameType()
        {
            SelectSameType(Instances.ActiveCanvas?.Document);
        }

        internal static bool SelectSameType(GH_Document document)
        {
            if (document == null) return false;
            var selected = document.SelectedObjects()
                .Where(obj => obj?.Attributes != null)
                .ToList();
            if (selected.Count == 0)
            {
                Host.Toast("请先选择至少一个组件。");
                return false;
            }

            var keys = new HashSet<string>(selected.Select(TypeKey));
            int count = 0;
            foreach (var obj in document.Objects)
            {
                if (obj?.Attributes == null) continue;
                bool match = (obj is IGH_Component || obj is IGH_Param) &&
                             keys.Contains(TypeKey(obj));
                obj.Attributes.Selected = match;
                if (match) count++;
            }
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Host.Toast("已选择 " + count + " 个同类对象。");
            return count > 0;
        }

        public static void SelectConnected()
        {
            SelectConnected(Instances.ActiveCanvas?.Document);
        }

        internal static bool SelectConnected(GH_Document document)
        {
            if (document == null) return false;
            var seed = document.SelectedObjects()
                .Where(obj => obj?.Attributes != null)
                .ToList();
            if (seed.Count == 0)
            {
                Host.Toast("请先选择组件、参数或组。");
                return false;
            }

            var found = new HashSet<IGH_DocumentObject>(seed);
            var queue = new Queue<IGH_DocumentObject>(seed);
            while (queue.Count > 0)
                AddConnected(document, queue.Dequeue(), found, queue);

            foreach (var obj in document.Objects)
            {
                if (obj?.Attributes == null) continue;
                obj.Attributes.Selected = found.Contains(obj);
            }
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Host.Toast("已选择 " + found.Count + " 个相连对象。");
            return found.Count > seed.Count;
        }

        public static bool AddParams(bool upstream)
        {
            return AddParams(Instances.ActiveCanvas?.Document, upstream);
        }

        internal static bool AddParams(GH_Document document, bool upstream)
        {
            if (document == null) return false;
            var selected = document.SelectedObjects()
                .Where(obj => obj is IGH_Component || obj is IGH_Param)
                .Where(obj => obj?.Attributes != null)
                .ToList();
            if (selected.Count == 0)
            {
                Host.Toast("请先选择组件或参数。");
                return false;
            }

            var wires = new List<(IGH_Param From, IGH_Param To)>();
            foreach (var obj in selected)
            {
                if (upstream)
                {
                    foreach (var input in InputParams(obj))
                        foreach (var source in input.Sources.Where(s => s != null))
                            wires.Add((source, input));
                }
                else
                {
                    foreach (var output in OutputParams(obj))
                        foreach (var recipient in output.Recipients.Where(r => r != null))
                            wires.Add((output, recipient));
                }
            }
            wires = wires.Distinct().ToList();
            if (wires.Count == 0)
            {
                Host.Toast(upstream
                    ? "所选对象没有可插入参数的输入连线。"
                    : "所选对象没有可插入参数的输出连线。");
                return false;
            }

            try
            {
                document.UndoUtil.RecordWireEvent("QuickShelf 插入参数",
                    wires.SelectMany(wire => new[] { wire.From, wire.To })
                        .Distinct().ToList());
            }
            catch
            {
            }

            int inserted = 0;
            bool InsertBridge(IGH_Param source, IList<IGH_Param> targets)
            {
                var from = OutputGrip(source);
                var to = InputGrip(targets[0]);
                var bridge = CreateBridgeParam(source.NickName,
                    new PointF((from.X + to.X) / 2f, (from.Y + to.Y) / 2f));
                try
                {
                    document.UndoUtil.RecordAddObjectEvent(
                        "QuickShelf 插入参数", bridge);
                    document.AddObject(bridge, false, document.ObjectCount);
                    bridge.AddSource(source);
                    foreach (var target in targets)
                    {
                        target.RemoveSource(source);
                        target.AddSource(bridge);
                    }
                    inserted++;
                    return true;
                }
                catch (Exception ex)
                {
                    try
                    {
                        foreach (var target in targets)
                        {
                            if (target.Sources.Contains(bridge))
                                target.RemoveSource(bridge);
                            if (!target.Sources.Contains(source))
                                target.AddSource(source);
                        }
                        document.RemoveObject(bridge, false);
                    }
                    catch
                    {
                    }
                    Host.Toast("插入参数失败：" + ex.Message);
                    return false;
                }
            }

            if (upstream)
            {
                foreach (var wire in wires)
                    InsertBridge(wire.From, new List<IGH_Param> { wire.To });
            }
            else
            {
                foreach (var group in wires.GroupBy(wire => wire.From))
                {
                    InsertBridge(group.Key, group.Select(wire => wire.To)
                        .Distinct().ToList());
                }
            }

            if (inserted == 0)
            {
                Host.Toast("没有插入新的参数。");
                return false;
            }
            try { document.NewSolution(false); } catch { }
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Host.Toast("已插入 " + inserted + " 个参数。");
            return true;
        }

        public static bool RemoveParams()
        {
            return RemoveParams(Instances.ActiveCanvas?.Document);
        }

        internal static bool RemoveParams(GH_Document document)
        {
            if (document == null) return false;
            var selected = document.SelectedObjects()
                .OfType<IGH_Param>()
                .Where(param => param.Attributes != null)
                .Where(param => ReferenceEquals(TopLevel(param), param))
                .ToList();
            if (selected.Count == 0)
            {
                Host.Toast("请选择独立的参数对象（不是组件端口）。");
                return false;
            }

            var affected = new List<IGH_Param>();
            foreach (var param in selected)
            {
                affected.Add(param);
                affected.AddRange(param.Sources.Where(source => source != null));
                affected.AddRange(param.Recipients.Where(recipient => recipient != null));
            }
            try
            {
                document.UndoUtil.RecordWireEvent("QuickShelf 移除参数",
                    affected.Distinct().ToList());
            }
            catch
            {
            }

            int removed = 0;
            foreach (var param in selected)
            {
                var sources = param.Sources.Where(source => source != null).ToList();
                var recipients = param.Recipients.Where(recipient => recipient != null)
                    .ToList();
                try
                {
                    foreach (var recipient in recipients)
                        recipient.RemoveSource(param);
                    foreach (var source in sources)
                        foreach (var recipient in recipients)
                            recipient.AddSource(source);
                    document.UndoUtil.RecordRemoveObjectEvent(
                        "QuickShelf 移除参数", param);
                    document.RemoveObject(param, false);
                    removed++;
                }
                catch (Exception ex)
                {
                    Host.Toast("移除参数失败：" + ex.Message);
                }
            }

            if (removed == 0)
            {
                Host.Toast("没有移除参数。");
                return false;
            }
            try { document.NewSolution(false); } catch { }
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Host.Toast("已移除 " + removed + " 个参数并接通连线。");
            return true;
        }

        public static void GroupSelected()
        {
            var document = Instances.ActiveCanvas?.Document;
            if (document == null) return;
            if (document.SelectedObjects().Count < 2)
            {
                Host.Toast("请先选择至少两个对象。");
                return;
            }
            string name = Prompt.Text(Instances.DocumentEditor, "编组所选",
                "组名", "QuickShelf 组");
            if (name == null) return;
            if (string.IsNullOrWhiteSpace(name)) name = "QuickShelf 组";
            GroupSelected(document, name);
        }

        internal static bool GroupSelected(GH_Document document, string name)
        {
            if (document == null) return false;
            var selected = document.SelectedObjects()
                .Where(obj => obj?.Attributes != null)
                .ToList();
            if (selected.Count < 2)
            {
                Host.Toast("请先选择至少两个对象。");
                return false;
            }
            if (string.IsNullOrWhiteSpace(name)) name = "QuickShelf 组";
            var colors = new[]
            {
                Color.FromArgb(70, Brand.Coral),
                Color.FromArgb(70, 92, 148, 214),
                Color.FromArgb(70, 104, 168, 118),
                Color.FromArgb(70, 206, 158, 72)
            };
            var group = new GH_Group
            {
                NickName = name,
                Colour = colors[Math.Abs(document.ObjectCount) % colors.Length]
            };
            try { group.CreateAttributes(); } catch { }
            foreach (var obj in selected)
            {
                if (obj.InstanceGuid != Guid.Empty)
                    group.ObjectIDs.Add(obj.InstanceGuid);
            }
            if (group.ObjectIDs.Count < 2)
            {
                Host.Toast("所选对象无法编组。");
                return false;
            }
            try
            {
                document.UndoUtil.RecordAddObjectEvent("QuickShelf 编组", group);
                document.AddObject(group, false, document.ObjectCount);
                try { Instances.ActiveCanvas?.Invalidate(); } catch { }
                Host.Toast("已编组 " + group.ObjectIDs.Count + " 个对象。");
                return true;
            }
            catch (Exception ex)
            {
                Host.Toast("编组失败：" + ex.Message);
                return false;
            }
        }

        public static void ToggleLockSelected()
        {
            ToggleLockSelected(Instances.ActiveCanvas?.Document);
        }

        public static void SetIconDisplay(GH_IconDisplayMode mode)
        {
            SetIconDisplay(Instances.ActiveCanvas?.Document, mode);
        }

        internal static bool SetIconDisplay(GH_Document document,
            GH_IconDisplayMode mode)
        {
            if (document == null) return false;
            var selected = document.SelectedObjects()
                .Where(obj => obj?.Attributes != null)
                .ToList();
            if (selected.Count == 0)
            {
                Host.Toast("请先选择要切换图标显示的电池。");
                return false;
            }

            try
            {
                document.UndoUtil.RecordLayoutEvent(
                    "QuickShelf 图标显示", selected);
            }
            catch
            {
            }

            foreach (var obj in selected)
            {
                try { obj.IconDisplayMode = mode; } catch { }
                try { obj.Attributes.ExpireLayout(); } catch { }
                try { obj.Attributes.PerformLayout(); } catch { }
            }
            try { document.NewSolution(false); } catch { }
            try
            {
                var canvas = Instances.ActiveCanvas;
                canvas?.Invalidate();
                canvas?.Refresh();
            }
            catch
            {
            }

            string label = mode == GH_IconDisplayMode.application
                ? "按应用程序"
                : mode == GH_IconDisplayMode.name ? "名称" : "图标";
            Host.Toast("图标显示已切换为「" + label + "」。");
            return true;
        }

        public static void CycleIconDisplay()
        {
            var document = Instances.ActiveCanvas?.Document;
            if (document == null) return;
            var first = document.SelectedObjects()
                .FirstOrDefault(obj => obj?.Attributes != null);
            if (first == null)
            {
                Host.Toast("请先选择要切换图标显示的电池。");
                return;
            }

            var mode = first.IconDisplayMode;
            if (mode == GH_IconDisplayMode.application)
                mode = GH_IconDisplayMode.icon;
            else if (mode == GH_IconDisplayMode.icon)
                mode = GH_IconDisplayMode.name;
            else
                mode = GH_IconDisplayMode.application;
            SetIconDisplay(document, mode);
        }

        internal static bool ToggleLockSelected(GH_Document document)
        {
            if (document == null) return false;
            var selected = document.SelectedObjects()
                .OfType<IGH_ActiveObject>()
                .Where(active => active.Attributes != null)
                .ToList();
            if (selected.Count == 0)
            {
                Host.Toast("请先选择组件或参数。");
                return false;
            }

            bool lockAll = selected.Any(active => !active.Locked);
            foreach (var active in selected)
            {
                try
                {
                    document.UndoUtil.RecordEnabledEvent(
                        "QuickShelf 停用/启用", active);
                }
                catch
                {
                }
                active.Locked = lockAll;
            }
            try { document.NewSolution(false); } catch { }
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Host.Toast((lockAll ? "已停用 " : "已启用 ") + selected.Count + " 个对象。");
            return true;
        }

        public static void CenterOn(IGH_DocumentObject obj)
        {
            var canvas = Instances.ActiveCanvas;
            if (canvas?.Viewport == null || obj?.Attributes == null) return;
            var bounds = obj.Attributes.Bounds;
            if (bounds.Width <= 1f || bounds.Height <= 1f) return;
            canvas.Viewport.MidPoint = new PointF(
                bounds.Left + bounds.Width / 2f,
                bounds.Top + bounds.Height / 2f);
            try { canvas.Invalidate(); } catch { }
        }

        private static void AddConnected(GH_Document document,
            IGH_DocumentObject obj, HashSet<IGH_DocumentObject> found,
            Queue<IGH_DocumentObject> queue)
        {
            if (obj is GH_Group group)
            {
                foreach (var id in group.ObjectIDs)
                    AddFound(FindObject(document, id), found, queue);
            }
            foreach (var input in InputParams(obj))
                foreach (var source in input.Sources)
                    AddFound(TopLevel(source), found, queue);
            foreach (var output in OutputParams(obj))
                foreach (var recipient in output.Recipients)
                    AddFound(TopLevel(recipient), found, queue);
        }

        private static void AddFound(IGH_DocumentObject obj,
            HashSet<IGH_DocumentObject> found, Queue<IGH_DocumentObject> queue)
        {
            if (obj == null || obj.Attributes == null) return;
            if (found.Add(obj)) queue.Enqueue(obj);
        }

        private static IGH_DocumentObject FindObject(GH_Document document, Guid id)
        {
            if (document == null) return null;
            foreach (var obj in document.Objects)
                if (obj != null && obj.InstanceGuid == id) return obj;
            return null;
        }

        private static List<IGH_Param> InputParams(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
                return component.Params.Input.ToList();
            if (obj is IGH_Param param)
                return new List<IGH_Param> { param };
            return new List<IGH_Param>();
        }

        private static List<IGH_Param> OutputParams(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
                return component.Params.Output.ToList();
            if (obj is IGH_Param param)
                return new List<IGH_Param> { param };
            return new List<IGH_Param>();
        }

        private static IGH_DocumentObject TopLevel(IGH_Param param)
        {
            if (param == null) return null;
            try
            {
                var top = param.Attributes?.GetTopLevel?.DocObject;
                if (top != null) return top;
            }
            catch
            {
            }
            return param;
        }

        private static IGH_Param CreateBridgeParam(string nickname, PointF center)
        {
            IGH_Param param = new Param_GenericObject();
            if (!string.IsNullOrWhiteSpace(nickname)) param.NickName = nickname;
            try { param.CreateAttributes(); } catch { }
            var size = param.Attributes?.Bounds.Size ?? new SizeF(80f, 22f);
            if (size.Width <= 0f) size.Width = 80f;
            if (size.Height <= 0f) size.Height = 22f;
            if (param.Attributes != null)
            {
                param.Attributes.Pivot = new PointF(
                    center.X - size.Width / 2f,
                    center.Y - size.Height / 2f);
            }
            return param;
        }

        private static List<IGH_DocumentObject> Movable(
            IEnumerable<IGH_DocumentObject> objects)
        {
            return (objects ?? Enumerable.Empty<IGH_DocumentObject>())
                .Where(obj => obj != null &&
                              (obj is IGH_Component || obj is IGH_Param) &&
                              obj.Attributes != null)
                .Distinct()
                .ToList();
        }

        private static RectangleF BoundsOf(IGH_DocumentObject obj)
        {
            try { return obj.Attributes.Bounds; }
            catch { return RectangleF.Empty; }
        }

        private static string TypeKey(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
                return "component:" + component.ComponentGuid;
            return "param:" + obj.GetType().FullName;
        }

        private static void RecordPivots(GH_Document document,
            IEnumerable<IGH_DocumentObject> objects, string name)
        {
            var list = objects.ToList();
            try
            {
                document.UndoUtil.RecordPivotEvent(name, list);
                return;
            }
            catch
            {
            }
            foreach (var obj in list)
            {
                try { obj.RecordUndoEvent(name); } catch { }
            }
        }

        private static void SetPivot(IGH_DocumentObject obj, PointF pivot)
        {
            if (obj?.Attributes == null) return;
            obj.Attributes.Pivot = pivot;
            try { obj.Attributes.ExpireLayout(); } catch { }
            try { obj.Attributes.PerformLayout(); } catch { }
        }

        private static void RefreshLayouts(IEnumerable<IGH_DocumentObject> objects)
        {
            foreach (var obj in objects ?? Enumerable.Empty<IGH_DocumentObject>())
            {
                if (obj?.Attributes == null) continue;
                try { obj.Attributes.ExpireLayout(); } catch { }
                try { obj.Attributes.PerformLayout(); } catch { }
            }
        }

        private static bool PlaceAt(IGH_DocumentObject obj, float? left, float? top)
        {
            if (obj?.Attributes == null) return false;
            bool moved = false;
            for (int pass = 0; pass < 3; pass++)
            {
                RefreshLayouts(new[] { obj });
                var box = BoundsOf(obj);
                if (box.Width <= 0f || box.Height <= 0f) return moved;
                float dx = left.HasValue ? left.Value - box.Left : 0f;
                float dy = top.HasValue ? top.Value - box.Top : 0f;
                if (Math.Abs(dx) < 0.05f && Math.Abs(dy) < 0.05f) break;
                var pivot = obj.Attributes.Pivot;
                SetPivot(obj, new PointF(pivot.X + dx, pivot.Y + dy));
                moved = true;
            }
            RefreshLayouts(new[] { obj });
            return moved;
        }

        private static void Finish(GH_Document document, string message)
        {
            try { document.NewSolution(false); } catch { }
            try
            {
                var canvas = Instances.ActiveCanvas;
                canvas?.Invalidate();
                canvas?.Refresh();
            }
            catch
            {
            }
            Host.Toast(message);
        }

        private static PointF OutputGrip(IGH_Param param)
        {
            if (param == null) return PointF.Empty;
            try
            {
                if (param.Attributes != null && param.Attributes.HasOutputGrip)
                    return param.Attributes.OutputGrip;
            }
            catch
            {
            }
            var box = BoundsOf(param);
            return new PointF(box.Right, box.Top + box.Height / 2f);
        }

        private static PointF InputGrip(IGH_Param param)
        {
            if (param == null) return PointF.Empty;
            try
            {
                if (param.Attributes != null && param.Attributes.HasInputGrip)
                    return param.Attributes.InputGrip;
            }
            catch
            {
            }
            var box = BoundsOf(param);
            return new PointF(box.Left, box.Top + box.Height / 2f);
        }
    }
}
