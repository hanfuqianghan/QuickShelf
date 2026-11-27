using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickShelf
{
    public sealed class DuplicateRemovalResult
    {
        public int Removed { get; }
        public int Remaining { get; }

        public DuplicateRemovalResult(int removed, int remaining)
        {
            Removed = removed;
            Remaining = remaining;
        }
    }

    public static class LibraryMaintenance
    {
        private static readonly Regex AttributesChunk = new Regex(
            @"<chunk\s+name=""Attributes"".*?</chunk>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline |
            RegexOptions.Compiled);

        private static readonly Regex InstanceGuidItem = new Regex(
            @"<item\s+name=""InstanceGuid"".*?</item>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline |
            RegexOptions.Compiled);

        private static readonly Regex SourceItem = new Regex(
            @"<item\s+name=""Source"".*?</item>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline |
            RegexOptions.Compiled);

        private static readonly Regex SelectedItem = new Regex(
            @"<item\s+name=""Selected"".*?</item>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline |
            RegexOptions.Compiled);

        public static DuplicateRemovalResult RemoveDuplicates(ShelfLibrary library)
        {
            if (library == null) throw new ArgumentNullException(nameof(library));

            library.EnsureSections();
            var remove = new HashSet<ShelfItem>();
            var kept = new Dictionary<string, ShelfItem>(StringComparer.Ordinal);
            foreach (var item in library.Items.ToList())
            {
                if (item == null) continue;
                string signature = Signature(item);
                if (kept.TryGetValue(signature, out ShelfItem original))
                {
                    original.MergeCustomizationFrom(item);
                    remove.Add(item);
                }
                else
                {
                    kept.Add(signature, item);
                }
            }

            if (remove.Count > 0)
                library.Items.RemoveAll(item => item == null || remove.Contains(item));

            return new DuplicateRemovalResult(remove.Count, library.Items.Count);
        }

        public static string Signature(ShelfItem item)
        {
            if (item == null) return "";

            var text = new StringBuilder();
            text.Append(item.Objects?.Count ?? 0).Append('|');
            foreach (var obj in item.Objects ?? Enumerable.Empty<ShelfObject>())
            {
                if (obj == null)
                {
                    text.Append("null|");
                    continue;
                }

                text.Append(obj.Guid.ToString("N")).Append('|')
                    .Append(obj.TypeName ?? "").Append('|')
                    .Append(CanonicalXml(obj.Xml)).Append('|');
            }

            text.Append('#');
            var wires = new List<string>();
            foreach (var wire in item.Wires ?? Enumerable.Empty<ShelfWire>())
            {
                if (wire == null) continue;
                wires.Add(wire.From + ":" + wire.FromPort + ">" +
                          wire.To + ":" + wire.ToPort);
            }
            wires.Sort(StringComparer.Ordinal);
            foreach (string wire in wires)
                text.Append(wire).Append('|');

            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(
                    Encoding.UTF8.GetBytes(text.ToString()));
                return Convert.ToBase64String(hash);
            }
        }

        private static string CanonicalXml(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) return "";
            string normalized = xml.Replace("\r\n", "\n").Replace('\r', '\n');
            normalized = AttributesChunk.Replace(normalized, "");
            normalized = InstanceGuidItem.Replace(normalized, "");
            normalized = SourceItem.Replace(normalized, "");
            normalized = SelectedItem.Replace(normalized, "");
            return Regex.Replace(normalized, @">\s+<", "><").Trim();
        }
    }
}
