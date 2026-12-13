using System;

namespace Baiye.SelectiveMembrane.Core
{
    public struct CellSample
    {
        public int Cell, World, Y;
        public bool Valid, Solid;
        public string Element;
        public MediumPhase Phase;
        public double Mass;
        public bool Vacuum => Element == "Vacuum";
        public bool Accepts(string element) => Valid && !Solid && (Vacuum || Element == element);
    }
    public sealed class WorkPlan
    {
        public int Source = -1, Target = -1;
        public string Element;
        public MediumPhase Phase;
        public double Intake, Output;

        public bool HasWork => Intake > 0 || Output > 0;
    }
    public static class TransferPolicy
    {
        public static WorkPlan Plan(TransferLedger stock, BuildingState state, CellSample a, CellSample b, double dt, Func<int, CellSample> read)
        {
            var plan = new WorkPlan();
            if (dt <= 0 || !TransferLedger.Finite(dt) || !a.Valid || !b.Valid || a.World != b.World || stock.InFlight) return plan;
            var cfg = state.Applied;
            if (!stock.Empty)
            {
                // Never discard parcels on edit. Prefer returning newly excluded
                // material to its source, retaining it if the source is temporarily blocked.
                var source = read(stock.Source);
                var target = read(stock.Target);
                bool excluded = state.Paused || !cfg.Allows(stock.Element)
                    || !cfg.Permits(stock.Source == a.Cell ? 1 : -1);
                if (excluded || state.Demolishing || target.World != a.World || !target.Accepts(stock.Element))
                {
                    if (source.World == a.World && source.Accepts(stock.Element)) target = source;
                    else if (excluded && !state.Demolishing) return plan;
                }
                if (target.World != a.World || !target.Accepts(stock.Element)) return plan;
                plan.Source = stock.Source; plan.Target = target.Cell;
                plan.Element = stock.Element; plan.Phase = stock.Phase;
                plan.Output = stock.Mass;
                return plan;
            }
            if (state.Demolishing || state.Paused || a.Solid || b.Solid || a.Mass == b.Mass) return plan;
            bool forward = a.Mass > b.Mass;
            var from = forward ? a : b;
            var to = forward ? b : a;
            if (!cfg.Permits(forward ? 1 : -1) || from.Vacuum || !cfg.Allows(from.Element)
                || !to.Accepts(from.Element) || (from.Phase == MediumPhase.Liquid && to.Y > from.Y)) return plan;
            plan.Element = from.Element; plan.Phase = from.Phase;
            plan.Source = from.Cell; plan.Target = to.Cell;
            double capacity = from.Phase == MediumPhase.Gas ? .5 : 2;
            plan.Intake = Math.Min(capacity, Math.Min(capacity * dt / .2, (from.Mass - to.Mass) / 2));
            return plan;
        }
    }
}
