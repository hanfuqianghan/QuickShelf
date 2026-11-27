using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.GUI.Canvas.Interaction;
using Grasshopper.Kernel;

namespace QuickShelf
{
    internal sealed class ShelfWireInteraction : GH_WireInteraction
    {
        private static readonly FieldInfo TargetField =
            typeof(GH_WireInteraction).GetField("m_target",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly IGH_Param _source;
        private readonly bool _fromInput;
        private readonly RectangleF _owner;

        public ShelfWireInteraction(GH_Canvas canvas, GH_CanvasMouseEvent e,
            IGH_Param source, bool fromInput) : base(canvas, e, source)
        {
            _source = source;
            _fromInput = fromInput;
            try
            {
                var root = source?.Attributes?.GetTopLevel;
                _owner = root != null ? root.Bounds : RectangleF.Empty;
            }
            catch
            {
                _owner = RectangleF.Empty;
            }
        }

        public override GH_ObjectResponse RespondToMouseUp(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button != MouseButtons.Left || _source == null)
                return base.RespondToMouseUp(sender, e);

            try
            {
                if (TargetField?.GetValue(this) is IGH_Param)
                    return base.RespondToMouseUp(sender, e);
            }
            catch
            {
            }

            if (!_owner.IsEmpty && _owner.Contains(e.CanvasLocation))
                return base.RespondToMouseUp(sender, e);

            float dx = e.CanvasLocation.X - CanvasPointDown.X;
            float dy = e.CanvasLocation.Y - CanvasPointDown.Y;
            bool moved = dx * dx + dy * dy > 90f;

            if (!moved)
            {
                CanvasHook.SetPending(_source, _fromInput);
                return base.RespondToMouseUp(sender, e);
            }

            if (!SettingsStore.Current.EnablePalette ||
                !CanvasHook.HitTestBlank(sender, e.CanvasLocation))
                return base.RespondToMouseUp(sender, e);

            try
            {
                var screen = sender.PointToScreen(e.ControlLocation);
                sender.ActiveInteraction = null;
                sender.Cursor = Cursors.Default;
                sender.Invalidate();
                PaletteForm.ShowFor(sender, _source, _fromInput, screen, e.CanvasLocation);
                return GH_ObjectResponse.Handled;
            }
            catch
            {
                return base.RespondToMouseUp(sender, e);
            }
        }
    }
}
