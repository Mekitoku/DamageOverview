using System;
using System.Collections.Generic;
using System.Linq;

namespace DamageOverview
{
    /// <summary>Ordered by urgency.</summary>
    public enum DamageState
    {
        /// <summary>Shot off or blown up, the block is gone.</summary>
        Destroyed,
        /// <summary>Broke off together with a part of the ship.</summary>
        Detached,
        /// <summary>Still there, but too damaged to work.</summary>
        Broken,
        /// <summary>Damaged, but working.</summary>
        Damaged
    }

    public class DamageRow
    {
        public string Name;
        public DamageState State;
        /// <summary>Remaining integrity of the worst block, 0 to 100.</summary>
        public int Percent;
        public int Count;
    }

    /// <summary>Collects damaged blocks and turns them into a short list. Knows nothing about the game.</summary>
    public class DamageReport
    {
        private readonly Dictionary<Tuple<string, DamageState>, DamageRow> _rows =
            new Dictionary<Tuple<string, DamageState>, DamageRow>();

        private readonly Dictionary<string, int> _materials = new Dictionary<string, int>();
        private readonly int[] _blocks = new int[4];
        private readonly int[] _armor = new int[4];

        public bool IsEmpty => _blocks.Sum() + _armor.Sum() == 0;

        /// <summary>Number of blocks without armor.</summary>
        public int Count(DamageState state) => _blocks[(int)state];

        public int ArmorLost => _armor[(int)DamageState.Destroyed] + _armor[(int)DamageState.Detached];

        public int ArmorDamaged => _armor[(int)DamageState.Broken] + _armor[(int)DamageState.Damaged];

        /// <param name="integrity">Remaining share from 0 to 1.</param>
        public void Add(string name, DamageState state, float integrity, bool armor)
        {
            if (armor)
            {
                _armor[(int)state]++;
                return;
            }

            _blocks[(int)state]++;
            int percent = ToPercent(integrity);
            var key = Tuple.Create(name, state);
            if (_rows.TryGetValue(key, out DamageRow row))
            {
                row.Count++;
                row.Percent = Math.Min(row.Percent, percent);
            }
            else
                _rows.Add(key, new DamageRow { Name = name, State = state, Percent = percent, Count = 1 });
        }

        /// <summary>The most urgent rows first.</summary>
        public List<DamageRow> GetRows()
        {
            return _rows.Values
                .OrderBy(row => row.State)
                .ThenBy(row => row.Percent)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public void AddMaterial(string name, int count)
        {
            if (count <= 0)
                return;
            _materials.TryGetValue(name, out int before);
            _materials[name] = before + count;
        }

        /// <summary>The components for the repair, the biggest amount first.</summary>
        public List<KeyValuePair<string, int>> GetMaterials()
        {
            return _materials
                .OrderByDescending(material => material.Value)
                .ThenBy(material => material.Key, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>A damaged block never shows 100 %, and a block that exists never shows 0 %.</summary>
        public static int ToPercent(float integrity)
        {
            if (float.IsNaN(integrity))
                return 1;
            return Math.Max(1, Math.Min(99, (int)(integrity * 100f)));
        }
    }
}
