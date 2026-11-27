using System;
using System.Drawing;

namespace QuickShelf
{
    /// <summary>
    /// Creating a Font throws ArgumentException when the family exists but the
    /// requested style does not. "Segoe UI Semibold" has no italic face, and
    /// headless Windows images can ship only the regular Segoe UI face, so
    /// every UI surface that asks for Bold/Italic has to degrade instead of
    /// failing. A throw inside a paint handler takes the whole canvas down.
    /// </summary>
    internal static class Fonts
    {
        private static readonly string[] Families =
        {
            "Segoe UI", "Microsoft YaHei UI", "Tahoma", "Arial"
        };

        public static Font Create(string family, float size, FontStyle style,
            GraphicsUnit unit = GraphicsUnit.Point)
        {
            var preferred = new[] { family, "Segoe UI", "Microsoft YaHei UI",
                "Tahoma", "Arial" };
            foreach (string name in preferred)
            {
                if (string.IsNullOrEmpty(name)) continue;
                Font font = TryCreate(name, size, style, unit);
                if (font != null) return font;
                font = TryCreate(name, size, FontStyle.Regular, unit);
                if (font != null) return font;
            }
            return new Font(FontFamily.GenericSansSerif, size,
                FontStyle.Regular, unit);
        }

        public static Font Create(FontFamily family, float size,
            FontStyle style, GraphicsUnit unit = GraphicsUnit.Point)
        {
            if (family == null)
                return Create((string)null, size, style, unit);
            Font font = TryCreate(family, size, style, unit);
            if (font != null) return font;
            font = TryCreate(family, size, FontStyle.Regular, unit);
            if (font != null) return font;
            return Create((string)null, size, style, unit);
        }

        /// <summary>
        /// Restyles an existing font, e.g. to italicise the canvas label font.
        /// Falls back to the unstyled original so callers always get a usable
        /// font back.
        /// </summary>
        public static Font Restyle(Font basis, FontStyle style)
        {
            if (basis == null) return Create((string)null, 11f, style);
            try
            {
                return new Font(basis, style);
            }
            catch (ArgumentException)
            {
            }
            try
            {
                return new Font(basis, FontStyle.Regular);
            }
            catch (ArgumentException)
            {
                return Create(basis.FontFamily, basis.Size, FontStyle.Regular,
                    basis.Unit);
            }
        }

        private static Font TryCreate(string family, float size,
            FontStyle style, GraphicsUnit unit)
        {
            try
            {
                return new Font(family, size, style, unit);
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Font TryCreate(FontFamily family, float size,
            FontStyle style, GraphicsUnit unit)
        {
            try
            {
                return new Font(family, size, style, unit);
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
