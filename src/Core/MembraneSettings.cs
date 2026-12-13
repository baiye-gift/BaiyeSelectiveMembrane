using System;
using System.Collections.Generic;

namespace Baiye.SelectiveMembrane.Core
{
    public sealed class MembraneSettings
    {
        // Active and limits are retained only for schema 1 deserialization.
        public bool Active, BlockList;
        public double? GasLimit, LiquidLimit;
        public int Direction; // -1 reverse, 0 both, +1 forward
        public HashSet<string> Allowed = new HashSet<string>(StringComparer.Ordinal);
        public bool Valid => Direction >= -1 && Direction <= 1 && Allowed != null;
        // Clearing the last selection must never open an unconfigured wall.
        public bool Allows(string id) => Allowed.Count != 0 && Allowed.Contains(id) != BlockList;
        public bool Permits(int direction) => Direction == 0 || Direction == direction;
        public MembraneSettings Clone() => new MembraneSettings {
            Direction = Direction, BlockList = BlockList,
            Allowed = new HashSet<string>(Allowed, StringComparer.Ordinal)
        };
    }
    public sealed class BuildingState
    {
        public MembraneSettings Applied = new MembraneSettings(), Pending;
        public bool Paused, Demolishing;
        public int Revision, InputPriority = 5;
        public int DemolitionPriority = 5, DemolitionPriorityClass;

        public void Restore(int schema)
        {
            var saved = Pending ?? Applied;
            if ((schema != 1 && schema != 2) || saved == null || !saved.Valid)
                throw new InvalidOperationException("Unsupported membrane settings");
            Applied = saved.Clone();
            if (schema == 1 && !saved.Active) Applied.Direction = 0;
            Pending = null;
        }
        public bool Request(MembraneSettings next)
        {
            if (Demolishing || next == null || !next.Valid) return false;
            Applied = next.Clone();
            Revision++;
            return true;
        }
    }
}
