using System.Collections.Generic;

namespace Baiye.SelectiveMembrane.Core
{
    // Serialize passive equalizations sharing either endpoint. The claim spans
    // consume, held stock, emission and failed-output retries.
    public sealed class PassiveClaims
    {
        readonly Dictionary<int, TransferLedger> cells = new Dictionary<int, TransferLedger>();
        readonly Dictionary<TransferLedger, List<int>> owners = new Dictionary<TransferLedger, List<int>>();
        public bool Claim(TransferLedger owner, int source, int target)
        {
            bool sourceHeld = cells.TryGetValue(source, out var s), targetHeld = cells.TryGetValue(target, out var t);
            if ((sourceHeld && s != owner) || (targetHeld && t != owner)) return false;
            if (!owners.TryGetValue(owner, out var endpoints)) owners.Add(owner, endpoints = new List<int>(2));
            if (!sourceHeld) endpoints.Add(source);
            if (target != source && !targetHeld) endpoints.Add(target);
            cells[source] = cells[target] = owner; return true;
        }
        public void Settle(TransferLedger owner)
        {
            if (!owner.Empty || !owners.TryGetValue(owner, out var endpoints)) return;
            foreach (int cell in endpoints) cells.Remove(cell);
            owners.Remove(owner);
        }
        public void Clear() { cells.Clear(); owners.Clear(); }
    }
}
