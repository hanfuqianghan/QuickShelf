using System;
using System.Drawing;

namespace QuickShelf
{
    /// <summary>
    /// Single translation from the persisted settings to the snap engine.
    /// Screen pixel strengths are divided by the zoom so a snap feels the same
    /// at every zoom level, which is how Polymita defines its strengths.
    /// </summary>
    internal static class SnapSettings
    {
        internal static bool SnapEnabled(AppSettings settings)
        {
            return settings != null &&
                   settings.EnableSnapping &&
                   (settings.EnableCanvasSnap || settings.SnapGroupsEnabled ||
                    settings.SnapWiresEnabled);
        }

        internal static SnapOptions FromSettings(AppSettings settings,
            float zoom)
        {
            zoom = Math.Max(0.05f, zoom);
            bool enabled = settings != null && settings.EnableSnapping;
            bool groupsAsUnit = settings?.SnapGroupsAsUnit ?? true;

            return new SnapOptions
            {
                CellsEnabled = enabled &&
                               settings.EnableCanvasSnap &&
                               settings.SnapCellsEnabled,
                EdgesEnabled = enabled && settings.SnapToEdges,
                CentersEnabled = enabled && settings.SnapToCenters,
                EdgeStrength = Math.Max(0, settings.SnapEdgeStrength) / zoom,
                CenterStrength = Math.Max(0, settings.SnapCenterStrength) / zoom,
                CellSearchRadius =
                    Math.Max(1, settings.SnapCellSearchRadius) / zoom,
                WiresEnabled = enabled && settings.SnapWiresEnabled,
                WireStrength = Math.Max(0, settings.SnapWireStrength) / zoom,
                GroupsEnabled = enabled && settings.SnapGroupsEnabled,
                GroupRadius = Math.Max(1, settings.SnapGroupSearchRadius) / zoom,
                GroupEdgesEnabled = enabled && settings.SnapGroupEdgesEnabled,
                GroupEdgeStrength =
                    Math.Max(0, settings.SnapGroupEdgeStrength) / zoom,
                GroupCentersEnabled = enabled && settings.SnapGroupCentersEnabled,
                GroupCenterStrength =
                    Math.Max(0, settings.SnapGroupCenterStrength) / zoom,
                EdgeColor = Color.FromArgb(settings.SnapEdgeGuideColor),
                CenterColor = Color.FromArgb(settings.SnapCenterGuideColor),
                WireColor = Color.FromArgb(settings.SnapWireGuideColor),
                GroupEdgeColor =
                    Color.FromArgb(settings.SnapGroupEdgeGuideColor),
                GroupCenterColor =
                    Color.FromArgb(settings.SnapGroupCenterGuideColor),
                EdgeWidth = settings.SnapEdgeGuideWidth,
                CenterWidth = settings.SnapCenterGuideWidth,
                WireWidth = settings.SnapWireGuideWidth,
                GroupEdgeWidth = settings.SnapGroupEdgeGuideWidth,
                GroupCenterWidth = settings.SnapGroupCenterGuideWidth,
                EdgeStyle = settings.SnapEdgeGuideStyle,
                CenterStyle = settings.SnapCenterGuideStyle,
                WireStyleKind = settings.SnapWireGuideStyle,
                GroupEdgeStyle = settings.SnapGroupEdgeGuideStyle,
                GroupCenterStyle = settings.SnapGroupCenterGuideStyle,
                GroupsAsUnit = groupsAsUnit
            };
        }
    }
}
