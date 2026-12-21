using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using KSerialization;
using Newtonsoft.Json;
using HarmonyLib;
using UnityEngine;
using Baiye.SelectiveMembrane.Core;

namespace Baiye.SelectiveMembrane
{
    public sealed class SavedBuilding
    {
        public int Schema = 1;
        public BuildingState State = new BuildingState();
        public TransferLedger[] Units;
    }
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class MembraneBuilding : KMonoBehaviour, ISim200ms
    {
        [Serialize] string snapshot;
        public BuildingState State { get; private set; } = new BuildingState();
        public TransferLedger[] Units { get; private set; }
        public int[] Cells { get; private set; }
        public bool Vertical { get; private set; }
        public int World { get; private set; }
        public bool Ready { get; private set; }
        internal bool EarlyDemolition;
        readonly Queue<System.Tuple<float, double>> deliveries = new Queue<System.Tuple<float, double>>();
        float simulatedTime;
        float lastDeliveryAt = float.NegativeInfinity;
        public double RecentRate { get { TrimDeliveries(); return deliveries.Sum(d => d.Item2) / 5; } }
        internal bool DeliveredRecently => simulatedTime - lastDeliveryAt <= .5f;
        protected override void OnSpawn()
        {
            base.OnSpawn();
            Cells = GetComponent<Building>().PlacementCells.ToArray();
            World = Grid.WorldIdx[Cells[0]];
            bool rotated = (GetComponent<Rotatable>()?.GetOrientation() ?? Orientation.Neutral) != Orientation.Neutral;
            Vertical = rotated;
            Units = Cells.Select(_ => new TransferLedger()).ToArray();
            if (!string.IsNullOrEmpty(snapshot))
            {
                var saved = JsonConvert.DeserializeObject<SavedBuilding>(snapshot);
                if (saved.Units?.Length != Cells.Length || saved.State == null) throw new InvalidOperationException("Unsupported membrane save state");
                State = saved.State; State.Restore(saved.Schema); Units = saved.Units;
                foreach (var unit in Units) unit.ValidateForSave();
            }
            foreach (var unit in Units) if (!unit.Empty) NativeTransfer.Passive.Claim(unit, unit.Source, unit.Target);
            if (EarlyDemolition) State.Demolishing = true;
            Subscribe((int)GameHashes.CopySettings, CopySettings);
            Ready = true;
        }
        [OnSerializing] void Serialize()
        {
            foreach (var unit in Units) unit.ValidateForSave();
            snapshot = JsonConvert.SerializeObject(new SavedBuilding { Schema = 2, State = State, Units = Units });
        }
        protected override void OnCleanUp()
        {
            Ready = false;
            if (MembraneRecovery.Instance != null)
                foreach (var unit in Units ?? Array.Empty<TransferLedger>()) if (!unit.Empty) MembraneRecovery.Instance.Adopt(unit, World);
            base.OnCleanUp();
        }
        public System.Tuple<int, int> Endpoints(int index)
        {
            return FlowGuidance.Endpoints(Cells[index], Vertical, Grid.WidthInCells, Grid.CellCount);
        }
        internal WorkPlan Plan(int index, double dt)
        {
            var endpoints = Endpoints(index);
            var a = NativeTransfer.Read(endpoints.Item1); var b = NativeTransfer.Read(endpoints.Item2);
            if (!Ready || a.World != World || b.World != World || Cells.Any(c => !Grid.Solid[c])) return new WorkPlan();
            if (!Units[index].Empty)
            {
                var loaded = NativeTransfer.Resolve(Units[index].Element);
                if (loaded == null || loaded.IsLiquid != (Units[index].Phase == MediumPhase.Liquid)) return new WorkPlan();
            }
            return TransferPolicy.Plan(Units[index], State, a, b, dt, NativeTransfer.Read);
        }
        public void Sim200ms(float dt)
        {
            if (!Ready || NativeTransfer.Saving || dt <= 0) return;
            simulatedTime += dt;
            Prepare();
            for (int i = 0; i < Units.Length && Ready; i++)
            {
                if (Units[i].Empty && (State.Paused || State.Demolishing || State.Applied.Allowed.Count == 0)) continue;
                var plan = Plan(i, dt);
                if (plan.Output > 0)
                    NativeTransfer.Emit(Units[i], plan.Target, plan.Output, double.PositiveInfinity, plan.Target == plan.Source ? null : (System.Action<double>)Delivered);
                else if (plan.Intake > 0)
                    NativeTransfer.Intake(Units[i], plan);
            }
        }
        void Delivered(double amount) { lastDeliveryAt = simulatedTime; deliveries.Enqueue(Tuple.Create(lastDeliveryAt, amount)); TrimDeliveries(); }
        void TrimDeliveries() { while (deliveries.Count > 0 && simulatedTime - deliveries.Peek().Item1 > 5) deliveries.Dequeue(); }
        public bool Apply(Core.MembraneSettings cfg) => State.Request(cfg);
        public void Pause() { State.Paused = !State.Paused; }
        public void CancelDemolition() { State.Demolishing = false; GetComponent<Deconstructable>().CancelDeconstruction(); GetComponent<MembraneDoor>()?.RefreshNavigation(true); }
        void CopySettings(object data)
        {
            var source = (data as GameObject)?.GetComponent<MembraneBuilding>();
            if (source == null || !source.Ready || source == this || !Ready) return;
            var copied = source.State.Applied.Clone();
            if (source.Vertical != Vertical) copied.Direction = State.Applied.Direction;
            Apply(copied);
        }
        internal void Prepare()
        {
            GetComponent<MembraneDoor>()?.RefreshNavigation();
            if (State.Demolishing && Units.All(u => u.Empty) && (GetComponent<MembraneDoor>()?.Travelers ?? 0) == 0)
            {
                var demolition = GetComponent<Deconstructable>();
                MembraneDeconstruction.Releasing = true;
                try
                {
                    GetComponent<Prioritizable>()?.SetMasterPriority(new PrioritySetting((PriorityScreen.PriorityClass)State.DemolitionPriorityClass, State.DemolitionPriority));
                    demolition.QueueDeconstruction(false);
                }
                finally { MembraneDeconstruction.Releasing = false; }
            }
        }
        public string Status()
        {
            if (State.Demolishing) return MembraneStrings.Text("等待安全退料后拆除", "Waiting to return stored media safely before deconstruction");
            if (Units.Any(u => !u.Empty && NativeTransfer.Resolve(u.Element) == null))
                return MembraneStrings.Text("物质模组未加载，库存已保留", "Missing element mod · stock retained");
            if ((State.Paused || State.Applied.Allowed.Count == 0) && Units.Any(u => !u.Empty))
                return MembraneStrings.Text("已停止筛分 · 等待原侧接收余料", "Stopped · waiting to return stock");
            if (State.Paused) return MembraneStrings.Text("筛分已暂停", "Filtration paused");
            if (State.Applied.Allowed.Count == 0) return MembraneStrings.Text("已封闭 · 名单为空", "Sealed · empty list");
            if (Units.Any(u => u.InFlight)) return MembraneStrings.Text("正在筛分", "Filtering");
            for (int i = 0; i < Units.Length; i++)
                if (Plan(i, .2).HasWork) return RecentRate > 0
                    ? MembraneStrings.Text($"正在筛分 · {BaiyeUnits.Rate(RecentRate)}", $"Filtering · {BaiyeUnits.Rate(RecentRate)}")
                    : MembraneStrings.Text("正在筛分", "Filtering");
            var reasons = new List<string>();
            for (int i = 0; i < Units.Length; i++)
            {
                var ends = Endpoints(i); var a = NativeTransfer.Read(ends.Item1); var b = NativeTransfer.Read(ends.Item2);
                string reason = Units[i].Empty && (a.Solid || b.Solid) ? FlowGuidance.Obstruction(Vertical, a.Solid, b.Solid) : FlowGuidance.Waiting(Units[i], State, a, b, World, NativeTransfer.Read);
                if (!reasons.Contains(reason)) reasons.Add(reason);
            }
            return string.Join("；", reasons);
        }
    }
    [HarmonyPatch(typeof(AccessControl), "OnCopySettings")]
    internal static class MembranePermissionCopyGuard
    {
        static bool Prefix(AccessControl __instance, object data) => __instance.GetComponent<MembraneBuilding>() == null;
    }
    [HarmonyPatch(typeof(Deconstructable), nameof(Deconstructable.QueueDeconstruction), new[] { typeof(bool) })]
    internal static class MembraneDeconstruction
    {
        internal static bool Releasing;
        static bool Prefix(Deconstructable __instance)
        {
            var membrane = __instance.GetComponent<MembraneBuilding>();
            if (membrane == null || Releasing) return true;
            // Native Deconstructable may restore its marked order before our
            // component's OnSpawn has reconstructed the saved unit ledgers.
            if (!membrane.Ready) { membrane.EarlyDemolition = true; return false; }
            if (!membrane.State.Demolishing)
            {
                var priority = membrane.GetComponent<Prioritizable>()?.GetMasterPriority() ?? new PrioritySetting(PriorityScreen.PriorityClass.basic, 5);
                membrane.State.DemolitionPriority = priority.priority_value;
                membrane.State.DemolitionPriorityClass = (int)priority.priority_class;
            }
            membrane.State.Demolishing = true;
            membrane.GetComponent<MembraneDoor>()?.RefreshNavigation(true);
            return membrane.Units.All(u => u.Empty) && (membrane.GetComponent<MembraneDoor>()?.Travelers ?? 0) == 0;
        }
    }
    [HarmonyPatch(typeof(Deconstructable), "OnCompleteWork")]
    internal static class MembraneDemolitionCompleteGuard
    {
        static bool Prefix(Deconstructable __instance)
        {
            var membrane = __instance.GetComponent<MembraneBuilding>();
            return membrane == null || (membrane.Units.All(u => u.Empty) && (membrane.GetComponent<MembraneDoor>()?.Travelers ?? 0) == 0);
        }
    }
    [HarmonyPatch(typeof(Deconstructable), "CancelDeconstruction")]
    internal static class MembraneCancelDeconstruction
    {
        static void Postfix(Deconstructable __instance) { var membrane = __instance.GetComponent<MembraneBuilding>(); if (membrane != null) membrane.State.Demolishing = false; }
    }
    [HarmonyPatch(typeof(WorldDamage), nameof(WorldDamage.ApplyDamage), new[] { typeof(Sim.WorldDamageInfo) })]
    internal static class MembranePressureImmunity
    {
        static bool Prefix(Sim.WorldDamageInfo damage_info, ref float __result)
        {
            if (!Grid.IsValidCell(damage_info.gameCell) || Grid.Objects[damage_info.gameCell, (int)ObjectLayer.Building]?.GetComponent<MembraneBuilding>() == null) return true;
            __result = 0; return false;
        }
    }
}
