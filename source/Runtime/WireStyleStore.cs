using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Undo;
using Grasshopper.Kernel.Undo.Actions;

namespace QuickShelf
{
    /// <summary>
    /// Wire width and visibility, implemented exactly the way TravelingLight
    /// does it: by writing the parameter's own <see cref="GH_ParamWireDisplay"/>.
    ///
    /// That is the only mechanism that is guaranteed to take effect, because
    /// Grasshopper paints every wire itself from that value:
    ///
    ///   default -> normal wire (thick)
    ///   faint   -> thin, translucent wire
    ///   hidden  -> nothing but a halo at the port, full wire while selected
    ///
    /// The earlier implementation patched the pen width through Harmony, which
    /// never applied to wires Grasshopper had already decided not to draw, and
    /// silently did nothing for the "hidden" case. Writing the native value
    /// also means the style is saved with the .gh file and survives reloads.
    /// </summary>
    internal static class WireStyleStore
    {
        internal static GH_ParamWireDisplay ToDisplay(WireStyle style)
        {
            switch (style)
            {
                case WireStyle.Thin: return GH_ParamWireDisplay.faint;
                case WireStyle.None: return GH_ParamWireDisplay.hidden;
                default: return GH_ParamWireDisplay.@default;
            }
        }

        internal static WireStyle ToStyle(GH_ParamWireDisplay display)
        {
            switch (display)
            {
                case GH_ParamWireDisplay.faint: return WireStyle.Thin;
                case GH_ParamWireDisplay.hidden: return WireStyle.None;
                default: return WireStyle.Thick;
            }
        }

        /// <summary>
        /// Every parameter whose <see cref="IGH_Param.WireDisplay"/> decides
        /// how a wire of this battery is painted.
        ///
        /// Grasshopper draws an incoming wire from the *target* parameter, so
        /// a battery's outgoing wires live on the recipients' inputs. Styling
        /// a battery therefore means its own inputs, its own parameter (when
        /// it is standalone), and the inputs that receive from its outputs -
        /// which is what TravelingLight calls "InputAndOutput".
        /// </summary>
        private static IEnumerable<IGH_Param> ParametersOf(
            IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
            {
                foreach (var input in component.Params.Input)
                    if (input != null) yield return input;
                foreach (var output in component.Params.Output)
                {
                    if (output == null) continue;
                    yield return output;
                    foreach (var recipient in output.Recipients)
                        if (recipient != null) yield return recipient;
                }
                yield break;
            }
            if (obj is IGH_Param param)
            {
                yield return param;
                foreach (var recipient in param.Recipients)
                    if (recipient != null) yield return recipient;
            }
        }

        /// <summary>
        /// Applies the style to every parameter of the given objects and
        /// records a single undoable step, mirroring TravelingLight's
        /// <c>RecordUndoEvent</c> + <c>GH_WireDisplayAction</c>.
        /// </summary>
        internal static int Set(GH_Document document,
            IEnumerable<IGH_DocumentObject> objects, WireStyle style)
        {
            if (document == null || objects == null) return 0;
            GH_ParamWireDisplay display = ToDisplay(style);
            var targets = new List<IGH_Param>();
            foreach (var obj in objects)
            {
                if (obj == null) continue;
                foreach (var param in ParametersOf(obj))
                    if (param != null) targets.Add(param);
            }
            return Apply(document, targets, display,
                style == WireStyle.Thick ? "QuickShelf 恢复默认连线" :
                "QuickShelf 连线样式");
        }

        internal static int SetParameters(GH_Document document,
            IEnumerable<IGH_Param> parameters, WireStyle style)
        {
            if (document == null || parameters == null) return 0;
            return Apply(document, parameters, ToDisplay(style),
                "QuickShelf 端口连线样式");
        }

        private static int Apply(GH_Document document,
            IEnumerable<IGH_Param> parameters, GH_ParamWireDisplay display,
            string undoName)
        {
            var changed = new List<IGH_Param>();
            var seen = new HashSet<Guid>();
            foreach (var param in parameters)
            {
                if (param == null) continue;
                if (!seen.Add(param.InstanceGuid)) continue;
                GH_ParamWireDisplay current;
                try { current = param.WireDisplay; }
                catch { continue; }
                if (current == display) continue;
                changed.Add(param);
            }
            if (changed.Count == 0) return 0;

            GH_UndoRecord record = null;
            try
            {
                record = new GH_UndoRecord(undoName);
                foreach (var param in changed)
                    record.AddAction(new GH_WireDisplayAction(param));
            }
            catch
            {
                record = null;
            }

            foreach (var param in changed)
            {
                try { param.WireDisplay = display; }
                catch
                {
                }
            }

            if (record != null)
            {
                try
                {
                    document.UndoUtil.RecordEvent(record);
                    document.Modified();
                }
                catch
                {
                }
            }
            Invalidate();
            return changed.Count;
        }

        /// <summary>Resets every parameter of the given objects to default.</summary>
        internal static int Clear(GH_Document document,
            IEnumerable<IGH_DocumentObject> objects)
        {
            if (document == null || objects == null) return 0;
            var targets = new List<IGH_Param>();
            foreach (var obj in objects)
            {
                if (obj == null) continue;
                foreach (var param in ParametersOf(obj))
                    if (param != null) targets.Add(param);
            }
            return Apply(document, targets, GH_ParamWireDisplay.@default,
                "QuickShelf 恢复默认连线");
        }

        internal static int ClearParameters(GH_Document document,
            IEnumerable<IGH_Param> parameters)
        {
            if (document == null || parameters == null) return 0;
            return Apply(document, parameters, GH_ParamWireDisplay.@default,
                "QuickShelf 恢复默认连线");
        }

        /// <summary>
        /// The uniform style of an object, or null when it has no parameters.
        /// Mixed batteries report the style of their first input, which is
        /// what the toolbar icon shows.
        /// </summary>
        internal static WireStyle? StyleOf(IGH_DocumentObject obj)
        {
            if (obj == null) return null;
            IGH_Param first = null;
            foreach (var param in ParametersOf(obj))
            {
                if (param == null) continue;
                if (first == null) first = param;
            }
            if (first == null) return null;
            try { return ToStyle(first.WireDisplay); }
            catch { return null; }
        }

        internal static WireStyle? StyleOfParameter(IGH_Param param)
        {
            if (param == null) return null;
            try { return ToStyle(param.WireDisplay); }
            catch { return null; }
        }

        internal static void ClearDocument(GH_Document document)
        {
            if (document == null) return;
            var targets = new List<IGH_Param>();
            try
            {
                foreach (var obj in document.Objects)
                    foreach (var param in ParametersOf(obj))
                        if (param != null) targets.Add(param);
            }
            catch
            {
                return;
            }
            Apply(document, targets, GH_ParamWireDisplay.@default,
                "QuickShelf 恢复默认连线");
        }

        /// <summary>Number of parameters that are not at the default style.</summary>
        internal static int Count(GH_Document document)
        {
            if (document == null) return 0;
            int count = 0;
            try
            {
                foreach (var obj in document.Objects)
                {
                    foreach (var param in ParametersOf(obj))
                    {
                        if (param == null) continue;
                        try
                        {
                            if (param.WireDisplay != GH_ParamWireDisplay.@default)
                                count++;
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
            return count;
        }

        internal static int ParameterCount(GH_Document document)
        {
            return Count(document);
        }

        private static void Invalidate()
        {
            try { Grasshopper.Instances.RedrawCanvas(); }
            catch
            {
            }
        }
    }
}
