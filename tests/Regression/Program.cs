using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Baiye.SelectiveMembrane.Core;

class Program
{
    static int passed;
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Test(string name, Action test) { test(); passed++; Console.WriteLine("PASS " + name); }
    static void Near(double a, double b, string message) => Check(Math.Abs(a - b) < 1e-10, message + $" ({a} != {b})");
    static TransferLedger Stock(double mass = .2, string element = "Hydrogen", MediumPhase phase = MediumPhase.Gas, int germs = 100)
    {
        var b = new TransferLedger(); var id = b.BeginIntake(element, phase, mass, 10, 12, 1); b.AcceptIntake(id, mass, 300, 1, germs); return b;
    }
    static CellSample Cell(int cell, double mass, string element = "Hydrogen", MediumPhase phase = MediumPhase.Gas, int y = 1, int world = 0, bool solid = false) => new CellSample { Cell = cell, Mass = mass, Element = element, Phase = phase, Y = y, World = world, Valid = true, Solid = solid };
    static BuildingState Settings() { var state = new BuildingState(); state.Applied.Allowed.UnionWith(new[] { "Hydrogen", "Water" }); return state; }
    static WorkPlan Plan(TransferLedger stock, BuildingState state, CellSample a, CellSample b) => TransferPolicy.Plan(stock, state, a, b, .2, id => id == a.Cell ? a : b);
    static void Main()
    {
        Test("an incomplete hydrogen cache rejects water", () => {
            var b = new TransferLedger();
            long id = b.BeginIntake("Hydrogen", MediumPhase.Gas, .2, 10, 12, 255);
            b.AcceptIntake(id, .2, 300, 255, 0);
            Check(b.BeginIntake("Water", MediumPhase.Liquid, .2, 10, 12, 255) == 0, "mixed phases admitted");
            Check(b.Capacity == .5 && b.Mass == .2, "gas lock lost");
        });
        Test("an empty cache with a reserved intake stays element locked", () => {
            var b = new TransferLedger(); long id = b.BeginIntake("Hydrogen", MediumPhase.Gas, .2, 10, 12, 255);
            Check(id != 0 && b.Mass == 0 && b.Occupied == .2, "reservation missing");
            Check(b.BeginIntake("Water", MediumPhase.Liquid, .1, 10, 12, 255) == 0, "in-flight lock lost");
        });
        Test("failed intake releases its reservation without inventing stock", () => {
            var b = new TransferLedger(); long id = b.BeginIntake("Hydrogen", MediumPhase.Gas, .2, 10, 12, 255);
            b.AcceptIntake(id, 0, 0, 255, 0); Check(b.Empty && b.Element == null, "failed consume kept phantom stock");
        });
        Test("partial consumption records actual amount and metadata", () => {
            var b = new TransferLedger(); long id = b.BeginIntake("Water", MediumPhase.Liquid, .4, 10, 12, 255);
            b.AcceptIntake(id, .05, 325, 2, 19); Check(b.Mass == .05 && b.Parcels[0].Germs == 19 && b.Parcels[0].Temperature == 325, "requested amount or snapshot metadata used");
        });
        Test("duplicate intake callbacks cannot duplicate matter", () => {
            var b = new TransferLedger(); long id = b.BeginIntake("Hydrogen", MediumPhase.Gas, .2, 10, 12, 255);
            b.AcceptIntake(id, .1, 300, 255, 0); Check(!b.AcceptIntake(id, .1, 300, 255, 0) && b.Mass == .1, "duplicate admitted");
        });
        Test("emission retains occupied capacity until confirmed", () => {
            var b = Stock(.5); var e = b.BeginEmit(.2); Check(b.Occupied == .5, "space freed early");
            Check(b.BeginEmit(.1) == null && b.BeginIntake("Hydrogen", MediumPhase.Gas, .1, 10, 12, 255) == 0, "double emit or overflow");
            b.FinishEmit(e.Id, true); Near(b.Mass, .3, "confirmed emission not deducted");
        });
        Test("failed emission retains exact heat and germs", () => {
            var b = Stock(.2); var e = b.BeginEmit(.07); b.FinishEmit(e.Id, false);
            Check(b.Mass == .2 && b.Parcels[0].Temperature == 300 && b.Parcels[0].Germs == 100, "failed output lost contents");
        });
        Test("duplicate output and old lifecycle IDs cannot settle a new request", () => {
            var b = Stock(); var e = b.BeginEmit(.05); b.FinishEmit(e.Id, true); var next = b.BeginEmit(.05);
            Check(!b.FinishEmit(e.Id, true) && b.Emission.Id == next.Id, "old ID settled new output");
        });
        Test("parallel intake and output remain within one locked gas capacity", () => {
            var b = Stock(.3); var e = b.BeginEmit(.1); var id = b.BeginIntake("Hydrogen", MediumPhase.Gas, .2, 10, 12, 255);
            Check(id != 0 && b.Occupied == .5, "parallel accounting wrong"); b.AcceptIntake(id, .2, 350, 255, 0); b.FinishEmit(e.Id, true); Near(b.Mass, .4, "parallel settlement wrong");
        });
        Test("fractional germ rounding preserves the entire original count", () => {
            var b = Stock(.2, germs: 7); int delivered = 0;
            while (!b.Empty) { var e = b.BeginEmit(.03); delivered += e.Germs; b.FinishEmit(e.Id, true); }
            Check(delivered == 7, "germ remainder discarded");
        });
        Test("different disease species remain separate physical parcels", () => {
            var b = Stock(.2, germs: 7); var id = b.BeginIntake("Hydrogen", MediumPhase.Gas, .1, 10, 12, 2); b.AcceptIntake(id, .1, 400, 2, 13);
            var e = b.BeginEmit(1); Check(e.Disease == 1 && e.Germs == 7 && e.Temperature == 300, "diseases merged"); b.FinishEmit(e.Id, true);
            e = b.BeginEmit(1); Check(e.Disease == 2 && e.Germs == 13 && e.Temperature == 400, "second parcel altered");
        });
        Test("tiny physical tails are never deleted by epsilon", () => {
            var b = Stock(1e-12); var e = b.BeginEmit(3e-13); b.FinishEmit(e.Id, true); Check(b.Mass > 0 && !b.Empty, "tiny remainder lost");
        });
        Test("saving refuses unresolved native transactions", () => {
            var b = Stock(); b.BeginEmit(.1); bool refused = false; try { b.ValidateForSave(); } catch (InvalidOperationException) { refused = true; } Check(refused, "unsafe snapshot permitted");
        });
        Test("gas and liquid use independent locked capacities", () => { Check(Stock(1, "Water", MediumPhase.Liquid).Capacity == 2 && Stock().Capacity == .5, "capacity wrong"); });
        Test("passive flow caps at half the available difference", () => {
            var p = Plan(new TransferLedger(), Settings(), Cell(10, .06), Cell(12, .04)); Near(p.Intake, .01, "equalization overshot");
        });
        Test("passive flow cannot treat foreign trace gas as vacuum", () => {
            Check(!Plan(new TransferLedger(), Settings(), Cell(10, 1), Cell(12, 1e-12, "Oxygen")).HasWork, "trace overwritten");
        });
        Test("passive liquid cannot pump upward", () => {
            Check(!Plan(new TransferLedger(), Settings(), Cell(10, 100, "Water", MediumPhase.Liquid, 1), Cell(12, 0, "Vacuum", y: 3)).HasWork, "free upward pumping");
        });
        Test("passive liquid can flow downward", () => {
            var p = Plan(new TransferLedger(), Settings(), Cell(10, 100, "Water", MediumPhase.Liquid, 3), Cell(12, 0, "Vacuum", y: 1)); Near(p.Intake, 2.0, "downward flow blocked");
        });
        Test("foreign media on both sides retain stock at zero demand", () => {
            var b = Stock(); var p = Plan(b, Settings(), Cell(10, 20, "Water", MediumPhase.Liquid), Cell(12, 20, "Water", MediumPhase.Liquid)); Check(!p.HasWork && b.Mass == .2, "blocked stock changed");
        });
        Test("world boundaries and solid recipients never transfer", () => {
            Check(!Plan(new TransferLedger(), Settings(), Cell(10, 1), Cell(12, 0, "Vacuum", world: 1)).HasWork, "cross-world");
            Check(!Plan(new TransferLedger(), Settings(), Cell(10, 1), Cell(12, 0, "Vacuum", solid: true)).HasWork, "solid output");
        });
        Test("demolition permits zero-power return to original source while paused", () => {
            var state = Settings(); state.Paused = state.Demolishing = true; var p = Plan(Stock(), state, Cell(10, 1), Cell(12, 0, "Vacuum"));
            Check(p.Output == .2 && p.Target == 10 && p.Intake == 0, "safe demolition return wrong");
        });
        Test("random transfer failures conserve mass heat and all germs", () => {
            var random = new Random(182); var b = new TransferLedger(); double consumed = 0, heat = 0, emitted = 0, emittedHeat = 0; int germs = 0, emittedGerms = 0;
            for (int i = 0; i < 3000; i++)
            {
                double amount = Math.Min(.03, Math.Max(0, .5 - b.Occupied));
                if (amount > 0) { var id = b.BeginIntake("Hydrogen", MediumPhase.Gas, amount, 10, 12, 1); double actual = amount * random.NextDouble(); double temp = 270 + random.Next(50); int count = random.Next(20); b.AcceptIntake(id, actual, temp, 1, count); consumed += actual; heat += actual * temp; germs += count; }
                var ticket = b.BeginEmit(.03 * random.NextDouble());
                if (ticket != null) { bool success = random.Next(4) != 0; if (success) { emitted += ticket.Mass; emittedHeat += ticket.Mass * ticket.Temperature; emittedGerms += ticket.Germs; } b.FinishEmit(ticket.Id, success); }
            }
            Near(consumed, emitted + b.Mass, "mass not conserved"); Check(Math.Abs(heat - emittedHeat - b.Parcels.Sum(p => p.Mass * p.Temperature)) < 1e-7, "heat not conserved"); Check(germs == emittedGerms + b.Parcels.Sum(p => p.Germs), "germs not conserved");
        });
        Test("passive shared-source transactions stay exclusive until delivered", () => {
            var claims = new PassiveClaims(); var first = Stock(.01); var second = new TransferLedger();
            Check(claims.Claim(first, 10, 12) && !claims.Claim(second, 10, 14), "shared-source passive overdraw admitted");
            var e = first.BeginEmit(.01); first.FinishEmit(e.Id, false); claims.Settle(first);
            Check(!claims.Claim(second, 10, 14), "failed emission prematurely released source");
            e = first.BeginEmit(.01); first.FinishEmit(e.Id, true); claims.Settle(first);
            Check(claims.Claim(second, 10, 14), "settled source permanently reserved");
        });
        Test("passive shared-target and reversed-route requests cannot overlap", () => {
            var claims = new PassiveClaims(); var first = Stock(); var second = new TransferLedger();
            claims.Claim(first, 10, 12); Check(!claims.Claim(second, 14, 12) && !claims.Claim(second, 12, 10), "related passive routes overlapped");
        });
        Test("failed empty intake releases both passive endpoint claims", () => {
            var claims = new PassiveClaims(); var first = new TransferLedger(); var second = new TransferLedger();
            claims.Claim(first, 10, 12); var id = first.BeginIntake("Hydrogen", MediumPhase.Gas, .01, 10, 12, 255); first.AcceptIntake(id, 0, 0, 255, 0); claims.Settle(first);
            Check(claims.Claim(second, 10, 12), "empty failed transaction blocked network");
        });
        Test("repeated and reversed claims by one owner remain exclusive without allocation", () => {
            var claims = new PassiveClaims(); var owner = Stock(.01); var other = new TransferLedger();
            Check(claims.Claim(owner, 10, 12), "initial reservation failed");
            for (int i = 0; i < 64; i++) { claims.Claim(owner, 10, 12); claims.Claim(owner, 12, 10); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool accepted = true;
            for (int i = 0; i < 10000; i++) { accepted &= claims.Claim(owner, 10, 12); accepted &= claims.Claim(owner, 12, 10); }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(accepted && allocated == 0, $"repeat claims allocated {allocated} bytes or rejected their owner");
            Check(!claims.Claim(other, 10, 14) && !claims.Claim(other, 14, 12), "repeated claim lost an endpoint");
            var ticket = owner.BeginEmit(.01); owner.FinishEmit(ticket.Id, true); claims.Settle(owner);
            Check(claims.Claim(other, 10, 12), "repeated route did not release both endpoints");
        });
        Test("a route with one shared endpoint releases its single cell", () => {
            var claims = new PassiveClaims(); var owner = new TransferLedger(); var other = new TransferLedger();
            Check(claims.Claim(owner, 10, 10) && claims.Claim(owner, 10, 10), "same-cell claim rejected");
            Check(!claims.Claim(other, 10, 12), "same-cell route did not reserve its endpoint");
            claims.Settle(owner);
            Check(claims.Claim(other, 10, 12), "same-cell route did not release its endpoint");
        });
        Test("settlement releases every route owned by one ledger and preserves unrelated owners", () => {
            var claims = new PassiveClaims(); var owner = new TransferLedger(); var neighbour = Stock(); var next = new TransferLedger();
            Check(claims.Claim(owner, 10, 12) && claims.Claim(owner, 12, 14) && claims.Claim(owner, 20, 22), "multi-route reservation failed");
            Check(claims.Claim(neighbour, 30, 32), "unrelated reservation failed");
            claims.Settle(owner);
            Check(claims.Claim(next, 10, 12) && claims.Claim(next, 14, 20) && claims.Claim(next, 22, 24), "settlement forgot an earlier route");
            Check(!claims.Claim(next, 30, 34) && !claims.Claim(next, 34, 32), "settlement released another owner's route");
        });
        Test("a conflicting claim never reserves its free endpoint", () => {
            var claims = new PassiveClaims(); var owner = new TransferLedger(); var blocker = Stock(); var next = new TransferLedger(); var unclaimed = new TransferLedger();
            Check(claims.Claim(owner, 10, 11) && claims.Claim(blocker, 12, 14), "initial routes failed");
            Check(!claims.Claim(owner, 16, 12) && !claims.Claim(owner, 14, 18), "conflicting route accepted");
            Check(claims.Claim(next, 16, 18), "failed route partially reserved a free endpoint");
            Check(!claims.Claim(unclaimed, 24, 12) && !claims.Claim(unclaimed, 14, 26), "new owner's conflicting route accepted");
            Check(claims.Claim(next, 24, 26), "new owner's failed route partially reserved a free endpoint");
            claims.Settle(unclaimed);
            Check(!claims.Claim(unclaimed, 24, 26), "failed new owner released the successful owner's endpoints");
            claims.Settle(owner);
            Check(claims.Claim(owner, 10, 11), "original route did not release");
            Check(!claims.Claim(owner, 16, 18) && !claims.Claim(owner, 12, 14), "failed route settlement released another owner");
        });
        Test("an empty parcel list retains passive claims while intake is in flight", () => {
            var claims = new PassiveClaims(); var owner = new TransferLedger(); var other = new TransferLedger();
            Check(claims.Claim(owner, 10, 12), "initial reservation failed");
            long id = owner.BeginIntake("Hydrogen", MediumPhase.Gas, .01, 10, 12, 255);
            claims.Settle(owner);
            Check(owner.Parcels.Count == 0 && owner.InFlight && !claims.Claim(other, 10, 12), "in-flight intake released its endpoints");
            owner.AcceptIntake(id, 0, 0, 255, 0); claims.Settle(owner);
            Check(claims.Claim(other, 10, 12), "zero-mass intake did not release its endpoints");
        });
        Test("stock in-flight emission failure and partial delivery retain passive claims", () => {
            var claims = new PassiveClaims(); var owner = Stock(.02); var other = new TransferLedger();
            Check(claims.Claim(owner, 10, 12), "initial reservation failed");
            claims.Settle(owner); Check(!claims.Claim(other, 10, 12), "held stock released its endpoints");
            var ticket = owner.BeginEmit(.01); claims.Settle(owner);
            Check(!claims.Claim(other, 10, 12), "in-flight emission released its endpoints");
            owner.FinishEmit(ticket.Id, false); claims.Settle(owner);
            Check(!claims.Claim(other, 10, 12), "failed emission released its endpoints");
            ticket = owner.BeginEmit(.01); owner.FinishEmit(ticket.Id, true); claims.Settle(owner);
            Check(!claims.Claim(other, 10, 12), "partial delivery released remaining stock's endpoints");
            ticket = owner.BeginEmit(owner.Mass); owner.FinishEmit(ticket.Id, true); claims.Settle(owner);
            Check(claims.Claim(other, 10, 12), "final delivery did not release its endpoints");
        });
        Test("completed emission cannot release claims while a parallel intake remains in flight", () => {
            var claims = new PassiveClaims(); var owner = Stock(.01); var other = new TransferLedger();
            Check(claims.Claim(owner, 10, 12), "initial reservation failed");
            var ticket = owner.BeginEmit(.01); long id = owner.BeginIntake("Hydrogen", MediumPhase.Gas, .01, 10, 12, 255);
            owner.FinishEmit(ticket.Id, true); claims.Settle(owner);
            Check(owner.Parcels.Count == 0 && owner.InFlight && !claims.Claim(other, 10, 12), "parallel intake lost its endpoints");
            owner.AcceptIntake(id, 0, 0, 255, 0); claims.Settle(owner);
            Check(claims.Claim(other, 10, 12), "last parallel callback did not release its endpoints");
        });
        Test("repeated settlement cannot release a newer owner's claims", () => {
            var claims = new PassiveClaims(); var old = new TransferLedger(); var current = Stock(); var other = new TransferLedger();
            Check(claims.Claim(old, 10, 12), "initial reservation failed"); claims.Settle(old);
            Check(claims.Claim(current, 10, 12), "released route not reusable");
            claims.Settle(old); claims.Settle(old);
            Check(!claims.Claim(other, 10, 12), "repeat settlement released the newer owner");
        });
        Test("clear forgets owners as well as cells before endpoints are reused", () => {
            var claims = new PassiveClaims(); var old = new TransferLedger(); var current = Stock(); var other = new TransferLedger();
            Check(claims.Claim(old, 10, 12) && claims.Claim(old, 20, 22), "initial reservation failed");
            claims.Clear(); Check(claims.Claim(current, 10, 12) && claims.Claim(current, 20, 22), "clear left occupied cells");
            claims.Settle(old);
            Check(!claims.Claim(other, 10, 12) && !claims.Claim(other, 20, 22), "old owner survived clear and released current claims");
            claims.Clear(); claims.Clear();
            Check(claims.Claim(other, 10, 12) && claims.Claim(other, 20, 22), "repeated clear left occupied cells");
        });
        Test("settling an unclaimed empty ledger allocates no temporary lists", () => {
            var claims = new PassiveClaims(); var held = Stock(); var unclaimed = new TransferLedger(); var other = new TransferLedger();
            for (int i = 0; i < 128; i++) Check(claims.Claim(held, 100 + i * 2, 101 + i * 2), "held routes failed");
            for (int i = 0; i < 64; i++) claims.Settle(unclaimed);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20000; i++) claims.Settle(unclaimed);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(allocated == 0, $"unclaimed settlement allocated {allocated} bytes");
            Check(!claims.Claim(other, 100, 355), "unclaimed settlement released held routes");
        });
        Test("visual neighbours cannot wrap rows or leave the grid", () => {
            Check(VisualPolicy.Mask(39, 20, 400, _ => true) == 13, "right edge wrapped");
            Check(VisualPolicy.Mask(0, 20, 400, _ => true) == 10, "corner escaped");
            Check(VisualPolicy.Mask(399, 20, 400, _ => true) == 5, "top corner escaped");
        });
        Test("visual adjacency only connects supplied completed members", () => {
            var cells = new HashSet<int> { 167, 169, 188 };
            Check(VisualPolicy.Mask(168, 20, 400, cells.Contains) == 11, "completed neighbours missing");
            cells.Remove(169);
            Check(VisualPolicy.Mask(168, 20, 400, cells.Contains) == 9, "removed neighbour still shown");
        });
        Test("rotated frames map world joins into local art coordinates", () => {
            Check(VisualPolicy.LocalMask(8, 1) == 1, "world north is not local west at R90");
            Check(VisualPolicy.LocalMask(1, 1) == 4, "world west is not local south at R90");
            for (int mask = 0; mask < 16; mask++) Check(VisualPolicy.LocalMask(mask, 4) == mask, "full turn changes neighbours");
        });
        Test("drain marker shrinks with remaining cache and hides outside drain", () => {
            var state = Settings(); var capacity = 1.0;
            Check(VisualPolicy.DrainSegments(state, .9, capacity) == 0, "idle building showed a drain marker");
            state.Pending = state.Applied.Clone();
            Check(VisualPolicy.DrainSegments(state, capacity, capacity) == 3, "full cache marker not full");
            Check(VisualPolicy.DrainSegments(state, .5, capacity) == 2, "half cache marker did not shrink");
            Check(VisualPolicy.DrainSegments(state, .01, capacity) == 1, "remaining cache marker vanished too early");
            Check(VisualPolicy.DrainSegments(state, 0, capacity) == 0, "empty cache marker remained filled");
            state.Pending = null; state.Demolishing = true;
            Check(VisualPolicy.DrainSegments(state, .5, capacity) == 2, "deconstruction omitted its return-stock marker");
        });
        Test("door display transitions do not depend on filtration pause", () => {
            Check(VisualPolicy.DoorClip(true, true) == "opening" && VisualPolicy.DoorClip(false, true) == "closing", "transition clip mismatch");
            Check(VisualPolicy.DoorClip(true, false) == "open" && VisualPolicy.DoorClip(false, false) == "closed", "stable clip mismatch");
        });
        Test("transport geometry distinguishes wall axes and rejects grid wrapping", () => {
            var horizontal = FlowGuidance.Endpoints(168, false, 20, 400); var vertical = FlowGuidance.Endpoints(168, true, 20, 400);
            Check(horizontal.Item1 == 167 && horizontal.Item2 == 169 && vertical.Item1 == 148 && vertical.Item2 == 188, "wall sides wrong");
            Check(FlowGuidance.Endpoints(39, false, 20, 400).Item2 == -1 && FlowGuidance.Endpoints(20, false, 20, 400).Item1 == -1, "row wrap");
            Check(FlowGuidance.Endpoints(0, true, 20, 400).Item1 == -1 && FlowGuidance.Endpoints(399, true, 20, 400).Item2 == -1, "border escaped");
        });
        Test("one top-wall tile transfers oxygen only across its vertical axis", () => {
            var state = Settings(); state.Applied.Allowed.Add("Oxygen");
            var oxygen = Cell(188, 1.252, "Oxygen", y: 9); var vacuum = Cell(148, 0, "Vacuum", y: 7);
            Check(Plan(new TransferLedger(), state, oxygen, vacuum).Intake > 0, "one rotated tile cannot pass oxygen");
            Check(!Plan(new TransferLedger(), state, Cell(167, 400, "Salt", solid: true), Cell(169, 400, "Salt", solid: true)).HasWork, "default axis passes neighboring solids");
            Check(FlowGuidance.Obstruction(false, true, true).Contains("旋转为上下"), "no actionable top-wall hint");
        });
        Test("empty lists seal both modes", () => {
            var state = new BuildingState();
            foreach (bool block in new[] {false,true}) {
                state.Applied.BlockList = block;
                Check(!Plan(new TransferLedger(),state,Cell(10,1),Cell(12,0,"Vacuum")).HasWork,"unconfigured opening");
            }
        });
        Test("multi-select allow and block use complementary membership", () => {
            var state = Settings();
            foreach (bool block in new[] {false,true}) {
                state.Applied.BlockList = block;
                foreach (string id in new[] {"Hydrogen","Water","Oxygen"}) {
                    var plan = Plan(new TransferLedger(),state,Cell(10,1,id,id=="Water"?MediumPhase.Liquid:MediumPhase.Gas),Cell(12,0,"Vacuum"));
                    Check(plan.HasWork == ((id!="Oxygen") != block),"wrong rule for "+id);
                }
            }
        });
        Test("both directions follow pressure and one-way cannot pump uphill", () => {
            var state=Settings();
            Check(state.Applied.Direction==0,"new membrane not bidirectional");
            foreach (int direction in new[]{0,1,-1}) {
                state.Applied.Direction=direction;
                foreach(int sign in new[]{-1,1}) {
                    var plan=Plan(new TransferLedger(),state,Cell(10,1+sign),Cell(12,1-sign));
                    Check(plan.HasWork==(direction==0||sign==direction),"direction ignored");
                }
            }
        });
        Test("editing with held material immediately replaces the rule and returns old stock", () => {
            var state=Settings(); var stock=Stock(); var next=state.Applied.Clone();
            next.BlockList=true;
            Check(state.Request(next)&&state.Pending==null&&state.Applied.BlockList,"edit blocked");
            next.Allowed.Clear();
            var plan=Plan(stock,state,Cell(10,1),Cell(12,0,"Vacuum"));
            Check(plan.Target==10&&plan.Output==stock.Mass&&state.Applied.Allowed.Count==2,"lost stock or aliased selection");
            Check(state.Request(next),"second change blocked");
        });
        Test("old pressure configuration and passive direction migrate safely", () => {
            var state=Settings(); state.Applied.Direction=1; state.Applied.GasLimit=0;
            state.Restore(1);
            Check(state.Applied.Direction==0&&state.Applied.GasLimit==null,"legacy restriction survived");
            Check(Plan(new TransferLedger(),state,Cell(10,0,"Vacuum"),Cell(12,1)).HasWork,"reverse blocked");
        });
        Test("legacy pending powered mode becomes one-way without power", () => {
            var state=Settings(); state.Pending=new MembraneSettings { Active=true, Direction=-1 };
            state.Pending.Allowed.Add("Oxygen"); state.Restore(1);
            Check(!state.Applied.Active&&state.Applied.Direction==-1&&state.Applied.Allows("Oxygen")&&state.Pending==null,"legacy selection lost");
        });
        Test("pause prevents new intake and demolition rejects edits", () => {
            var state=Settings(); state.Paused=true;
            Check(!Plan(new TransferLedger(),state,Cell(10,1),Cell(12,0,"Vacuum")).HasWork,"paused intake");
            state.Demolishing=true; Check(!state.Request(new MembraneSettings()),"demolition edit");
        });
        Test("edits while callback is pending settle once", () => {
            var state=Settings(); var stock=new TransferLedger();
            long id=stock.BeginIntake("Hydrogen",MediumPhase.Gas,.2,10,12,1);
            state.Request(new MembraneSettings());
            Check(!Plan(stock,state,Cell(10,1),Cell(12,0,"Vacuum")).HasWork,"overlap");
            stock.AcceptIntake(id,.2,310,1,7);
            var plan=Plan(stock,state,Cell(10,1),Cell(12,0,"Vacuum"));
            Check(plan.Target==10&&plan.Output==.2,"did not return");
        });
        Test("closed filter cannot leak old stock if its source changed", () => {
            var stock=Stock();
            var plan=Plan(stock,new BuildingState(),Cell(10,1,"Oxygen"),Cell(12,0,"Vacuum"));
            Check(!plan.HasWork&&stock.Mass==.2,"blocked return leaked");
        });
        Test("blocked destination returns to matching source", () => {
            var p=Plan(Stock(),Settings(),Cell(10,1),Cell(12,1,"Oxygen"));
            Check(p.Output==.2&&p.Target==10,"stranded on blocked exit");
        });
        Test("visuals distinguish idle, working, pause and deconstruction", () => {
            var state=Settings();
            Check(VisualPolicy.Signal(state,0)==VisualSignal.Idle&&VisualPolicy.Signal(state,1)==VisualSignal.Working,"idle");
            state.Paused=true;Check(VisualPolicy.Signal(state,1)==VisualSignal.Paused,"pause");
            state.Demolishing=true;Check(VisualPolicy.Signal(state,1)==VisualSignal.Draining&&!VisualPolicy.ShowPauseBadge(true,true),"demolition");
        });
        Console.WriteLine($"{passed} regression scenarios passed");
    }
}
