using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;

namespace QuickShelf
{
    /// <summary>
    /// Segmented wire geometry, ported one to one from Polymita's
    /// <c>WireStyles</c>.
    ///
    /// Polymita patches two Grasshopper methods:
    ///   GH_Painter.ConnectionPath   - the path used for painting
    ///   GH_Document.DistanceToWire  - the path used for wire picking
    ///
    /// Doing the same means Grasshopper draws the segmented geometry itself,
    /// with its own pens, selection colours, culling and anti aliasing, so the
    /// result is as crisp and as fast as the native wires. The pen width and
    /// the hidden/visible state are *not* touched here; those are the
    /// parameter's own <see cref="GH_ParamWireDisplay"/> value, exactly like
    /// TravelingLight.
    /// </summary>
    internal static class WireRenderer
    {
        /// <summary>
        /// Harmony is embedded once per runtime generation: Rhino 7 runs
        /// Grasshopper on .NET Framework 4.8, Rhino 8 on .NET 7 and Rhino 9 on
        /// .NET 8. A .NET 8 assembly cannot be loaded by the older hosts, so
        /// the right build is picked at runtime. .NET Framework reports
        /// version 4.x, which is below 7, so it lands on the net48 build.
        /// </summary>
        private static string HarmonyResource
        {
            get
            {
                int major = Environment.Version.Major;
                if (major >= 8) return "QuickShelf.runtimes.net8.0.0Harmony.dll";
                if (major >= 5) return "QuickShelf.runtimes.net7.0.0Harmony.dll";
                return "QuickShelf.runtimes.net48.0Harmony.dll";
            }
        }

        /// <summary>Polymita's corner fillet radius.</summary>
        internal const float Fillet = 11f;

        /// <summary>
        /// Polymita installs its patches with Harmony's default priority (0),
        /// and a *higher* priority runs *first*. Running last is what lets us
        /// put the native bezier back when segmented drawing is switched off,
        /// even when Polymita's polylines are enabled.
        /// </summary>
        private const int HarmonyPriority = -100;

        private static readonly object Gate = new object();
        private static bool _attempted;
        private static bool _patched;
        private static string _error;
        private static object _harmony;
        private static long _segmentedDraws;

        /// <summary>
        /// Number of wires painted by our own <see cref="DrawConnectionPrefix"/>.
        /// Zero while segmented drawing is on means the paint hook is not on
        /// the real drawing path, which is exactly the failure this counter
        /// exists to catch in the smoke tests.
        /// </summary>
        public static long SegmentedDrawCount
        {
            get { return Interlocked.Read(ref _segmentedDraws); }
        }

        public static void ResetSegmentedDrawCount()
        {
            Interlocked.Exchange(ref _segmentedDraws, 0L);
        }

        private delegate Pen WirePenFactory(GH_Painter painter, PointF a,
            PointF b, bool selectedA, bool selectedB, GH_WireType type);

        private static FieldInfo _canvasField;
        private static WirePenFactory _wirePen;
        private static bool _wirePenResolved;

        // ConditionalWeakTable keeps no strong reference to the document, so
        // closing a file does not leak it through this cache.
        private static ConditionalWeakTable<GH_Document, object> Healed =
            new ConditionalWeakTable<GH_Document, object>();
        private static readonly object HealToken = new object();

        /// <summary>
        /// Input grips of parameters whose wires are hidden but currently
        /// revealed because the battery is selected. Grasshopper reveals them
        /// at full weight; the requested look is a hairline, so the pen is
        /// narrowed for exactly those wires.
        /// </summary>
        private static readonly HashSet<long> HiddenSelected =
            new HashSet<long>();

        private const float RevealWidth = 1.4f;

        public static bool Patched
        {
            get { lock (Gate) return _patched; }
        }

        public static string PatchError
        {
            get { lock (Gate) return _error; }
        }

        /// <summary>
        /// Called for every canvas. The patches are process wide, so the first
        /// canvas installs them and later ones only re-check the state.
        /// </summary>
        public static void Attach(GH_Canvas canvas)
        {
            EnsurePatched();
            HealLegacyWireDisplay(canvas?.Document);
        }

        /// <summary>
        /// Rebuilds the reveal set once per paint pass. Only parameters that
        /// are hidden *and* selected contribute, so an ordinary canvas costs
        /// one pass over the document and an empty set afterwards.
        /// </summary>
        internal static void PrepareReveal(GH_Document document)
        {
            HashSet<long> set = HiddenSelected;
            lock (set) set.Clear();
            if (document == null) return;

            // Panning and zooming normally happen with nothing selected. Bail
            // out before touching any object so the extra pass costs nothing
            // on a dense canvas.
            try
            {
                if (document.SelectedCount == 0) return;
            }
            catch
            {
                return;
            }

            try
            {
                foreach (var obj in document.Objects)
                {
                    if (obj is IGH_Component component)
                    {
                        foreach (var input in component.Params.Input)
                            AddReveal(input, set);
                    }
                    else if (obj is IGH_Param parameter)
                    {
                        AddReveal(parameter, set);
                    }
                }
            }
            catch
            {
                lock (set) set.Clear();
            }
        }

