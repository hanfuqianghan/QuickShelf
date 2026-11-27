using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using Grasshopper;
using Grasshopper.Kernel;

namespace QuickShelf
{
    internal static class StarterLibrary
    {
        private static readonly (string Section, string[] Names)[] Seed =
        {
            ("Data", new[]
            {
                "Number Slider", "Panel", "Boolean Toggle", "Construct Point",
                "Number", "Integer", "Text"
            }),
            ("Lists", new[]
            {
                "List Item", "Merge", "Series", "Shift List", "Sort List",
                "Cull Pattern", "Dispatch", "List Length"
            }),
            ("Geometry", new[]
            {
                "Move", "Loft", "Area", "Divide Curve", "Boundary Surfaces",
                "Deconstruct Brep", "Bounding Box"
            }),
            ("Curves", new[]
            {
                "Circle", "Line", "Offset Curve", "Curve", "Polyline"
            }),
            ("Display", new[]
            {
                "Colour Swatch", "Custom Preview", "Text Tag", "Gradient"
            })
        };

        public static ShelfLibrary Build()
        {
            var library = new ShelfLibrary();
            var seen = new HashSet<Guid>();

            foreach (var group in Seed)
            {
                if (!library.Sections.Contains(group.Section))
                    library.Sections.Add(group.Section);

                foreach (string name in group.Names)
                {
                    var proxy = FindProxy(name);
                    if (proxy == null) continue;
                    if (!seen.Add(proxy.Guid)) continue;

                    library.Items.Add(new ShelfItem
                    {
                        Name = proxy.Desc != null && !string.IsNullOrEmpty(proxy.Desc.Name)
                            ? proxy.Desc.Name
                            : name,
                        Section = group.Section,
                        Notes = proxy.Desc != null ? proxy.Desc.Description : "",
                        Icon = EncodeIcon(proxy.Icon),
                        Objects = new List<ShelfObject>
                        {
                            new ShelfObject { Guid = proxy.Guid, X = 0, Y = 0 }
                        }
                    });
                }
            }

            if (library.Items.Count == 0)
            {
                library.Sections.Add("Favourites");
            }
            return library;
        }

        private static IGH_ObjectProxy FindProxy(string name)
        {
            try
            {
                var server = Instances.ComponentServer;
                if (server == null) return null;
                var exact = server.ObjectProxies.FirstOrDefault(p =>
                    p != null && p.Desc != null &&
                    string.Equals(p.Desc.Name, name, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;
                return server.ObjectProxies.FirstOrDefault(p =>
                    p != null && p.Desc != null &&
                    p.Desc.Name != null &&
                    p.Desc.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch
            {
                return null;
            }
        }

        public static string EncodeIcon(Bitmap bitmap)
        {
            if (bitmap == null) return null;
            try
            {
                using (var stream = new MemoryStream())
                {
                    bitmap.Save(stream, ImageFormat.Png);
                    return Convert.ToBase64String(stream.ToArray());
                }
            }
            catch
            {
                return null;
            }
        }

        public static Bitmap DecodeIcon(string base64)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            try
            {
                byte[] bytes = Convert.FromBase64String(base64);
                using (var stream = new MemoryStream(bytes))
                using (var source = Image.FromStream(stream))
                {
                    // Image.FromStream keeps the stream alive and decodes
                    // lazily, so a bitmap built straight from it can render
                    // blank once the stream is gone (GDI+ then has no pixel
                    // data to read). Copy the pixels into a bitmap we own so
                    // the icon survives for as long as it is cached.
                    var copy = new Bitmap(source.Width, source.Height,
                        PixelFormat.Format32bppArgb);
                    using (var graphics = Graphics.FromImage(copy))
                    {
                        graphics.CompositingMode =
                            CompositingMode.SourceCopy;
                        graphics.InterpolationMode =
                            InterpolationMode.NearestNeighbor;
                        graphics.PixelOffsetMode =
                            PixelOffsetMode.Half;
                        graphics.DrawImage(source, new Rectangle(0, 0,
                            copy.Width, copy.Height));
                    }
                    return copy;
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Resolves the bitmap a favourite should be drawn with.
        ///
        /// The icon editor writes a replacement into LeftIcon/RightIcon and
        /// leaves Icon holding the stock bitmap captured from the battery. The
        /// library editor and the palette used to read those fields in
        /// different orders, so a custom icon showed up in one surface and not
        /// the other. Both now go through here, with the live component icon as
        /// the last resort for items saved before any bitmap was stored.
        /// </summary>
        public static Bitmap ResolveIcon(ShelfItem item)
        {
            if (item == null) return null;
            Bitmap bitmap = DecodeIcon(item.LeftIcon) ??
                            DecodeIcon(item.RightIcon) ??
                            DecodeIcon(item.Icon);
            if (bitmap != null) return bitmap;
            if (item.PrimaryGuid == Guid.Empty) return null;
            try
            {
                return Instances.ComponentServer.EmitObjectIcon(item.PrimaryGuid);
            }
            catch
            {
                return null;
            }
        }
    }
}
