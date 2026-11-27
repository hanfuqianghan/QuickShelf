using System;
using System.Collections.Generic;
using System.Linq;
#if NET48
using JsonIgnore = Newtonsoft.Json.JsonIgnoreAttribute;
#else
using JsonIgnore = System.Text.Json.Serialization.JsonIgnoreAttribute;
#endif

namespace QuickShelf
{
    public sealed class ShelfObject
    {
        public Guid Guid { get; set; }
        public string TypeName { get; set; }
        public string Xml { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
    }

    public sealed class ShelfWire
    {
        public int From { get; set; }
        public int FromPort { get; set; } = -1;
        public int To { get; set; }
        public int ToPort { get; set; } = -1;
    }

    public sealed class ShelfItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "Untitled";
        public string Section { get; set; } = "Favourites";
        public string Notes { get; set; } = "";
        public string Icon { get; set; }
        public string LeftIcon { get; set; }
        public string RightIcon { get; set; }
        public string LeftIconName { get; set; }
        public string RightIconName { get; set; }
        public string PreferredInput { get; set; }
        public string PreferredOutput { get; set; }
        public int PreferredInputObject { get; set; } = -1;
        public int PreferredInputPort { get; set; } = -1;
        public int PreferredOutputObject { get; set; } = -1;
        public int PreferredOutputPort { get; set; } = -1;
        public int PortIndex { get; set; } = -1;
        public bool IsInput { get; set; }
        public DateTime Used { get; set; } = DateTime.MinValue;
        public List<ShelfObject> Objects { get; set; } = new List<ShelfObject>();
        public List<ShelfWire> Wires { get; set; } = new List<ShelfWire>();

        [JsonIgnore]
        public bool IsGroup => Objects != null && Objects.Count > 1;

        [JsonIgnore]
        public Guid PrimaryGuid => Objects != null && Objects.Count > 0 ? Objects[0].Guid : Guid.Empty;

        [JsonIgnore]
        public bool HasPairedIcon =>
            !string.IsNullOrEmpty(LeftIcon) && !string.IsNullOrEmpty(RightIcon);

        [JsonIgnore]
        public string KindLabel => IsGroup ? "组" : "组件";

        public void CopyCustomizationFrom(ShelfItem other)
        {
            if (other == null) return;
            LeftIcon = other.LeftIcon;
            RightIcon = other.RightIcon;
            LeftIconName = other.LeftIconName;
            RightIconName = other.RightIconName;
            PreferredInput = other.PreferredInput;
            PreferredOutput = other.PreferredOutput;
            PreferredInputObject = other.PreferredInputObject;
            PreferredInputPort = other.PreferredInputPort;
            PreferredOutputObject = other.PreferredOutputObject;
            PreferredOutputPort = other.PreferredOutputPort;
        }

        public void MergeCustomizationFrom(ShelfItem other)
        {
            if (other == null) return;

            if (string.IsNullOrWhiteSpace(Icon)) Icon = other.Icon;
            if (string.IsNullOrWhiteSpace(LeftIcon)) LeftIcon = other.LeftIcon;
            if (string.IsNullOrWhiteSpace(RightIcon)) RightIcon = other.RightIcon;
            if (string.IsNullOrWhiteSpace(LeftIconName)) LeftIconName = other.LeftIconName;
            if (string.IsNullOrWhiteSpace(RightIconName)) RightIconName = other.RightIconName;
            if (string.IsNullOrWhiteSpace(Notes)) Notes = other.Notes;
            if (string.IsNullOrWhiteSpace(PreferredInput)) PreferredInput = other.PreferredInput;
            if (string.IsNullOrWhiteSpace(PreferredOutput)) PreferredOutput = other.PreferredOutput;

            if (PreferredInputObject < 0 && other.PreferredInputObject >= 0)
            {
                PreferredInputObject = other.PreferredInputObject;
                PreferredInputPort = other.PreferredInputPort;
            }
            if (PreferredOutputObject < 0 && other.PreferredOutputObject >= 0)
            {
                PreferredOutputObject = other.PreferredOutputObject;
                PreferredOutputPort = other.PreferredOutputPort;
            }
            if (PortIndex < 0 && other.PortIndex >= 0)
            {
                PortIndex = other.PortIndex;
                IsInput = other.IsInput;
            }
        }

        public void ClearPreferredPorts()
        {
            PreferredInput = null;
            PreferredOutput = null;
            PreferredInputObject = -1;
            PreferredInputPort = -1;
            PreferredOutputObject = -1;
            PreferredOutputPort = -1;
        }

        public bool Matches(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            query = query.Trim();
            return Contains(Name, query) || Contains(Section, query) || Contains(Notes, query);
        }

        public bool Matches(string query, string sectionPrefix)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;

            // The prefix itself may be a space, so it has to be matched
            // against the raw text before any trimming happens.
            sectionPrefix = sectionPrefix ?? "";
            bool spacePrefix = sectionPrefix.Length == 1 &&
                               sectionPrefix[0] == ' ';
            if (spacePrefix)
            {
                if (query.Length > 0 && query[0] == ' ')
                {
                    string section = query.Substring(1).Trim();
                    return section.Length == 0 || Contains(Section, section);
                }
            }
            else
            {
                sectionPrefix = sectionPrefix.Trim();
                if (sectionPrefix.Length > 0 &&
                    query.TrimStart().StartsWith(sectionPrefix,
                        StringComparison.OrdinalIgnoreCase))
                {
                    string section = query.TrimStart()
                        .Substring(sectionPrefix.Length).Trim();
                    return section.Length == 0 || Contains(Section, section);
                }
            }
            return Matches(query.Trim());
        }

        private static bool Contains(string text, string query)
        {
            return !string.IsNullOrEmpty(text) &&
                   text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public sealed class ShelfLibrary
    {
        public int Version { get; set; } = 1;
        public List<string> Sections { get; set; } = new List<string>();
        public List<ShelfItem> Items { get; set; } = new List<ShelfItem>();
        public void EnsureSections()
        {
            if (Sections == null) Sections = new List<string>();
            foreach (var item in Items)
            {
                if (item == null) continue;
                if (string.IsNullOrWhiteSpace(item.Section)) item.Section = "Favourites";
                if (!Sections.Contains(item.Section, StringComparer.OrdinalIgnoreCase))
                    Sections.Add(item.Section);
            }
        }

        public IEnumerable<ShelfItem> InSection(string section)
        {
            return Items.Where(i => i != null &&
                string.Equals(i.Section, section, StringComparison.OrdinalIgnoreCase));
        }

        public static string UniqueName(IEnumerable<ShelfItem> items, string wanted)
        {
            wanted = string.IsNullOrWhiteSpace(wanted) ? "Favourite" : wanted.Trim();
            var existing = new HashSet<string>(items.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(wanted)) return wanted;
            for (int i = 2; i < 1000; i++)
            {
                string candidate = wanted + " " + i;
                if (!existing.Contains(candidate)) return candidate;
            }
            return wanted + " " + Guid.NewGuid().ToString("N").Substring(0, 4);
        }
    }
}