        private static void AddReveal(IGH_Param parameter, HashSet<long> set)
        {
            if (parameter == null) return;
            try
            {
                if (parameter.WireDisplay != GH_ParamWireDisplay.hidden) return;
                var attributes = parameter.Attributes;
                if (attributes == null || !attributes.HasInputGrip) return;

                // Grasshopper draws the wire when the target is selected, or
                // when one of its sources is (see RenderIncomingWires), so
                // both cases have to be narrowed.
                bool reveal = attributes.GetTopLevel?.Selected == true;
                if (!reveal)
                {
                    foreach (var source in parameter.Sources)
                    {
                        if (source?.Attributes?.GetTopLevel?.Selected == true)
                        {
                            reveal = true;
                            break;
                        }
                    }
                }
                if (!reveal) return;
                lock (set) set.Add(GripKey(attributes.InputGrip));
            }
            catch
            {
            }
        }

        private static long GripKey(PointF point)
        {
            return ((long)Math.Round(point.X * 4f) << 32) ^
                   (uint)Math.Round(point.Y * 4f);
        }

        public static void EnsurePatched()
        {
            lock (Gate)
            {
                if (_patched || _attempted) return;
                _attempted = true;
                try
                {
                    Install();
                    _patched = true;
                    _error = null;
                }
                catch (Exception ex)
                {
                    _error = ex.GetBaseException().Message;
                }
            }
        }

        /// <summary>
        /// Human readable state for the diagnostics command. The point is that
        /// a user can tell "the feature is off" apart from "the feature is on
        /// but the hook never ran", which used to look identical.
        /// </summary>
        public static string Diagnose(GH_Document document)
        {
            EnsurePatched();
            var settings = SettingsStore.Current;
            var text = new System.Text.StringBuilder();
            text.AppendLine("连线渲染诊断");
            text.AppendLine("──────────────");
            text.AppendLine("补丁已安装：" + (Patched ? "是" : "否"));
            if (!string.IsNullOrEmpty(PatchError))
                text.AppendLine("补丁错误：" + PatchError);
            text.AppendLine("分段连线开关：" +
                (settings.DrawSegmentedWires ? "开" : "关"));
            text.AppendLine("线型：" + (settings.WireVariant == 0
                ? "正交三段" : "自适应四段"));
            text.AppendLine("上一帧钩子调用：" + LastPassCalls +
                " · 分段绘制：" + LastPassPainted);
            text.AppendLine("累计钩子调用：" +
                Interlocked.Read(ref _drawConnectionCalls) +
                " · 累计分段绘制：" +
                Interlocked.Read(ref _segmentedDraws));
            text.AppendLine("画笔工厂：" + (WirePen != null ? "已就绪" : "缺失"));

            int faint = 0, hidden = 0, total = 0;
            if (document != null)
            {
                try
                {
                    foreach (var obj in document.Objects)
                    {
                        if (obj is IGH_Component component)
                        {
                            foreach (var input in component.Params.Input)
                                CountDisplay(input, ref total, ref faint,
                                    ref hidden);
                        }
                        else if (obj is IGH_Param parameter)
                        {
                            CountDisplay(parameter, ref total, ref faint,
                                ref hidden);
                        }
                    }
                }
                catch
                {
                }
            }
            text.AppendLine("输入端口总数：" + total);
            text.AppendLine("细线端口：" + faint + " · 无线端口：" + hidden);
            return text.ToString();
        }

        private static void CountDisplay(IGH_Param parameter, ref int total,
            ref int faint, ref int hidden)
        {
            if (parameter == null) return;
            total++;
            try
            {
                if (parameter.WireDisplay == GH_ParamWireDisplay.faint) faint++;
                else if (parameter.WireDisplay == GH_ParamWireDisplay.hidden)
                    hidden++;
            }
            catch
            {
            }
        }

        /// <summary>
        /// Builds 1.5.2 wrote an out of range <see cref="GH_ParamWireDisplay"/>
        /// value to suppress the native wire pass. Such a value falls through
        /// Grasshopper's render switch and leaves the port permanently
        /// wire-less. Repair those documents once per load.
        /// </summary>
        internal static void HealLegacyWireDisplay(GH_Document document)
        {
            if (document == null) return;
            lock (Gate)
            {
                if (Healed.TryGetValue(document, out _)) return;
                Healed.Add(document, HealToken);
            }

            int repaired = 0;
            try
            {
                foreach (var obj in document.Objects)
                {
                    if (obj is IGH_Component component)
                    {
                        foreach (var input in component.Params.Input)
                            repaired += HealParam(input);
                    }
                    else if (obj is IGH_Param parameter)
                    {
                        repaired += HealParam(parameter);
                    }
                }
            }
            catch
            {
            }

            if (repaired > 0) Invalidate();
        }

