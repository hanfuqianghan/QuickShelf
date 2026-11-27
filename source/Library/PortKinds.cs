using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    /// <summary>
    /// Coarse data families used to split the palette into tabs. They mirror
    /// the tab groups of QuickConnection: an exact type tab plus the
    /// compatible Curve/Brep/Geometry/General tabs.
    /// </summary>
    public enum PortKind
    {
        Other,
        Boolean,
        Integer,
        Number,
        Text,
        Point,
        Vector,
        Plane,
        Curve,
        Surface,
        Brep,
        Mesh,
        Box,
        Geometry,
        Colour,
        Interval,
        Path,
        Time,
        Generic,
        Tree,
        Transform,
        Group,
        BooleanOp,
        Default
    }

    public static class PortKinds
    {
        public static readonly string[] SectionNames =
        {
            "布尔 Boolean", "整数 Integer", "数值 Number", "文本 Text",
            "点 Point", "向量 Vector", "平面 Plane", "曲线 Curve",
            "曲面 Surface", "实体 Brep", "网格 Mesh", "箱体 Box",
            "几何 Geometry", "颜色 Colour", "区间 Interval", "路径 Path",
            "时间 Time", "通用 Generic", "其它 Other",
            "树形 Tree", "变化 Transform", "组 Group",
            "布尔运算 BooleanOp", "默认 Default"
        };

        public static string SectionOf(PortKind kind)
        {
            switch (kind)
            {
                case PortKind.Boolean: return SectionNames[0];
                case PortKind.Integer: return SectionNames[1];
                case PortKind.Number: return SectionNames[2];
                case PortKind.Text: return SectionNames[3];
                case PortKind.Point: return SectionNames[4];
                case PortKind.Vector: return SectionNames[5];
                case PortKind.Plane: return SectionNames[6];
                case PortKind.Curve: return SectionNames[7];
                case PortKind.Surface: return SectionNames[8];
                case PortKind.Brep: return SectionNames[9];
                case PortKind.Mesh: return SectionNames[10];
                case PortKind.Box: return SectionNames[11];
                case PortKind.Geometry: return SectionNames[12];
                case PortKind.Colour: return SectionNames[13];
                case PortKind.Interval: return SectionNames[14];
                case PortKind.Path: return SectionNames[15];
                case PortKind.Time: return SectionNames[16];
                case PortKind.Generic: return SectionNames[17];
                case PortKind.Tree: return SectionNames[19];
                case PortKind.Transform: return SectionNames[20];
                case PortKind.Group: return SectionNames[21];
                case PortKind.BooleanOp: return SectionNames[22];
                case PortKind.Default: return SectionNames[23];
                default: return SectionNames[18];
            }
        }

        public static PortKind KindOf(Guid componentGuid)
        {
            if (componentGuid == Guid.Empty) return PortKind.Other;
            try
            {
                if (componentGuid == new Param_Boolean().ComponentGuid) return PortKind.Boolean;
                if (componentGuid == new Param_Integer().ComponentGuid) return PortKind.Integer;
                if (componentGuid == new Param_Number().ComponentGuid) return PortKind.Number;
                if (componentGuid == new Param_String().ComponentGuid) return PortKind.Text;
                if (componentGuid == new Param_Point().ComponentGuid) return PortKind.Point;
                if (componentGuid == new Param_Vector().ComponentGuid) return PortKind.Vector;
                if (componentGuid == new Param_Plane().ComponentGuid) return PortKind.Plane;
                if (componentGuid == new Param_Curve().ComponentGuid ||
                    componentGuid == new Param_Line().ComponentGuid ||
                    componentGuid == new Param_Arc().ComponentGuid ||
                    componentGuid == new Param_Circle().ComponentGuid ||
                    componentGuid == new Param_Rectangle().ComponentGuid) return PortKind.Curve;
                if (componentGuid == new Param_Surface().ComponentGuid) return PortKind.Surface;
                if (componentGuid == new Param_Brep().ComponentGuid) return PortKind.Brep;
                if (componentGuid == new Param_Mesh().ComponentGuid) return PortKind.Mesh;
                if (componentGuid == new Param_Box().ComponentGuid) return PortKind.Box;
                if (componentGuid == new Param_Geometry().ComponentGuid ||
                    componentGuid == new Param_Group().ComponentGuid ||
                    componentGuid == new GH_GeometryCache().ComponentGuid) return PortKind.Geometry;
                if (componentGuid == new Param_Colour().ComponentGuid) return PortKind.Colour;
                if (componentGuid == new Param_Interval().ComponentGuid ||
                    componentGuid == new Param_Interval2D().ComponentGuid) return PortKind.Interval;
                if (componentGuid == new Param_Time().ComponentGuid) return PortKind.Time;
                if (componentGuid == new Param_GenericObject().ComponentGuid) return PortKind.Generic;
            }
            catch
            {
            }
            return PortKind.Other;
        }

        public static PortKind KindOf(IGH_Param param)
        {
            if (param == null) return PortKind.Other;
            try
            {
                var kind = KindOf(((IGH_DocumentObject)param).ComponentGuid);
                if (kind != PortKind.Other) return kind;
            }
            catch
            {
            }
            return KindOfTypeName(param.TypeName);
        }

        public static PortKind KindOfTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return PortKind.Other;
            string text = typeName.ToLowerInvariant();
            if (text.Contains("相交布尔") || text.Contains("布尔运算") ||
                text.Contains("booleanoperation") || text.Contains("booleansplit") ||
                text.Contains("booleanunion") || text.Contains("booleandifference") ||
                text.Contains("booleanintersection"))
                return PortKind.BooleanOp;
            if (text.Contains("布尔")) return PortKind.Boolean;
            if (text.Contains("整数")) return PortKind.Integer;
            if (text.Contains("数值") || text.Contains("数学") || text.Contains("数字") ||
                text == "数" || text.Contains("math") || text.Contains("number") ||
                text.Contains("integer") || text.Contains("double") || text.Contains("float") ||
                text.Contains("addition") || text.Contains("subtraction") ||
                text.Contains("multiplication") || text.Contains("division") ||
                text.Contains("massaddition") || text.Contains("random") ||
                text.Contains("domain") || text.Contains("operator"))
                return PortKind.Number;
            if (text.Contains("文本") || text.Contains("字符串")) return PortKind.Text;
            if (text.Contains("点")) return PortKind.Point;
            if (text.Contains("向量")) return PortKind.Vector;
            if (text.Contains("平面")) return PortKind.Plane;
            if (text.Contains("曲线")) return PortKind.Curve;
            if (text.Contains("曲面")) return PortKind.Surface;
            if (text.Contains("实体") || text.Contains(" brep")) return PortKind.Brep;
            if (text.Contains("网格")) return PortKind.Mesh;
            if (text.Contains("箱体")) return PortKind.Box;
            if (text.Contains("几何")) return PortKind.Geometry;
            if (text.Contains("颜色")) return PortKind.Colour;
            if (text.Contains("区间")) return PortKind.Interval;
            if (text.Contains("路径")) return PortKind.Path;
            if (text.Contains("时间") || text.Contains("日期")) return PortKind.Time;
            bool listAlias = text.Contains("list") && !text.Contains("listbox") &&
                !text.Contains("listlength");
            if (text.Contains("树形") || text.Contains("数据树") || text.Contains("列表") ||
                text.Contains("数组") || text == "树" || text.Contains("tree") ||
                listAlias || text.Contains("graft") || text.Contains("flatten") ||
                text.Contains("shiftlist") || text.Contains("listitem") ||
                text.Contains("insertitems") || text.Contains("replaceitems") ||
                text.Contains("stackdata") || text.Contains("cullpattern") ||
                text.Contains("dispatch") || text.Contains("mergevariable"))
                return PortKind.Tree;
            if (text.Contains("变化") || text.Contains("transform") ||
                text.Contains("xform") || text.Contains("component_move") ||
                text.Contains("move") || text.Contains("rotate") ||
                text.Contains("scale") || text.Contains("fillet") ||
                text.Contains("offset") || text.Contains("mapto") ||
                text.Contains("bridge") || text.Contains("rebuildsurface"))
                return PortKind.Transform;
            if (text == "组" || text.Contains("组、") || text.Contains("group") ||
                text.Contains("cluster") || text.Contains(" GH_Cluster"))
                return PortKind.Group;
            if (text.Contains("默认") || text == "default" || text.Contains("panel") ||
                text.Contains("relay") || text.Contains("parameter"))
                return PortKind.Default;
            if (text.Contains("通用")) return PortKind.Generic;
            if (text.Contains("boolean") || text.Contains("bool")) return PortKind.Boolean;
            if (text.Contains("string") || text.Contains("text")) return PortKind.Text;
            if (text.Contains("point")) return PortKind.Point;
            if (text.Contains("vector")) return PortKind.Vector;
            if (text.Contains("plane")) return PortKind.Plane;
            if (text.Contains("curve") || text.Contains("polyline") ||
                text.Contains("arc") || text.Contains("circle") ||
                text.Contains("rectangle") || text.Contains("line")) return PortKind.Curve;
            if (text.Contains("surface")) return PortKind.Surface;
            if (text.Contains("brep")) return PortKind.Brep;
            if (text.Contains("mesh")) return PortKind.Mesh;
            if (text.Contains("box")) return PortKind.Box;
            if (text.Contains("geometry")) return PortKind.Geometry;
            if (text.Contains("colour") || text.Contains("color")) return PortKind.Colour;
            if (text.Contains("interval")) return PortKind.Interval;
            if (text.Contains("path")) return PortKind.Path;
            if (text.Contains("time") || text.Contains("date")) return PortKind.Time;
            if (text.Contains("generic") || text.Contains("object")) return PortKind.Generic;
            return PortKind.Other;
        }

        /// <summary>
        /// Sections to show for a dragged wire: the exact port type first,
        /// then the compatible families used by QuickConnection.
        /// </summary>
        public static List<string> SectionsFor(IGH_Param source, bool fromInput)
        {
            var result = new List<string>();
            if (source == null) return result;

            PortKind exact = KindOf(source);
            AddSection(result, SectionOf(exact));

            // Geometry families are compatible in one direction: a Curve
            // output can feed a Geometry input, a Surface/Brep can feed a
            // Geometry input, and any Geometry output can feed curve,
            // surface, brep, mesh or box inputs. Show both directions and
            // let Grasshopper decide whether a specific wire is legal.
            switch (exact)
            {
                case PortKind.Point:
                case PortKind.Vector:
                case PortKind.Plane:
                case PortKind.Curve:
                case PortKind.Surface:
                case PortKind.Brep:
                case PortKind.Mesh:
                case PortKind.Box:
                case PortKind.Geometry:
                    AddSection(result, SectionOf(PortKind.Curve));
                    AddSection(result, SectionOf(PortKind.Surface));
                    AddSection(result, SectionOf(PortKind.Brep));
                    AddSection(result, SectionOf(PortKind.Mesh));
                    AddSection(result, SectionOf(PortKind.Box));
                    AddSection(result, SectionOf(PortKind.Geometry));
                    break;
            }

            AddSection(result, SectionOf(PortKind.Generic));
            AddSection(result, SectionOf(PortKind.Other));

            if (exact == PortKind.Tree || IsTree(source.TypeName))
                AddSection(result, SectionOf(PortKind.Tree));

            try
            {
                bool list = fromInput ? source.VolatileDataCount > 1
                    : source.VolatileData.PathCount > 1;
                if (list) AddSection(result, "列表 List");
            }
            catch
            {
            }
            return result;
        }

        /// <summary>
        /// A favourite is wire-compatible with a dragged port when it owns a
        /// port of the same family on the opposite side: an output drag needs
        /// an input, an input drag needs an output.
        /// </summary>
        public static bool WireCompatible(ShelfItem item, IGH_Param source,
            bool fromInput)
        {
            if (item == null || source == null) return false;
            var sourceKind = KindOf(source);
            if (sourceKind == PortKind.Other) return true;

            foreach (var obj in item.Objects ?? new List<ShelfObject>())
            {
                if (obj == null) continue;
                var kind = KindOf(obj.Guid);
                if (kind == PortKind.Other) kind = KindOfTypeName(obj.TypeName);
                if (kind == PortKind.Other) continue;
                if (kind == sourceKind) return true;
                // Geometry families are mutually compatible, matching the
                // extra tabs QuickConnection shows for curves and breps.
                if (IsGeometry(kind) && IsGeometry(sourceKind)) return true;
            }
            return false;
        }

        private static bool IsGeometry(PortKind kind)
        {
            switch (kind)
            {
                case PortKind.Point:
                case PortKind.Vector:
                case PortKind.Plane:
                case PortKind.Curve:
                case PortKind.Surface:
                case PortKind.Brep:
                case PortKind.Mesh:
                case PortKind.Box:
                case PortKind.Geometry:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// A favourite's section can be a free-form name chosen by the user.
        /// Match it against a port family by checking the primary object's
        /// GUID and type name as well as the section text itself.
        /// </summary>
        public static PortKind KindOf(ShelfItem item)
        {
            if (item == null) return PortKind.Other;
            var kind = KindOfTypeName(item.Section);
            if (kind != PortKind.Other) return kind;
            if (item.Objects != null && item.Objects.Count > 0)
            {
                var primary = item.Objects[0];
                kind = KindOf(primary.Guid);
                if (kind != PortKind.Other) return kind;
                kind = KindOfTypeName(primary.TypeName);
                if (kind != PortKind.Other) return kind;
            }
            return KindOfTypeName(item.PreferredOutput ?? item.PreferredInput);
        }

        /// <summary>
        /// Resolve a port kind from an item's captured component type name.
        /// This is the reliable path for libraries whose sections use custom
        /// names: the stored GUID or AssemblyQualifiedName still identifies
        /// the parameter/component family.
        /// </summary>
        public static PortKind KindOfObject(ShelfItem item)
        {
            if (item?.Objects == null || item.Objects.Count == 0)
            {
                var text = item.Name + " " + item.Notes + " " + item.Section;
                return KindOfTypeName(text);
            }
            foreach (var obj in item.Objects)
            {
                if (obj == null) continue;
                var kind = KindOf(obj.Guid);
                if (kind != PortKind.Other) return kind;
                kind = KindOfTypeName(obj.TypeName + " " + item.Name +
                    " " + item.Notes + " " + item.Section);
                if (kind != PortKind.Other) return kind;
            }
            return KindOfTypeName(item.Name + " " + item.Notes + " " + item.Section);
        }

        /// <summary>
        /// Find the first library section whose favourites match this port
        /// kind. Used when the user's sections are named freely (e.g.
        /// "r平面" instead of "平面 Plane").
        /// </summary>
        public static string FindSectionFor(ShelfLibrary library, PortKind kind)
        {
            if (library?.Items == null) return null;
            foreach (var section in library.Sections)
            {
                if (string.IsNullOrEmpty(section) ||
                    KindOfTypeName(section) != kind) continue;
                if (library.Items.Any(i => i != null &&
                    string.Equals(string.IsNullOrEmpty(i.Section) ? "Favourites" : i.Section,
                        section, StringComparison.OrdinalIgnoreCase)))
                    return section;
            }
            var scores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var emptyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var section in library.Sections)
            {
                if (!string.IsNullOrEmpty(section) &&
                    !library.Items.Any(i => i != null &&
                        string.Equals(string.IsNullOrEmpty(i.Section) ? "Favourites" : i.Section,
                            section, StringComparison.OrdinalIgnoreCase)))
                    emptyCounts[section] = 0;
            }

            foreach (var item in library.Items)
            {
                if (item == null) continue;
                string section = string.IsNullOrEmpty(item.Section)
                    ? "Favourites" : item.Section;
                int score = 0;

                var itemKind = KindOfObject(item);
                if (kind == PortKind.Tree && itemKind == PortKind.Number &&
                    !string.Equals(section, "数", StringComparison.OrdinalIgnoreCase))
                    score += 8;
                else if (itemKind == kind) score += item.IsGroup ? 3 : 8;
                else if (kind == PortKind.Number &&
                    itemKind == PortKind.Number)
                    score += 12;
                else if (IsGeometry(itemKind) && IsGeometry(kind))
                    score += item.IsGroup ? 1 : 2;

                var sectionKind = KindOfTypeName(section);
                if (sectionKind == kind) score += 7;
                else if (IsGeometry(sectionKind) && IsGeometry(kind)) score += 1;

                if (score <= 0) continue;
                scores[section] = scores.TryGetValue(section, out var old) ? old + score : score;
                counts[section] = counts.TryGetValue(section, out var count) ? count + 1 : 1;
            }

            string best = null;
            int bestScore = int.MinValue;
            int bestCount = -1;
            foreach (var section in library.Sections)
            {
                if (!scores.TryGetValue(section, out var score))
                {
                    if (emptyCounts.ContainsKey(section) &&
                        KindOfTypeName(section) == kind)
                    {
                        score = 5;
                        counts[section] = 0;
                    }
                    else continue;
                }
                counts.TryGetValue(section, out var count);
                if (score > bestScore ||
                    (score == bestScore && count > bestCount))
                {
                    best = section;
                    bestScore = score;
                    bestCount = count;
                }
            }
            if (best != null) return best;
            foreach (var pair in scores.OrderByDescending(p => p.Value))
                return pair.Key;
            return null;
        }

        private static void AddSection(List<string> sections, string section)
        {
            if (!string.IsNullOrEmpty(section) && !sections.Contains(section,
                    StringComparer.OrdinalIgnoreCase))
                sections.Add(section);
        }

        private static bool IsTree(string name)
        {
            return KindOfTypeName(name) == PortKind.Tree;
        }
    }
}
