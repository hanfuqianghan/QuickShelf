﻿﻿using System;
using System.Drawing;
using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class QuickShelfInfo : GH_AssemblyInfo
    {
        public const string VersionText = "1.8.2";

        public override string Name => "QuickShelf";
        public override Bitmap Icon => Brand.Icon;
        public override string Description =>
            "Favourites, recipes, fast wiring, Polymita-style segmented wires, TravelingLight-style thick/thin/hidden wires, native labels and canvas tools for Grasshopper. " +
            "支持鼠标位置收藏栏、拾取、完整配置归档、配方、快速连线、Polymita 式分段连线、TravelingLight 式粗/细/无线切换、组件名称开关与画布工具（Rhino 7 / 8 / 9）。";
        public override Guid Id => new Guid("8a1c40f4-5f38-4a0e-9d55-2f3f6c1b7a61");
        public override string AuthorName => "QuickShelf";
        public override string AuthorContact => "";
        public override string Version => VersionText;
    }
}