        private static int HealParam(IGH_Param parameter)
        {
            if (parameter == null) return 0;
            try
            {
                int value = (int)parameter.WireDisplay;
                if (value >= 0 && value <= 2) return 0;
                parameter.WireDisplay = GH_ParamWireDisplay.@default;
                return 1;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Drops the per document healing cache and repaints. Kept because the
        /// settings dialogs used to call it after restoring wire displays.
        /// </summary>
        public static void RestoreAllNativeDisplays()
        {
            lock (Gate) Healed = new ConditionalWeakTable<GH_Document, object>();
            Invalidate();
        }

        public static void Invalidate()
        {
            try { Instances.RedrawCanvas(); }
            catch
            {
            }
        }

        /// <summary>
        /// Called from the canvas pre-paint hook. When segmented drawing is on
        /// but nothing has been painted by the hook for a while, the patch is
        /// either missing or was replaced by another plug-in; reinstall it once
        /// so the feature heals itself instead of silently showing beziers.
        /// </summary>
        internal static void VerifyPaintPath(GH_Canvas canvas)
        {
            var settings = SettingsStore.Current;
            if (settings == null || !settings.DrawSegmentedWires) return;
            if (!Patched) EnsurePatched();

            long calls = Interlocked.Read(ref _drawConnectionCalls);
            long painted = Interlocked.Read(ref _segmentedDraws);
            _lastCalls = calls - _previousCalls;
            _lastPainted = painted - _previousPainted;
            _previousCalls = calls;
            _previousPainted = painted;

            if (_lastCalls != 0)
            {
                _emptyPasses = 0;
                _warned = false;
                return;
            }

            // A pass with no wire draws at all is normal (empty canvas, zoomed
            // far out, every wire hidden). Only consecutive passes on a
            // document that really does have a visible wire are suspicious.
            var document = canvas?.Document;
            if (document == null) return;
            // Once reported, stop scanning: the message already told the user
            // what to do, and a document that is entirely wireless must not
            // pay for a full scan on every frame.
            if (_warned) return;
            if (++_emptyPasses < 30) return;
            _emptyPasses = 0;
            if (!HasVisibleWire(document)) return;

            // Reinstalling on top of an existing patch would stack hooks, so
            // only retry when the patch is genuinely absent. Otherwise report
            // it once; "连线诊断…" shows the full state.
            if (!Patched)
            {
                if (_installAttempts >= 3) return;
                _installAttempts++;
                lock (Gate)
                {
                    _attempted = false;
                    _error = null;
                }
                EnsurePatched();
                // No synchronous repaint here: this runs inside the paint
                // pass, so the next frame will pick the reinstalled hook up
                // on its own.
                return;
            }
            if (_warned) return;
            _warned = true;
            try
            {
                Rhino.RhinoApp.WriteLine("QuickShelf: 分段连线已开启，但绘制钩子没有运行。" +
                    "请确认已重启 Rhino，并打开 QuickShelf → 连线诊断…");
            }
            catch
            {
            }
        }

        private static int _emptyPasses;
        private static int _installAttempts;

        /// <summary>
        /// True when at least one input parameter has a source and is not
        /// hidden. Hidden and wireless-only documents legitimately produce no
        /// wire draws, so they must not trigger the "hook is not running"
        /// warning.
        /// </summary>
        private static bool HasVisibleWire(GH_Document document)
        {
            try
            {
                foreach (var obj in document.Objects)
                {
                    if (obj is IGH_Component component)
                    {
                        foreach (var input in component.Params.Input)
                            if (IsVisibleWire(input)) return true;
                    }
                    else if (obj is IGH_Param parameter)
                    {
                        if (IsVisibleWire(parameter)) return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool IsVisibleWire(IGH_Param parameter)
        {
            if (parameter == null) return false;
            try
            {
                if (parameter.WireDisplay == GH_ParamWireDisplay.hidden)
                    return false;
                foreach (var source in parameter.Sources)
                    if (source != null) return true;
            }
            catch
            {
            }
            return false;
        }
        private static long _previousCalls;
        private static long _previousPainted;
        private static long _lastCalls;
        private static long _lastPainted;
        private static bool _warned;

        /// <summary>
        /// Segmented geometry for the current port positions. Wires do not
        /// move while the canvas pans or zooms (the transform does that), so
        /// the same path is reused across frames instead of being rebuilt for
        /// every wire on every repaint. Keys are quantised to 1/4 px, well
        /// below anything visible, so tiny float noise still hits the cache.
        /// </summary>
        private struct PathEntry
        {
            internal float AX;
            internal float AY;
            internal float BX;
            internal float BY;
            internal int Variant;
            internal GraphicsPath Path;
        }

        private static readonly Dictionary<long, PathEntry> PathCache =
            new Dictionary<long, PathEntry>(2048);
        private static readonly object PathGate = new object();

        private const int PathCacheLimit = 4096;

        internal static GraphicsPath CachedPath(PointF output, PointF input,
            int variant)
        {
            lock (PathGate) return CachedPathLocked(output, input, variant);
        }

        /// <summary>
        /// Cached geometry for callers that take ownership of the path. The
        /// clone happens under the cache lock so a concurrent recycle can
        /// never dispose the source mid-copy.
        /// </summary>
        internal static GraphicsPath ClonePath(PointF output, PointF input,
            int variant, bool reverse)
        {
            lock (PathGate)
            {
                GraphicsPath source = CachedPathLocked(output, input, variant);
                if (source == null) return null;
                GraphicsPath copy;
                try { copy = (GraphicsPath)source.Clone(); }
                catch { return null; }
                if (copy != null && reverse)
                {
                    try { copy.Reverse(); }
                    catch
                    {
                    }
                }
                return copy;
            }
        }

        private static GraphicsPath CachedPathLocked(PointF output,
            PointF input, int variant)
        {
            long key = PathKey(output, input, variant);
            PathEntry entry;
            long home = key;
            long slot = home;
            bool free = false;
            for (int probe = 0; probe < 64; probe++)
            {
                if (!PathCache.TryGetValue(slot, out entry))
                {
                    free = true;
                    break;
                }

                // A hash collision must never hand back the wrong shape.
                if (entry.AX == output.X && entry.AY == output.Y &&
                    entry.BX == input.X && entry.BY == input.Y &&
                    entry.Variant == variant)
                {
                    Interlocked.Increment(ref _cacheHits);
                    return entry.Path;
                }

                // Linear probing keeps every colliding shape cached instead
                // of evicting - and possibly disposing - a path that another
                // paint pass still holds.
                slot = home + (long)(probe + 1) * 0x3C6EF372FE94F82BL;
            }
            if (!free)
            {
                // 64 colliding slots in a row is practically impossible;
                // recycle rather than overwrite (which would leak a path).
                ClearPathCacheLocked();
                slot = home;
            }

            Interlocked.Increment(ref _cacheMisses);
            if (PathCache.Count >= PathCacheLimit) ClearPathCacheLocked();
            GraphicsPath path = Polyline(output, input, variant);
            if (path != null)
            {
                PathCache[slot] = new PathEntry
                {
                    AX = output.X, AY = output.Y,
                    BX = input.X, BY = input.Y,
                    Variant = variant, Path = path
                };
            }
            return path;
        }

        internal static void ClearPathCache()
        {
            lock (PathGate) ClearPathCacheLocked();
        }

        private static void ClearPathCacheLocked()
        {
            foreach (var path in PathCache.Values)
            {
                try { path.Path?.Dispose(); } catch { }
            }
            PathCache.Clear();
        }

        internal static int PathCacheCount
        {
            get { lock (PathGate) return PathCache.Count; }
        }

        private static long _cacheHits;
        private static long _cacheMisses;

        public static long PathCacheHits
        {
            get { return Interlocked.Read(ref _cacheHits); }
        }

        public static long PathCacheMisses
        {
            get { return Interlocked.Read(ref _cacheMisses); }
        }

        public static void ResetPathCacheStats()
        {
            Interlocked.Exchange(ref _cacheHits, 0L);
            Interlocked.Exchange(ref _cacheMisses, 0L);
        }

        private static long PathKey(PointF a, PointF b, int variant)
        {
            long ax = (long)Math.Round(a.X * 4f);
            long ay = (long)Math.Round(a.Y * 4f);
            long bx = (long)Math.Round(b.X * 4f);
            long by = (long)Math.Round(b.Y * 4f);
            long hash = ax * 73856093L ^ ay * 19349663L ^
                        bx * 83492791L ^ by * 2654435761L ^
                        (variant + 1L) * 40503L;
            return hash;
        }

        /// <summary>Wires painted during the last completed paint pass.</summary>
        public static long LastPassPainted
        {
            get { return Interlocked.Read(ref _lastPainted); }
        }

        /// <summary>Wire draws offered to the hook in the last paint pass.</summary>
        public static long LastPassCalls
        {
            get { return Interlocked.Read(ref _lastCalls); }
        }

        private static void Install()
        {
            Assembly harmonyAssembly = LoadHarmony();
            Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony",
                true);
            Type methodType = harmonyAssembly.GetType(
                "HarmonyLib.HarmonyMethod", true);
            _harmony = CreateHarmony(harmonyType);

            MethodInfo patch = FindPatch(harmonyType, methodType);

            // DrawConnection is the method that actually paints every wire.
            // Patching it with a prefix makes the segmented geometry
            // independent of both JIT inlining of ConnectionPath and of
            // Polymita's own ConnectionPath postfix, which is why this is the
            // authoritative hook. The ConnectionPath postfix below stays for
            // other callers (tag artists, previews) and for hit testing.
            Patch(patch, methodType,
                typeof(GH_Painter).GetMethod("DrawConnection",
                    BindingFlags.Instance | BindingFlags.Public, null,
                    new[]
                    {
                        typeof(PointF), typeof(PointF),
                        typeof(GH_WireDirection), typeof(GH_WireDirection),
                        typeof(bool), typeof(bool), typeof(GH_WireType)
                    }, null),
                nameof(DrawConnectionPrefix), true);

            Patch(patch, methodType,
                typeof(GH_Painter).GetMethod("ConnectionPath",
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[]
                    {
                        typeof(PointF), typeof(PointF),
                        typeof(GH_WireDirection), typeof(GH_WireDirection)
                    }, null),
                nameof(ConnectionPathPostfix), false);

            Patch(patch, methodType,
                typeof(GH_Document).GetMethod("DistanceToWire",
                    BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new[]
                    {
                        typeof(PointF), typeof(float), typeof(PointF),
                        typeof(PointF)
                    }, null),
                nameof(DistanceToWirePostfix), false);

            Patch(patch, methodType,
                typeof(GH_Painter).GetMethod("GenerateWirePen",
                    BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new[]
                    {
                        typeof(PointF), typeof(PointF), typeof(bool),
                        typeof(bool), typeof(GH_WireType)
                    }, null),
                nameof(GenerateWirePenPostfix), false);
        }

        private static object CreateHarmony(Type harmonyType)
        {
            // Harmony 2.x accepts an id string; older builds only expose the
            // parameterless constructor. Try the descriptive id first.
            try
            {
                return Activator.CreateInstance(harmonyType,
                    "com.quickshelf.wirerenderer");
            }
            catch
            {
                return Activator.CreateInstance(harmonyType);
            }
        }

        /// <summary>
        /// Different Harmony builds expose slightly different Patch overloads.
        /// Accept any overload whose first parameter is a MethodBase and whose
        /// remaining parameters can take a HarmonyMethod.
        /// </summary>
        private static MethodInfo FindPatch(Type harmonyType, Type methodType)
        {
            foreach (MethodInfo candidate in harmonyType.GetMethods(
                         BindingFlags.Public | BindingFlags.Instance))
            {
                if (candidate.Name != "Patch") continue;
                ParameterInfo[] parameters = candidate.GetParameters();
                if (parameters.Length < 2) continue;
                if (parameters[0].ParameterType != typeof(MethodBase)) continue;

                bool compatible = true;
                for (int i = 1; i < parameters.Length; i++)
                {
                    if (!parameters[i].ParameterType.IsAssignableFrom(
                            methodType))
                    {
                        compatible = false;
                        break;
                    }
                }
                if (compatible) return candidate;
            }
            throw new MissingMethodException("Harmony 没有提供可用的 Patch 方法。");
        }

        private static void Patch(MethodInfo patch, Type methodType,
            MethodInfo original, string hook, bool prefix)
        {
            if (original == null)
                throw new MissingMethodException(
                    "Grasshopper 缺少连线方法：" + hook);
            MethodInfo target = typeof(WireRenderer).GetMethod(hook,
                BindingFlags.Static | BindingFlags.Public);
            if (target == null)
                throw new MissingMethodException("缺少补丁方法：" + hook);

            object harmonyMethod = Activator.CreateInstance(methodType, target);
            TrySetField(harmonyMethod, "priority", HarmonyPriority);
            ParameterInfo[] parameters = patch.GetParameters();
            var arguments = new object[parameters.Length];
            arguments[0] = original;
            for (int i = 1; i < parameters.Length; i++)
            {
                // Harmony 2.x order is (original, prefix, postfix, transpiler,
                // finalizer, ...). Only one hook kind is installed.
                arguments[i] = i == (prefix ? 1 : 2) ? harmonyMethod : null;
            }
            patch.Invoke(_harmony, arguments);
        }

        private static void TrySetField(object target, string name,
            object value)
        {
            try
            {
                FieldInfo field = target.GetType().GetField(name,
                    BindingFlags.Public | BindingFlags.Instance);
                if (field != null && field.FieldType == value.GetType())
                    field.SetValue(target, value);
            }
            catch
            {
            }
        }

        private static Assembly LoadHarmony()
        {
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly =>
                    assembly.GetName().Name == "0Harmony");
            if (loaded != null) return loaded;

            string location = typeof(WireRenderer).Assembly.Location;
            if (!string.IsNullOrEmpty(location))
            {
                string beside = Path.Combine(
                    Path.GetDirectoryName(location) ?? string.Empty,
                    "0Harmony.dll");
                if (File.Exists(beside))
                    return Assembly.LoadFrom(beside);
            }

            using (Stream stream = typeof(WireRenderer).Assembly
                       .GetManifestResourceStream(HarmonyResource))
            {
                if (stream == null)
                    throw new FileNotFoundException(
                        "插件中缺少 0Harmony 运行时。");
                byte[] buffer = new byte[stream.Length];
                int offset = 0;
                while (offset < buffer.Length)
                {
                    int read = stream.Read(buffer, offset,
                        buffer.Length - offset);
                    if (read <= 0) break;
                    offset += read;
                }
                return Assembly.Load(buffer);
            }
        }

        // ------------------------------------------------------------------
        // Harmony hooks
        // ------------------------------------------------------------------

        /// <summary>
        /// Paints the segmented wire itself and skips Grasshopper's body.
        ///
        /// This is the authoritative hook. <see cref="ConnectionPathPostfix"/>
        /// only changes the geometry a caller receives, so any code that
        /// inlines that call - or another plug-in that patches the same
        /// method with a later postfix - can still end up drawing a bezier.
        /// DrawConnection is large, never inlined, and is the single place
        /// where a wire reaches the screen.
        /// </summary>
        public static bool DrawConnectionPrefix(GH_Painter __instance,
            PointF pointA, PointF pointB, GH_WireDirection directionA,
            GH_WireDirection directionB, bool selectedA, bool selectedB,
            GH_WireType type)
        {
            // Harmony prefix convention: true = run Grasshopper's own body,
            // false = skip it because we painted the wire ourselves.
            if (__instance == null) return true;

            var settings = SettingsStore.Current;
            if (settings == null || !settings.DrawSegmentedWires) return true;
            if (!IsValid(pointA) || !IsValid(pointB)) return true;
            if (directionA == directionB) return true;

            switch (type)
            {
                // Dynamic wires are the rubber band under the cursor, faint
                // wires are the rubber band for a copy, and wireless wires are
                // the dotted receiver hints. Those three must stay native;
                // every real connection - including the faint style - is
                // drawn segmented so thick and thin share one shape.
                case GH_WireType.dynamic:
                case GH_WireType.dynamicAlternative1:
                case GH_WireType.wireless:
                    return true;
            }

            Interlocked.Increment(ref _drawConnectionCalls);

            Graphics graphics = null;
            try { graphics = GraphicsOf(__instance); }
            catch
            {
                return true;
            }
            if (graphics == null) return true;

            bool visible;
            try { visible = __instance.ConnectionVisible(pointA, pointB); }
            catch { return true; }
            if (!visible) return false;

            Pen pen = CreateWirePen(__instance, pointA, pointB, selectedA,
                selectedB, type);
            if (pen == null) return true;

            GraphicsPath path = null;
            bool ownsPath = false;
            SmoothingMode previous = SmoothingMode.None;
            bool restoreSmoothing = false;
            try
            {
                bool reversed = directionA != GH_WireDirection.right;
                PointF output = reversed ? pointB : pointA;
                PointF input = reversed ? pointA : pointB;
                path = CachedPath(output, input, settings.WireVariant);
                ownsPath = false;
                if (path == null)
                {
                    path = Polyline(output, input, settings.WireVariant);
                    ownsPath = true;
                }
                if (path == null) return true;

                // Anti alias only when the canvas is not already smoothing,
                // so a dense document does not pay for a Save/Restore pair
                // on every single wire.
                if (graphics.SmoothingMode != SmoothingMode.AntiAlias)
                {
                    previous = graphics.SmoothingMode;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    restoreSmoothing = true;
                }
                graphics.DrawPath(pen, path);
                Interlocked.Increment(ref _segmentedDraws);
                return false;
            }
            catch
            {
                return true;
            }
            finally
            {
                if (restoreSmoothing)
                {
                    try { graphics.SmoothingMode = previous; } catch { }
                }
                if (ownsPath) { try { path?.Dispose(); } catch { } }
                try { pen.Dispose(); } catch { }
            }
        }

        private static long _drawConnectionCalls;

        /// <summary>
        /// <c>GH_Painter.Graphics</c> is internal, so it cannot be referenced
        /// directly. Reading the private canvas field and taking its public
        /// Graphics property is the same object the native body would use.
        /// </summary>
        private static Graphics GraphicsOf(GH_Painter painter)
        {
            FieldInfo field = _canvasField;
            if (field == null)
            {
                field = typeof(GH_Painter).GetField("m_canvas",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                _canvasField = field;
            }
            var canvas = field?.GetValue(painter) as GH_Canvas;
            return canvas?.Graphics;
        }

        /// <summary>
        /// Total number of wire draws that reached the paint hook. Compared
        /// with <see cref="SegmentedDrawCount"/> this tells a healthy install
        /// (wires painted by us) from a broken one (hook installed but never
        /// consulted, or every wire declined).
        /// </summary>
        public static long DrawConnectionCallCount
        {
            get { return Interlocked.Read(ref _drawConnectionCalls); }
        }

        public static void ResetDrawCounters()
        {
            Interlocked.Exchange(ref _drawConnectionCalls, 0L);
            Interlocked.Exchange(ref _segmentedDraws, 0L);
            // Keep the per pass baseline in step with the counters, otherwise
            // the next diff would report a huge negative swing.
            _previousCalls = 0L;
            _previousPainted = 0L;
        }

        /// <summary>
        /// Borrows Grasshopper's own pen so the segmented wire keeps the exact
        /// native colour, gradient, width and selected-state look.
        /// </summary>
        private static Pen CreateWirePen(GH_Painter painter, PointF a,
            PointF b, bool selectedA, bool selectedB, GH_WireType type)
        {
            WirePenFactory factory = WirePen;
            if (factory == null) return null;
            try { return factory(painter, a, b, selectedA, selectedB, type); }
            catch { return null; }
        }

        private static WirePenFactory WirePen
        {
            get
            {
                lock (Gate)
                {
                    if (_wirePenResolved) return _wirePen;
                    _wirePenResolved = true;
                    try
                    {
                        MethodInfo method = typeof(GH_Painter).GetMethod(
                            "GenerateWirePen",
                            BindingFlags.Instance | BindingFlags.NonPublic,
                            null,
                            new[]
                            {
                                typeof(PointF), typeof(PointF), typeof(bool),
                                typeof(bool), typeof(GH_WireType)
                            }, null);
                        if (method != null)
                        {
                            _wirePen = (WirePenFactory)Delegate.CreateDelegate(
                                typeof(WirePenFactory), method);
                        }
                        else
                        {
                            _error = "Grasshopper 缺少 GenerateWirePen。";
                        }
                    }
                    catch (Exception ex)
                    {
                        _error = ex.GetBaseException().Message;
                    }
                    return _wirePen;
                }
            }
        }

        /// <summary>
        /// Polymita's <c>PathPostfix</c>: replace the native bezier with the
        /// segmented path while the feature is on, and put the native bezier
        /// back when it is off.
        /// </summary>
        public static void ConnectionPathPostfix(ref GraphicsPath __result,
            PointF pointA, PointF pointB, GH_WireDirection directionA,
            GH_WireDirection directionB)
        {
            var settings = SettingsStore.Current;
            if (settings == null) return;
            if (!IsValid(pointA) || !IsValid(pointB)) return;

            if (!settings.DrawSegmentedWires)
            {
                // Polymita may already have replaced the bezier. Switching
                // the segmented style off has to restore Grasshopper's own
                // curve, otherwise "off" would still draw their polyline.
                if (IsNativeBezier(__result)) return;
                GraphicsPath native = BuildNativePath(pointA, pointB,
                    directionA);
                if (native == null) return;
                try { __result?.Dispose(); } catch { }
                __result = native;
                return;
            }

            // Polymita only rewrites real output -> input wires.
            if (directionA == directionB) return;

            bool reversed = directionA != GH_WireDirection.right;
            PointF output = reversed ? pointB : pointA;
            PointF input = reversed ? pointA : pointB;

            // Callers of ConnectionPath own the returned path and dispose it,
            // so hand out a copy instead of the shared cached instance. The
            // copy is made while the cache lock is held.
            GraphicsPath copy = ClonePath(output, input, settings.WireVariant,
                reversed);
            if (copy == null) return;

            try { __result?.Dispose(); } catch { }
            __result = copy;
        }

        /// <summary>
        /// Polymita's <c>DistancePostfix</c>: picking follows the drawn path,
        /// and follows the native bezier when segmented drawing is off.
        /// </summary>
        public static void DistanceToWirePostfix(ref float __result,
            PointF locus, float radius, PointF source, PointF target)
        {
            if (!IsValid(locus) || !IsValid(source) || !IsValid(target)) return;
            var settings = SettingsStore.Current;
            if (settings == null) return;

            if (!settings.DrawSegmentedWires)
            {
                __result = DistanceToNativeBezier(locus, radius, source,
                    target);
                return;
            }

            __result = DistanceToCorners(
                Corners(source, target, settings.WireVariant), locus);
        }

        /// <summary>
        /// Grasshopper reveals a hidden wire at its full weight while the
        /// battery is selected. The requested behaviour is a hairline hint,
        /// so narrow the pen for exactly the revealed wires.
        ///
        /// This is only a width tweak for wires that *are* drawn - the
        /// hidden/unhidden decision stays entirely with Grasshopper's own
        /// <see cref="GH_ParamWireDisplay"/> handling.
        /// </summary>
        public static void GenerateWirePenPostfix(ref Pen __result,
            PointF a, PointF b, bool asel, bool bsel, GH_WireType wiretype)
        {
            if (__result == null) return;
            if (HiddenSelected.Count == 0) return;

            switch (wiretype)
            {
                case GH_WireType.dynamic:
                case GH_WireType.dynamicAlternative1:
                case GH_WireType.wireless:
                    return;
            }

            bool reveal;
            lock (HiddenSelected)
            {
                reveal = HiddenSelected.Contains(GripKey(a)) ||
                         HiddenSelected.Contains(GripKey(b));
            }
            if (!reveal) return;

            try
            {
                if (__result.Width > RevealWidth) __result.Width = RevealWidth;
            }
            catch
            {
            }
        }

        // ------------------------------------------------------------------
        // Polymita geometry
        // ------------------------------------------------------------------

        internal static float Lead(PointF output, PointF input)
        {
            float dx = input.X - output.X;
            return dx > 0f ? dx * 0.28f : 26f;
        }

        /// <summary>
        /// Polymita's corner list. Variant 0 is the three corner orthogonal
        /// wire, variant 1 leads horizontally out of both ports first.
        /// </summary>
        internal static PointF[] Corners(PointF output, PointF input,
            int variant)
        {
            if (variant == 0)
            {
                return new[]
                {
                    output,
                    new PointF(input.X, output.Y),
                    input
                };
            }

            float lead = Lead(output, input);
            return new[]
            {
                output,
                new PointF(output.X + lead, output.Y),
                new PointF(input.X - lead, input.Y),
                input
            };
        }

        /// <summary>Polymita's fillet, clamped to 45% of the shorter leg.</summary>
        private static PointF Toward(PointF from, PointF to, float distance)
        {
            float dx = to.X - from.X;
            float dy = to.Y - from.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length <= 0.0001f) return from;
            float amount = Math.Min(distance, length * 0.45f);
            return new PointF(from.X + dx / length * amount,
                from.Y + dy / length * amount);
        }

        private static void Bend(GraphicsPath path, PointF enter,
            PointF corner, PointF leave)
        {
            path.AddBezier(enter,
                new PointF(enter.X + (corner.X - enter.X) * 2f / 3f,
                    enter.Y + (corner.Y - enter.Y) * 2f / 3f),
                new PointF(leave.X + (corner.X - leave.X) * 2f / 3f,
                    leave.Y + (corner.Y - leave.Y) * 2f / 3f),
                leave);
        }

        /// <summary>Polymita's <c>Polyline</c>, verbatim.</summary>
        internal static GraphicsPath Polyline(PointF output, PointF input,
            int variant)
        {
            var path = new GraphicsPath();
            if (variant == 0)
            {
                var corner = new PointF(input.X, output.Y);
                path.AddLine(output, corner);
                path.AddLine(corner, input);
                return path;
            }

            float lead = Lead(output, input);
            var first = new PointF(output.X + lead, output.Y);
            var second = new PointF(input.X - lead, input.Y);
            PointF enterFirst = Toward(first, output, Fillet);
            PointF leaveFirst = Toward(first, second, Fillet);
            PointF enterSecond = Toward(second, leaveFirst, Fillet);
            PointF leaveSecond = Toward(second, input, Fillet);

            path.AddLine(output, enterFirst);
            Bend(path, enterFirst, first, leaveFirst);
            path.AddLine(leaveFirst, enterSecond);
            Bend(path, enterSecond, second, leaveSecond);
            path.AddLine(leaveSecond, input);
            return path;
        }

        /// <summary>
        /// Same geometry, driven by an explicit corner list. Used by the
        /// settings preview and by the wire cutter.
        /// </summary>
        internal static GraphicsPath BuildPath(PointF[] corners)
        {
            if (corners == null || corners.Length < 2) return null;

            var clean = new List<PointF>(corners.Length);
            foreach (PointF point in corners)
            {
                if (!IsValid(point)) continue;
                if (clean.Count > 0 &&
                    Distance(clean[clean.Count - 1], point) < 0.05f)
                    continue;
                clean.Add(point);
            }
            if (clean.Count < 2) return null;

            var path = new GraphicsPath();
            if (clean.Count == 2)
            {
                path.AddLine(clean[0], clean[1]);
                return path;
            }
            if (clean.Count == 3)
            {
                path.AddLine(clean[0], clean[1]);
                path.AddLine(clean[1], clean[2]);
                return path;
            }

            PointF start = clean[0];
            PointF first = clean[1];
            PointF second = clean[2];
            PointF end = clean[clean.Count - 1];

            PointF enterFirst = Toward(first, start, Fillet);
            PointF leaveFirst = Toward(first, second, Fillet);
            PointF enterSecond = Toward(second, leaveFirst, Fillet);
            PointF leaveSecond = Toward(second, end, Fillet);

            path.AddLine(start, enterFirst);
            Bend(path, enterFirst, first, leaveFirst);
            path.AddLine(leaveFirst, enterSecond);
            Bend(path, enterSecond, second, leaveSecond);
            path.AddLine(leaveSecond, end);
            return path;
        }

        /// <summary>Grasshopper's own wire bezier, for the "off" state.</summary>
        internal static GraphicsPath BuildNativePath(PointF pointA,
            PointF pointB, GH_WireDirection directionA)
        {
            // A cubic bezier reversed traces the same curve, so the visual
            // result is identical to GH_Painter.ConnectionPath for both
            // directions.
            return directionA == GH_WireDirection.left
                ? BuildNativePath(pointB, pointA)
                : BuildNativePath(pointA, pointB);
        }

        internal static GraphicsPath BuildNativePath(PointF source,
            PointF target)
        {
            float bend = 0.75f * Math.Abs(target.Y - source.Y);
            float reach = Math.Max(
                Math.Abs(0.5f * (target.X - source.X)), bend);
            var path = new GraphicsPath();
            path.AddBezier(source,
                new PointF(source.X + reach, source.Y),
                new PointF(target.X - reach, target.Y),
                target);
            return path;
        }

        private static bool IsNativeBezier(GraphicsPath path)
        {
            if (path == null) return false;
            try
            {
                if (path.PointCount != 4) return false;
                byte[] types = path.PathTypes;
                if (types.Length != 4) return false;
                for (int i = 0; i < types.Length; i++)
                    if ((types[i] & 0x07) != (int)PathPointType.Bezier)
                        return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static float DistanceToCorners(PointF[] corners,
            PointF locus)
        {
            if (corners == null || corners.Length < 2) return float.MaxValue;
            float best = float.MaxValue;
            for (int i = 1; i < corners.Length; i++)
            {
                float distance = DistanceToSegment(corners[i - 1],
                    corners[i], locus);
                if (distance < best) best = distance;
            }
            return best;
        }

        /// <summary>
        /// Mirrors GH_Document.DistanceToWire for the native bezier, so that
        /// picking still works after segmented drawing is switched off while
        /// another plug-in's polyline patch is installed.
        /// </summary>
        private static float DistanceToNativeBezier(PointF locus, float radius,
            PointF source, PointF target)
        {
            if (locus.Y < source.Y - radius && locus.Y < target.Y - radius)
                return float.MaxValue;
            if (locus.Y > source.Y + radius && locus.Y > target.Y + radius)
                return float.MaxValue;

            float bend = 0.75f * Math.Abs(target.Y - source.Y);
            float reach = Math.Max(
                Math.Abs(0.5f * (target.X - source.X)), bend);
            PointF c1 = new PointF(source.X + reach, source.Y);
            PointF c2 = new PointF(target.X - reach, target.Y);

            const int steps = 24;
            PointF previous = source;
            float best = float.MaxValue;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1f - t;
                float a = u * u * u;
                float b = 3f * u * u * t;
                float c = 3f * u * t * t;
                float d = t * t * t;
                var point = new PointF(
                    a * source.X + b * c1.X + c * c2.X + d * target.X,
                    a * source.Y + b * c1.Y + c * c2.Y + d * target.Y);
                float distance = DistanceToSegment(previous, point, locus);
                if (distance < best) best = distance;
                previous = point;
            }
            return best;
        }

        private static float DistanceToSegment(PointF a, PointF b, PointF p)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float lengthSquared = dx * dx + dy * dy;
            if (lengthSquared <= 0.0001f) return Distance(a, p);
            float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared;
            t = Math.Max(0f, Math.Min(1f, t));
            return Distance(new PointF(a.X + t * dx, a.Y + t * dy), p);
        }

        private static float Distance(PointF first, PointF second)
        {
            float dx = second.X - first.X;
            float dy = second.Y - first.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static bool IsValid(PointF point)
        {
            return !float.IsNaN(point.X) && !float.IsNaN(point.Y) &&
                   !float.IsInfinity(point.X) && !float.IsInfinity(point.Y);
        }

        /// <summary>
        /// Pen weight used only by the settings preview. The canvas itself
        /// uses Grasshopper's native pens, driven by WireDisplay.
        /// </summary>
        internal static float PenScale(WireStyle style)
        {
            switch (style)
            {
                case WireStyle.Thin: return 0.5f;
                default: return 1f;
            }
        }
    }
}
