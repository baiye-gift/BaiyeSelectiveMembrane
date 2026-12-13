using System;
using System.Collections.Generic;

namespace Baiye.SelectiveMembrane.Core
{
    // Same geometry for simulation, construction guidance and selection overlay.
    public static class FlowGuidance
    {
        public static System.Tuple<int, int> Endpoints(int cell, bool vertical, int width, int count)
        {
            if (width <= 0 || cell < 0 || cell >= count) return Tuple.Create(-1, -1);
            int a = vertical ? cell - width : cell % width == 0 ? -1 : cell - 1;
            int b = vertical ? cell + width : cell % width == width - 1 ? -1 : cell + 1;
            return Tuple.Create(a >= 0 && a < count ? a : -1, b >= 0 && b < count ? b : -1);
        }
        public static string Axis(bool vertical) => vertical ? "上 ↕ 下" : "左 ↔ 右";
        public static string Obstruction(bool vertical, bool first, bool second)
        {
            string sides = vertical ? (first && second ? "上下" : first ? "下侧" : "上侧") : (first && second ? "左右" : first ? "左侧" : "右侧");
            return !first && !second ? "两侧无实体阻挡（不代表已有介质流动）" : sides + "被挡；" + (vertical ? "检查上下出口或旋转为左右" : "检查左右出口或旋转为上下");
        }
        public static string Waiting(TransferLedger stock, BuildingState state, CellSample a, CellSample b, int world, Func<int, CellSample> read)
        {
            if (!a.Valid || !b.Valid || a.World != world || b.World != world) return "输运端点超出当前世界";
            if (!stock.Empty) return "两侧暂时无法接收，已保留物质";
            var cfg = state.Applied;
            var from = a.Mass > b.Mass ? a : b;
            var to = a.Mass > b.Mass ? b : a;
            if (from.Vacuum || from.Mass <= 0) return "等待气体或液体";
            if (!to.Accepts(from.Element)) return "两侧物质不同，等待同种物质或真空";
            if (!cfg.Allows(from.Element)) return "当前物质被拦截";
            if (a.Mass == b.Mass) return "两侧已平衡";
            if (!cfg.Permits(from.Cell == a.Cell ? 1 : -1)) return "单向限制，等待顺向压差";
            if (from.Phase == MediumPhase.Liquid && to.Y > from.Y) return "液体不会自然向上流动";
            return "等待流动";
        }
    }
}
