using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper;
using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class BatchCaptureEntry
    {
        public IGH_DocumentObject Object { get; }
        public string Name { get; set; }

        public BatchCaptureEntry(IGH_DocumentObject obj, string name)
        {
            Object = obj ?? throw new ArgumentNullException(nameof(obj));
            Name = string.IsNullOrWhiteSpace(name) ? "Battery" : name.Trim();
        }
    }

    public static class BatchCapture
    {
        public static List<BatchCaptureEntry> CreateEntries(
            IEnumerable<IGH_DocumentObject> selection)
        {
            return Recipe.FlattenSelection(selection)
                .OrderBy(obj => obj.Attributes?.Pivot.Y ?? 0f)
                .ThenBy(obj => obj.Attributes?.Pivot.X ?? 0f)
                .Select(obj => new BatchCaptureEntry(obj,
                    string.IsNullOrWhiteSpace(obj.Name) ? "Battery" : obj.Name))
                .ToList();
        }

        public static Bitmap IconOf(IGH_DocumentObject obj)
        {
            if (obj == null) return null;
            try
            {
                if (obj.Icon_24x24 != null) return obj.Icon_24x24;
            }
            catch
            {
            }
            try
            {
                return Instances.ComponentServer.EmitObjectIcon(obj.ComponentGuid);
            }
            catch
            {
                return null;
            }
        }

        public static List<ShelfItem> Capture(ShelfLibrary library,
            IEnumerable<BatchCaptureEntry> entries, string section,
            bool keepSettings)
        {
            if (library == null) throw new ArgumentNullException(nameof(library));
            var result = new List<ShelfItem>();
            var valid = (entries ?? Enumerable.Empty<BatchCaptureEntry>())
                .Where(entry => entry?.Object != null)
                .ToList();
            if (valid.Count == 0) return result;

            section = string.IsNullOrWhiteSpace(section)
                ? "Favourites"
                : section.Trim();
            bool sectionAdded = library.Sections.Contains(section,
                StringComparer.OrdinalIgnoreCase);
            if (!sectionAdded) library.Sections.Add(section);

            foreach (var entry in valid)
            {
                string name = ShelfLibrary.UniqueName(library.Items,
                    entry.Name);
                var item = Recipe.Capture(name, section,
                    new[] { entry.Object }, keepSettings);
                if (item == null || item.Objects.Count == 0) continue;
                item.Name = ShelfLibrary.UniqueName(library.Items, name);
                library.Items.Add(item);
                result.Add(item);
            }
            return result;
        }

        public static void CaptureToStore(IEnumerable<IGH_DocumentObject> selection,
            string section, bool keepSettings, out int captured)
        {
            var entries = CreateEntries(selection);
            var saved = Capture(LibraryStore.Library, entries, section,
                keepSettings);
            if (saved.Count > 0) LibraryStore.Save();
            captured = saved.Count;
        }
    }
}
