﻿﻿using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    public static class Commands
    {
        public static void InsertItem(ShelfItem item, GH_Canvas canvas, PointF at,
            IGH_Param source, bool fromInput, bool savedPosition = false)
        {
            if (item == null || canvas == null || canvas.Document == null) return;
            var document = canvas.Document;

            PointF point = at;
            if (savedPosition && item.Objects.Count > 0)
                point = new PointF(item.Objects.Min(o => o.X), item.Objects.Min(o => o.Y));

            var created = Recipe.Instantiate(item, document, point, true);
            if (created.Count == 0)
            {
                Host.Toast("无法插入「" + item.Name + "」，组件可能未安装。");
                return;
            }

            if (source != null && SettingsStore.Current.ConnectAfterInsert)
                ConnectOne(item, created.ToArray(), source, fromInput);

            item.Used = DateTime.Now;
            try { LibraryStore.Save(LibraryStore.Library); } catch { }

            try
            {
                document.NewSolution(false);
                canvas.Invalidate();
            }
            catch
            {
            }
        }

        /// <summary>
        /// Double-clicking a section tab in QuickConnection inserts a plain
        /// parameter of that section's type and wires it. QuickShelf uses the
        /// same shortcut so a tab doubles as both a filter and a quick source.
        /// </summary>
        public static void InsertParamForTab(IGH_Param source, bool fromInput,
            GH_Canvas canvas, PointF at, PortKind kind)
        {
            if (source == null || canvas?.Document == null) return;
            Guid guid = Guid.Empty;
            switch (kind)
            {
                case PortKind.Boolean: guid = new Param_Boolean().ComponentGuid; break;
                case PortKind.Integer: guid = new Param_Integer().ComponentGuid; break;
                case PortKind.Number: guid = new Param_Number().ComponentGuid; break;
                case PortKind.Text: guid = new Param_String().ComponentGuid; break;
                case PortKind.Point: guid = new Param_Point().ComponentGuid; break;
                case PortKind.Vector: guid = new Param_Vector().ComponentGuid; break;
                case PortKind.Plane: guid = new Param_Plane().ComponentGuid; break;
                case PortKind.Curve: guid = new Param_Curve().ComponentGuid; break;
                case PortKind.Surface: guid = new Param_Surface().ComponentGuid; break;
                case PortKind.Brep: guid = new Param_Brep().ComponentGuid; break;
                case PortKind.Mesh: guid = new Param_Mesh().ComponentGuid; break;
                case PortKind.Box: guid = new Param_Box().ComponentGuid; break;
                case PortKind.Geometry: guid = new Param_Geometry().ComponentGuid; break;
                case PortKind.Colour: guid = new Param_Colour().ComponentGuid; break;
                case PortKind.Interval: guid = new Param_Interval().ComponentGuid; break;
                case PortKind.Path: guid = new Param_String().ComponentGuid; break;
                case PortKind.Time: guid = new Param_Time().ComponentGuid; break;
                default: guid = new Param_GenericObject().ComponentGuid; break;
            }

            IGH_DocumentObject obj;
            try { obj = Instances.ComponentServer.EmitObject(guid); }
            catch { return; }
            if (obj == null) return;
            try
            {
                obj.CreateAttributes();
                canvas.Document.AddObject(obj, false, canvas.Document.ObjectCount);
                if (obj.Attributes != null)
                    obj.Attributes.Pivot = at;
                var param = obj as IGH_Param;
                if (param != null)
                {
                    if (fromInput) source.AddSource(param);
                    else param.AddSource(source);
                }
                canvas.Document.NewSolution(false);
                canvas.Invalidate();
            }
            catch
            {
            }
        }

        private static void ConnectOne(ShelfItem item, IGH_DocumentObject[] created,
            IGH_Param source, bool fromInput)
        {
            if (created == null || created.Length == 0) return;
            var target = created.FirstOrDefault(o => o != null);
            if (target == null) return;

            IGH_Param chosen = null;
            if (item != null)
            {
                try
                {
                    if (fromInput && item.PreferredOutputObject >= 0)
                        chosen = Recipe.PortOf(created,
                            item.PreferredOutputObject, item.PreferredOutputPort);
                    else if (!fromInput && item.PreferredInputObject >= 0)
                        chosen = Recipe.InputPortOf(created,
                            item.PreferredInputObject, item.PreferredInputPort);
                }
                catch
                {
                    chosen = null;
                }
            }

            var candidates = fromInput ? Outputs(target) : Inputs(target);
            if (chosen == null && candidates.Count == 0) return;
            if (chosen == null && item != null &&
                item.PortIndex >= 0 && item.PortIndex < candidates.Count)
                chosen = candidates[item.PortIndex];
            chosen ??= BestMatch(candidates, source, fromInput);
            if (chosen == null) return;

            try
            {
                if (fromInput) source.AddSource(chosen);
                else chosen.AddSource(source);
            }
            catch
            {
            }
        }

        private static IGH_Param BestMatch(List<IGH_Param> candidates, IGH_Param source,
            bool fromInput)
        {
            try
            {
                string type = source.TypeName;
                if (!string.IsNullOrEmpty(type))
                {
                    var exact = candidates.FirstOrDefault(c =>
                        string.Equals(c.TypeName, type, StringComparison.OrdinalIgnoreCase));
                    if (exact != null) return exact;
                }
            }
            catch
            {
            }
            // A wire dragged from an output must land on a compatible input,
            // and vice versa. Fall back to Grasshopper's type signature when
            // the friendly type names differ.
            try
            {
                var compatible = candidates.FirstOrDefault(c =>
                    c != null &&
                    (int)c.Kind == (fromInput ? 2 : 3) &&
                    PortKinds.KindOf(c) == PortKinds.KindOf(source));
                if (compatible != null) return compatible;
            }
            catch
            {
            }
            return candidates[0];
        }

        private static List<IGH_Param> Inputs(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component) return component.Params.Input.ToList();
            if (obj is IGH_Param param) return new List<IGH_Param> { param };
            return new List<IGH_Param>();
        }

        private static List<IGH_Param> Outputs(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component) return component.Params.Output.ToList();
            if (obj is IGH_Param param) return new List<IGH_Param> { param };
            return new List<IGH_Param>();
        }

        public static void SaveSelection(bool preferGroup = false)
        {
            var canvas = Instances.ActiveCanvas;
            var document = canvas?.Document;
            if (document == null) return;

            var selection = document.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                Host.Toast("请先选择要保存的组件。");
                return;
            }

            string suggested = SuggestPortSection(selection);
            CaptureForm.ShowFor(selection, canvas?.FindForm(), preferGroup, item =>
            {
                if (item == null || item.Objects.Count == 0)
                {
                    Host.Toast("所选内容不包含可保存的组件。");
                    return;
                }
                var library = LibraryStore.Library;
                item.Name = ShelfLibrary.UniqueName(library.Items, item.Name);
                if (!library.Sections.Contains(item.Section))
                    library.Sections.Add(item.Section);
                library.Items.Add(item);
                LibraryStore.Save(library);

                Host.Toast("已保存收藏「" + item.Name + "」，共 " +
                           item.Objects.Count + " 个组件。");
            }, suggested);
        }

        /// <summary>
        /// Guess the port-type section from the selected objects so a saved
        /// favourite lands directly in the tab that will show it when a wire
        /// of the same kind is dragged later.
        /// </summary>
        private static string SuggestPortSection(List<IGH_DocumentObject> selection)
        {
            if (selection == null || selection.Count == 0) return null;
            var kind = PortKind.Other;
            foreach (var obj in selection)
            {
                if (obj is IGH_Component component)
                {
                    kind = PortKinds.KindOf(component.Params.Output.FirstOrDefault() ??
                        component.Params.Input.FirstOrDefault());
                }
                else if (obj is IGH_Param param)
                {
                    kind = PortKinds.KindOf(param);
                }
                if (kind != PortKind.Other) break;
            }
            if (kind == PortKind.Other) return null;
            return PortKinds.FindSectionFor(LibraryStore.Library, kind) ?? "收藏";
        }

        public static void CopySelection()
        {
            var canvas = Instances.ActiveCanvas;
            var document = canvas?.Document;
            if (document == null) return;

            var selection = document.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                Host.Toast("请先选择要复制的组件。");
                return;
            }

            float originX = selection.Where(o => o.Attributes != null)
                .Select(o => o.Attributes.Pivot.X)
                .DefaultIfEmpty(0f).Min();
            float originY = selection.Where(o => o.Attributes != null)
                .Select(o => o.Attributes.Pivot.Y)
                .DefaultIfEmpty(0f).Min();

            var template = Recipe.Capture("Copy", "Favourites", selection, true);
            if (template == null || template.Objects.Count == 0)
            {
                Host.Toast("所选内容不包含可复制的组件。");
                return;
            }

            var created = Recipe.Instantiate(template, document,
                new PointF(originX + 32f, originY + 32f), true);
            try { document.NewSolution(false); } catch { }
            canvas.Invalidate();
            Host.Toast(created.Count > 0
                ? "已复制 " + created.Count + " 个组件。"
                : "复制失败。");
        }

        public static void GroupOverlapping()
        {
            var canvas = Instances.ActiveCanvas;
            var document = canvas?.Document;
            if (document == null) return;

            var objects = document.SelectedObjects()
                .Where(o => o.Attributes != null)
                .ToList();
            if (objects.Count < 2)
            {
                Host.Toast("请选择至少两个组件。");
                return;
            }

            var parent = Enumerable.Range(0, objects.Count).ToArray();
            int Find(int i)
            {
                while (parent[i] != i)
                {
                    parent[i] = parent[parent[i]];
                    i = parent[i];
                }
                return i;
            }
            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra != rb) parent[rb] = ra;
            }

            var bounds = objects
                .Select(o => o.Attributes.GetTopLevel.Bounds)
                .ToArray();
            for (int i = 0; i < bounds.Length; i++)
            {
                for (int j = i + 1; j < bounds.Length; j++)
                {
                    var a = RectangleF.Inflate(bounds[i], 6f, 6f);
                    if (a.IntersectsWith(bounds[j])) Union(i, j);
                }
            }

            int groups = 0;
            foreach (var cluster in Enumerable.Range(0, objects.Count)
                         .GroupBy(Find)
                         .Where(g => g.Count() > 1))
            {
                var group = new GH_Group
                {
                    Colour = Color.FromArgb(70, Brand.Coral)
                };
                try { group.CreateAttributes(); } catch { }
                foreach (int index in cluster)
                    group.ObjectIDs.Add(objects[index].InstanceGuid);
                if (group.ObjectIDs.Count < 2) continue;
                try
                {
                    document.AddObject(group, false, document.ObjectCount);
                    groups++;
                }
                catch
                {
                }
            }

            try { document.NewSolution(false); } catch { }
            canvas.Invalidate();
            Host.Toast(groups > 0
                ? "已创建 " + groups + " 个重叠组件组。"
                : "所选组件没有重叠。");
        }

        /// <summary>
        /// Connects the selection column by column, the way TravelingLight
        /// does it: objects are sorted by their left edge, split into columns
        /// wherever the horizontal span no longer overlaps, then each column
        /// is ordered top to bottom. Consecutive columns are wired in order.
        /// A lone Merge / Entwine target grows new input ports instead of
        /// chaining the batteries in series.
        /// </summary>
        public static void ConnectSelection()
        {
            var canvas = Instances.ActiveCanvas;
            var document = canvas?.Document;
            if (document == null) return;
            int made = ConnectSelection(document);
            try { canvas.Invalidate(); } catch { }
            if (made < 0) return;
        }

        /// <summary>
        /// Connects the selected objects of <paramref name="document"/>.
        /// Returns the number of wires created, or -1 when nothing could be
        /// connected (the caller then shows its own message).
        /// </summary>
        internal static int ConnectSelection(GH_Document document)
        {
            if (document == null) return -1;

            var selection = document.SelectedObjects()
                .Where(o => (o is IGH_Component || o is IGH_Param) &&
                            o.Attributes != null)
                .ToList();
            if (selection.Count < 2)
            {
                Host.Toast("请选择至少两个组件。");
                return -1;
            }

            var columns = BuildColumns(selection);
            if (columns.Count < 2)
            {
                Host.Toast("所选对象排在同一列，请按上下游方向摆放后再连接。");
                return -1;
            }

            int made = 0;
            int grown = 0;
            for (int c = 0; c < columns.Count - 1; c++)
            {
                var sources = columns[c].SelectMany(Outputs).ToList();
                var targets = columns[c + 1].SelectMany(Inputs).ToList();
                if (sources.Count == 0 || targets.Count == 0) continue;

                // Entwine / Merge are collectors: everything selected should
                // land on their own ports, so the component gets as many
                // inputs as there are upstream outputs.
                var collector = columns[c + 1].Count == 1
                    ? columns[c + 1][0] as GH_Component
                    : null;
                if (collector != null &&
                    collector is IGH_VariableParameterComponent variable &&
                    sources.Count > collector.Params.Input.Count)
                {
                    int before = collector.Params.Input.Count;
                    int after = EnsureInputCount(collector, sources.Count);
                    if (after > before) grown += after - before;
                    targets = collector.Params.Input.ToList();
                }

                made += ConnectInOrder(targets, sources);
            }

            try { document.NewSolution(false); } catch { }

            if (made == 0)
            {
                Host.Toast("没有可连接的端口。");
                return 0;
            }
            string message = "已连接 " + made + " 根连线";
            if (grown > 0) message += "，并为 Merge / Entwine 增加了 " + grown + " 个端口";
            Host.Toast(message + "。");
            return made;
        }

        /// <summary>
        /// TravelingLight's column split: sort by left edge, keep a column
        /// while the next object's left edge is still inside the running
        /// right edge, then order every column top to bottom.
        /// </summary>
        private static List<List<IGH_DocumentObject>> BuildColumns(
            List<IGH_DocumentObject> selection)
        {
            var columns = new List<List<IGH_DocumentObject>>();
            var ordered = selection
                .OrderBy(o => o.Attributes.Bounds.Left)
                .ToList();
            if (ordered.Count == 0) return columns;

            float right = ordered[0].Attributes.Bounds.Right;
            var column = new List<IGH_DocumentObject> { ordered[0] };
            for (int i = 1; i < ordered.Count; i++)
            {
                var bounds = ordered[i].Attributes.Bounds;
                if (bounds.Left <= right)
                {
                    column.Add(ordered[i]);
                    right = Math.Max(right, bounds.Right);
                    continue;
                }
                columns.Add(column.OrderBy(o => o.Attributes.Pivot.Y).ToList());
                column = new List<IGH_DocumentObject> { ordered[i] };
                right = bounds.Right;
            }
            columns.Add(column.OrderBy(o => o.Attributes.Pivot.Y).ToList());
            return columns;
        }

        /// <summary>
        /// Pairs inputs and outputs in order, one wire per input. Inputs that
        /// already carry that exact source are skipped so repeated runs do not
        /// stack duplicate wires.
        /// </summary>
        private static int ConnectInOrder(List<IGH_Param> inputs,
            List<IGH_Param> outputs)
        {
            int made = 0;
            int next = 0;
            foreach (var input in inputs)
            {
                if (next >= outputs.Count) break;
                var output = outputs[next];
                next++;
                if (input == null || output == null) continue;
                if (input.Sources.Contains(output)) continue;
                try
                {
                    input.AddSource(output);
                    input.ExpireSolution(true);
                    made++;
                }
                catch
                {
                }
            }
            return made;
        }

        /// <summary>
        /// Appends input ports to a variable-parameter component (Merge,
        /// Entwine, ...) until it can accept <paramref name="needed"/> wires.
        /// Returns the resulting input count.
        /// </summary>
        private static int EnsureInputCount(GH_Component component, int needed)
        {
            if (component == null) return 0;
            var variable = component as IGH_VariableParameterComponent;
            if (variable == null) return component.Params.Input.Count;

            bool added = false;
            int guard = 0;
            while (component.Params.Input.Count < needed && guard++ < 512)
            {
                int index = component.Params.Input.Count;
                if (!variable.CanInsertParameter(GH_ParameterSide.Input, index))
                    break;
                IGH_Param param;
                try
                {
                    param = variable.CreateParameter(GH_ParameterSide.Input,
                        index);
                }
                catch
                {
                    break;
                }
                if (param == null) break;
                try
                {
                    component.Params.RegisterInputParam(param, index);
                    added = true;
                }
                catch
                {
                    break;
                }
            }

            if (!added) return component.Params.Input.Count;
            try { component.Params.OnParametersChanged(); } catch { }
            try { variable.VariableParameterMaintenance(); } catch { }
            try { component.Attributes?.ExpireLayout(); } catch { }
            return component.Params.Input.Count;
        }

        public static void TidySpacing()
        {
            CanvasTools.TidySpacing();
        }

        public static void EditLibrary()
        {
            LibraryForm.ShowEditor();
        }

        public static void BatchCaptureSelection()
        {
            var selection = Instances.ActiveCanvas?.Document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                Host.Toast("请先在 Grasshopper 画布上选择要拾取的电池。");
                return;
            }

            using (var form = new BatchCaptureForm(selection,
                       LibraryStore.Library))
            {
                if (form.ShowDialog(Instances.DocumentEditor) !=
                    DialogResult.OK)
                    return;
                var saved = BatchCapture.Capture(LibraryStore.Library,
                    form.Entries, form.DestinationSection,
                    form.KeepSettings);
                if (saved.Count == 0)
                {
                    Host.Toast("所选内容不包含可保存的电池。");
                    return;
                }
                LibraryStore.Save();
                PaletteForm.RefreshCurrent();
                Host.Toast("已拾取 " + saved.Count +
                    " 个独立收藏到「" + form.DestinationSection + "」。");
            }
        }

        public static void RemoveDuplicateFavorites()
        {
            if (LibraryForm.IsOpen)
            {
                int openRemoved = LibraryForm.RemoveDuplicatesInOpenEditor();
                if (openRemoved == 0)
                {
                    Host.Toast("没有发现重复收藏。");
                    return;
                }
                PaletteForm.RefreshCurrent();
                Host.Toast("已删除 " + openRemoved +
                    " 条重复收藏，全资料库保留第一条。");
                return;
            }

            var result = LibraryMaintenance.RemoveDuplicates(
                LibraryStore.Library);
            if (result.Removed == 0)
            {
                Host.Toast("没有发现重复收藏。");
                return;
            }

            LibraryStore.Save();
            PaletteForm.RefreshCurrent();
            Host.Toast("已删除 " + result.Removed +
                " 条重复收藏，全资料库保留第一条。");
        }

        public static void OpenConfiguration()
        {
            using (var form = new ConfigurationForm(LibraryStore.Library,
                       SettingsStore.Current))
            {
                if (form.ShowDialog(Instances.DocumentEditor) !=
                        DialogResult.OK ||
                    form.ImportedBundle == null)
                    return;
                string backup = ConfigurationBundle.BackUpCurrent();
                ConfigurationBundle.Apply(form.ImportedBundle);
                Host.RefreshMenu();
                InvalidateActiveCanvas();
                Host.Toast("完整配置已导入。" +
                    (string.IsNullOrEmpty(backup)
                        ? ""
                        : " 原配置已备份到 " + backup));
            }
        }

        public static void ToggleTileNames()
        {
            var settings = SettingsStore.Current;
            settings.ShowTileNames = !settings.ShowTileNames;
            SettingsStore.Save();
            Host.RefreshMenu();
            PaletteForm.RefreshCurrent();
            Host.Toast(settings.ShowTileNames ? "已显示图标名称。" : "已切换为仅图标。");
        }

        public static void ToggleAutoTile()
        {
            var settings = SettingsStore.Current;
            settings.AutoTileSize = !settings.AutoTileSize;
            SettingsStore.Save();
            Host.RefreshMenu();
            PaletteForm.RefreshCurrent();
            Host.Toast(settings.AutoTileSize ? "图标格已改为自动适应。" : "图标格已改为固定大小。");
        }

        public static void ToggleWireCut()
        {
            var settings = SettingsStore.Current;
            settings.EnableWireCut = !settings.EnableWireCut;
            SettingsStore.Save();
            Host.RefreshMenu();
            Host.Toast(settings.EnableWireCut ? "剪线已启用。" : "剪线已停用。");
        }

        /// <summary>
        /// Applies a wire style to the selected batteries. The style is
        /// written into each parameter's own <see cref="IGH_Param.WireDisplay"/>
        /// so Grasshopper paints it itself and the value is saved with the
        /// file - exactly the way TravelingLight does it.
        /// </summary>
        public static void SetWireStyle(WireStyle style)
        {
            var canvas = Instances.ActiveCanvas;
            var document = canvas?.Document;
            var selection = document?.SelectedObjects()?
                .Where(o => o is IGH_Component || o is IGH_Param)
                .ToList() ?? new List<IGH_DocumentObject>();

            if (selection.Count == 0)
            {
                Host.Toast("请先选择要设为" + WireStyleName(style) + "的电池。");
                return;
            }

            int changed = WireStyleStore.Set(document, selection, style);
            // Remember the choice as the dialog default; the document itself
            // stores the real per-parameter value.
            SettingsStore.Current.WireStyle = (int)style;
            SettingsStore.Save();
            Host.RefreshMenu();
            InvalidateActiveCanvas();
            Host.Toast("已将 " + selection.Count + " 个选中电池设为" +
                       WireStyleName(style) + "（" + changed + " 个端口）。");
        }

        public static void CycleWireStyle()
        {
            SetWireStyle(NextStyle(CurrentSelectionStyle()));
        }

        /// <summary>
        /// Style shown by the toolbar icon and the menu tick: the selection's
        /// own style when there is a uniform one, otherwise thick.
        /// </summary>
        public static WireStyle CurrentSelectionStyle()
        {
            var document = Instances.ActiveCanvas?.Document;
            var selection = document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
                return WireStyle.Thick;

            bool any = false;
            WireStyle style = WireStyle.Thick;
            foreach (var obj in selection)
            {
                WireStyle? local = WireStyleStore.StyleOf(obj);
                if (!local.HasValue) continue;
                if (!any)
                {
                    style = local.Value;
                    any = true;
                }
                else if (style != local.Value)
                {
                    return WireStyle.Thick;
                }
            }
            return any ? style : WireStyle.Thick;
        }

        public static WireStyle NextStyle(WireStyle style)
        {
            switch (style)
            {
                case WireStyle.Thick: return WireStyle.Thin;
                case WireStyle.Thin: return WireStyle.None;
                default: return WireStyle.Thick;
            }
        }

        public static void ClearWireStyleSelection()
        {
            var document = Instances.ActiveCanvas?.Document;
            var selection = document?.SelectedObjects();
            if (document == null || selection == null || selection.Count == 0)
            {
                Host.Toast("请先选择要恢复默认样式的电池。");
                return;
            }
            WireStyleStore.Clear(document, selection);
            Host.RefreshMenu();
            InvalidateActiveCanvas();
            Host.Toast("已恢复所选电池的默认连线样式。");
        }

        /// <summary>
        /// TravelingLight style port scopes. Applying a style to the input
        /// ports of the selection only changes the wires that arrive, which is
        /// how a single battery can have thick incoming and hairline outgoing
        /// wires at the same time.
        /// </summary>
        public static void SetWireStyleForPorts(WirePortScope scope,
            WireStyle style)
        {
            var document = Instances.ActiveCanvas?.Document;
            if (document == null) return;
            var selection = document.SelectedObjects()?
                .Where(obj => obj is IGH_Component || obj is IGH_Param)
                .ToList() ?? new List<IGH_DocumentObject>();
            if (selection.Count == 0)
            {
                SetWireStyle(style);
                return;
            }

            // Mirrors TravelingLight's WiresDisplayManager exactly:
            //   Input          -> the selected batteries' own input ports
            //   Output         -> the *recipients* of their output ports
            //   InputAndOutput -> both of the above
            //   Between        -> input ports whose source is also selected
            //
            // Grasshopper paints a wire from the target (input) parameter's
            // WireDisplay, so "output" style has to be written onto the
            // receiving input, not onto the output itself. Styling the output
            // parameter would change nothing at all.
            var selected = new HashSet<IGH_DocumentObject>(selection);
            var targets = new List<IGH_Param>();

            foreach (var obj in selection)
            {
                var inputs = SnapCache.InputParams(obj);
                var outputs = SnapCache.OutputParams(obj);

                if (scope == WirePortScope.Input ||
                    scope == WirePortScope.InputAndOutput)
                {
                    foreach (var input in inputs)
                    {
                        if (input == null) continue;
                        targets.Add(input);
                    }
                }

                foreach (var output in outputs)
                {
                    if (output == null) continue;
                    switch (scope)
                    {
                        case WirePortScope.Output:
                            // The wire is drawn by the receiving input.
                            foreach (var recipient in output.Recipients)
                                if (recipient != null) targets.Add(recipient);
                            break;
                        case WirePortScope.InputAndOutput:
                            // TravelingLight writes the output parameter as
                            // well as the recipients; the output value has no
                            // visual effect but keeps the two plug-ins
                            // consistent.
                            targets.Add(output);
                            foreach (var recipient in output.Recipients)
                                if (recipient != null) targets.Add(recipient);
                            break;
                        case WirePortScope.Between:
                            foreach (var recipient in output.Recipients)
                            {
                                if (recipient == null) continue;
                                if (!SnapCache.IsSelectedParameter(recipient,
                                        selected))
                                    continue;
                                targets.Add(recipient);
                            }
                            break;
                    }
                }

                if (scope == WirePortScope.Between)
                {
                    foreach (var input in inputs)
                    {
                        if (input == null || input.SourceCount == 0) continue;
                        foreach (var source in input.Sources)
                        {
                            if (source == null) continue;
                            if (!SnapCache.IsSelectedParameter(source, selected))
                                continue;
                            targets.Add(input);
                            break;
                        }
                    }
                }
            }

            if (targets.Count == 0)
            {
                Host.Toast("所选电池没有可应用该范围的端口。");
                return;
            }
            var distinct = targets.Distinct().ToList();
            int changed = WireStyleStore.SetParameters(document, distinct, style);
            SettingsStore.Current.WireStyle = (int)style;
            SettingsStore.Save();
            Host.RefreshMenu();
            InvalidateActiveCanvas();
            Host.Toast("已把 " + distinct.Count + " 个端口设为" +
                       WireStyleName(style) + "（" + ScopeName(scope) + "）。");
            if (changed == 0)
                Host.Toast("这些端口已经是" + WireStyleName(style) + "。");
        }

        public static void ClearWireStylePorts()
        {
            var document = Instances.ActiveCanvas?.Document;
            if (document == null) return;
            var targets = new List<IGH_Param>();
            foreach (var obj in document.SelectedObjects() ?? Enumerable.Empty<IGH_DocumentObject>())
            {
                targets.AddRange(SnapCache.InputParams(obj));
                targets.AddRange(SnapCache.OutputParams(obj));
            }
            if (targets.Count == 0) return;
            WireStyleStore.ClearParameters(document, targets);
            Host.RefreshMenu();
            InvalidateActiveCanvas();
            Host.Toast("已清除所选端口的连线样式。");
        }

        public static string ScopeName(WirePortScope scope)
        {
            switch (scope)
            {
                case WirePortScope.Input: return "输入端口";
                case WirePortScope.Output: return "输出端口";
                case WirePortScope.Between: return "所选之间";
                default: return "输入与输出";
            }
        }

        public static void ToggleSegmentedWires()
        {
            var settings = SettingsStore.Current;
            settings.DrawSegmentedWires = !settings.DrawSegmentedWires;
            SettingsStore.Save();
            WireRenderer.EnsurePatched();
            Host.RefreshMenu();
            InvalidateActiveCanvas();
            Host.Toast(settings.DrawSegmentedWires
                ? "连线样式：已启用分段连线。"
                : "连线样式：已恢复 Grasshopper 原生曲线。");
        }

        public static void ShowWireDiagnostics()
        {
            try
            {
                var canvas = Instances.ActiveCanvas;
                try { canvas?.Invalidate(); } catch { }
                string report = WireRenderer.Diagnose(canvas?.Document);
                Host.Toast(report.Replace(Environment.NewLine, " | "));
                MessageBox.Show(report, "QuickShelf 连线诊断",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Host.Toast("连线诊断失败：" + ex.GetBaseException().Message);
            }
        }

        public static string WireStyleName(WireStyle style)
        {
            switch (style)
            {
                case WireStyle.Thin: return "细线";
                case WireStyle.None: return "无线";
                default: return "粗线";
            }
        }

        public static void TogglePairedIcons()
        {
            var settings = SettingsStore.Current;
            settings.EnablePairedIcons = !settings.EnablePairedIcons;
            SettingsStore.Save();
            Host.RefreshMenu();
            PaletteForm.RefreshCurrent();
            Host.Toast(settings.EnablePairedIcons
                ? "收藏将显示左右双图标。"
                : "收藏只显示单个图标。");
        }

        public static void InvalidateActiveCanvas()
        {
            try
            {
                var canvas = Instances.ActiveCanvas;
                canvas?.Invalidate();
            }
            catch
            {
            }
        }

        public static void ReloadLibrary()
        {
            LibraryStore.Reload();
            PaletteForm.RefreshCurrent();
            Host.Toast("资料库已重新载入。");
        }
    }
}
