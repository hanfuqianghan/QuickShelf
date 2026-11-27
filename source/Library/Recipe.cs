using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GH_IO.Serialization;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    public static class Recipe
    {
        public static ShelfItem Capture(string name, string section,
            IEnumerable<IGH_DocumentObject> selection, bool keepSettings = true)
        {
            var objects = ExpandSelection(selection);
            if (objects.Count == 0) return null;

            float minX = objects.Min(o => o.Attributes.Pivot.X);
            float minY = objects.Min(o => o.Attributes.Pivot.Y);

            var item = new ShelfItem
            {
                Name = name,
                Section = section,
                Icon = StarterLibrary.EncodeIcon(objects[0].Icon_24x24)
            };

            var sourceMap = new Dictionary<IGH_Param, (int Index, int Port)>();

            for (int i = 0; i < objects.Count; i++)
            {
                var obj = objects[i];
                var data = new ShelfObject
                {
                    Guid = obj.ComponentGuid,
                    TypeName = obj.GetType().AssemblyQualifiedName,
                    Xml = keepSettings ? Serialize(obj) : null,
                    X = obj.Attributes.Pivot.X - minX,
                    Y = obj.Attributes.Pivot.Y - minY
                };
                item.Objects.Add(data);

                if (obj is IGH_Component component)
                {
                    for (int p = 0; p < component.Params.Output.Count; p++)
                        sourceMap[component.Params.Output[p]] = (i, p);
                }
                else if (obj is IGH_Param param)
                {
                    sourceMap[param] = (i, -1);
                }
            }

            for (int i = 0; i < objects.Count; i++)
            {
                foreach (var target in Targets(objects[i]))
                {
                    foreach (var source in target.Param.Sources)
                    {
                        if (source == null) continue;
                        if (!sourceMap.TryGetValue(source, out var from)) continue;
                        item.Wires.Add(new ShelfWire
                        {
                            From = from.Index,
                            FromPort = from.Port,
                            To = i,
                            ToPort = target.Port
                        });
                    }
                }
            }

            return item;
        }

        public static List<IGH_DocumentObject> Instantiate(ShelfItem item, GH_Document doc,
            PointF at, bool select)
        {
            var created = new IGH_DocumentObject[item.Objects.Count];

            for (int i = 0; i < item.Objects.Count; i++)
            {
                var data = item.Objects[i];
                IGH_DocumentObject obj = null;
                try
                {
                    obj = Instances.ComponentServer.EmitObject(data.Guid);
                }
                catch
                {
                    obj = null;
                }

                if (obj == null && !string.IsNullOrEmpty(data.TypeName))
                {
                    try
                    {
                        var type = Type.GetType(data.TypeName, false);
                        if (type != null && typeof(IGH_DocumentObject).IsAssignableFrom(type))
                            obj = (IGH_DocumentObject)Activator.CreateInstance(type);
                    }
                    catch
                    {
                        obj = null;
                    }
                }
                if (obj == null) continue;

                try
                {
                    obj.CreateAttributes();
                    doc.AddObject(obj, false, doc.ObjectCount);
                    Apply(obj, data.Xml);
                    if (obj.Attributes == null) obj.CreateAttributes();
                    if (obj.Attributes != null)
                    {
                        obj.Attributes.Pivot = new PointF(
                            at.X + data.X, at.Y + data.Y);
                        try
                        {
                            obj.Attributes.ExpireLayout();
                            obj.Attributes.PerformLayout();
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                    try { doc.RemoveObject(obj, false); } catch { }
                    continue;
                }
                created[i] = obj;
            }

            foreach (var obj in created)
            {
                if (obj == null) continue;
                foreach (var param in InputParams(obj))
                {
                    try { param.RemoveAllSources(); } catch { }
                }
            }

            foreach (var wire in item.Wires)
            {
                var source = PortOf(created, wire.From, wire.FromPort);
                // Wires are stored as output -> input: FromPort indexes the
                // source object's outputs and ToPort indexes the target's
                // inputs. PortOf resolves outputs, so using it for the target
                // wired into a same-numbered output port and AddSource threw,
                // leaving every captured group without its internal wires.
                var target = InputPortOf(created, wire.To, wire.ToPort);
                if (source == null || target == null) continue;
                try { target.AddSource(source); } catch { }
            }

            var result = created.Where(o => o != null).ToList();
            if (select)
            {
                try
                {
                    doc.DeselectAll();
                    foreach (var obj in result)
                        obj.Attributes.Selected = true;
                }
                catch
                {
                }
            }

            return result;
        }

        public static IGH_Param PortOf(IGH_DocumentObject[] objects, int index, int port)
        {
            if (index < 0 || index >= objects.Length) return null;
            var obj = objects[index];
            if (obj == null) return null;
            if (port < 0) return obj as IGH_Param;
            if (obj is IGH_Param param) return port == 0 ? param : null;
            if (obj is IGH_Component component &&
                port < component.Params.Output.Count)
                return component.Params.Output[port];
            return null;
        }

        public static IGH_Param InputPortOf(IGH_DocumentObject[] objects, int index,
            int port)
        {
            if (index < 0 || index >= objects.Length) return null;
            var obj = objects[index];
            if (obj == null) return null;
            if (port < 0) return obj as IGH_Param;
            if (obj is IGH_Param param) return port == 0 ? param : null;
            if (obj is IGH_Component component &&
                port < component.Params.Input.Count)
                return component.Params.Input[port];
            return null;
        }

        private static IEnumerable<(IGH_Param Param, int Port)> Targets(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component)
            {
                for (int i = 0; i < component.Params.Input.Count; i++)
                    yield return (component.Params.Input[i], i);
            }
            else if (obj is IGH_Param param)
            {
                yield return (param, -1);
            }
        }

        private static IEnumerable<IGH_Param> InputParams(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component) return component.Params.Input;
            if (obj is IGH_Param param) return new[] { param };
            return Enumerable.Empty<IGH_Param>();
        }

        public static List<IGH_DocumentObject> ExpandSelection(
            IEnumerable<IGH_DocumentObject> selection)
        {
            var list = (selection ?? Enumerable.Empty<IGH_DocumentObject>())
                .Where(o => o != null)
                .Distinct()
                .ToList();

            // A selected group stands for its members. Expand every group in
            // the selection (not just a lone one): selecting a group together
            // with a few batteries used to drop the group's members entirely,
            // so the capture lost both those batteries and their wires.
            if (list.Any(o => o is GH_Group))
            {
                var expanded = new List<IGH_DocumentObject>();
                foreach (var obj in list)
                {
                    if (!(obj is GH_Group group))
                    {
                        expanded.Add(obj);
                        continue;
                    }
                    try
                    {
                        expanded.AddRange(group.ObjectsRecursive()
                            .Where(child => child != null && !(child is GH_Group)));
                    }
                    catch
                    {
                    }
                }
                list = expanded.Distinct().ToList();
            }

            return list
                .Where(o => o.Attributes != null && !(o is GH_Group))
                .ToList();
        }

        public static List<IGH_DocumentObject> FlattenSelection(
            IEnumerable<IGH_DocumentObject> selection)
        {
            var result = new List<IGH_DocumentObject>();
            var seen = new HashSet<IGH_DocumentObject>();

            void Add(IGH_DocumentObject obj)
            {
                if (obj == null || obj is GH_Group || obj.Attributes == null) return;
                if (seen.Add(obj)) result.Add(obj);
            }

            foreach (var obj in selection ?? Enumerable.Empty<IGH_DocumentObject>())
            {
                if (obj == null) continue;
                if (obj is GH_Group group)
                {
                    try
                    {
                        foreach (var child in group.ObjectsRecursive()
                                     .OrderBy(o => o.Attributes?.Pivot.Y ?? 0f)
                                     .ThenBy(o => o.Attributes?.Pivot.X ?? 0f))
                            Add(child);
                    }
                    catch
                    {
                    }
                }
                else
                {
                    Add(obj);
                }
            }
            return result;
        }

        public static string Serialize(IGH_DocumentObject obj)
        {
            try
            {
                var archive = new GH_Archive();
                archive.AppendObject(obj, "Object");
                return archive.Serialize_Xml();
            }
            catch
            {
                return null;
            }
        }

        public static void Apply(IGH_DocumentObject obj, string xml)
        {
            if (string.IsNullOrEmpty(xml)) return;
            try
            {
                var archive = new GH_Archive();
                if (!archive.Deserialize_Xml(xml)) return;
                var root = archive.GetRootNode;
                if (root == null) return;
                var chunk = root.FindChunk("Object");
                if (chunk != null) obj.Read(chunk);
            }
            catch
            {
            }
        }

        public static bool HasInputs(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component) return component.Params.Input.Count > 0;
            return obj is IGH_Param;
        }

        public static bool HasOutputs(IGH_DocumentObject obj)
        {
            if (obj is IGH_Component component) return component.Params.Output.Count > 0;
            return obj is IGH_Param;
        }
    }
}
