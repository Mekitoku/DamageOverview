using System;
using System.Collections.Generic;
using System.Diagnostics;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using VRage.Game;
using VRageMath;

namespace DamageOverview
{
    /// <summary>
    /// Remembers which blocks a ship lost and lists its damaged blocks. A ship is the grid of the
    /// cockpit with its rotors, pistons and hinges, but nothing that is docked with a connector.
    /// </summary>
    public class ShipTracker : IDisposable
    {
        // A part that leaves the ship only counts as lost shortly after a block was destroyed.
        // Otherwise it was separated on purpose, for example with a merge block or a grinder.
        private const int CombatTicks = 180;

        private class LostBlock
        {
            public MySlimBlock Block;
            public MyCubeGrid Grid;
            public Vector3I Position;
            public MyDefinitionId Definition;
            public string Name;
            public bool Armor;
            public DamageState State;
        }

        private readonly HashSet<MyCubeGrid> _grids = new HashSet<MyCubeGrid>();
        private readonly HashSet<MyCubeGrid> _found = new HashSet<MyCubeGrid>();
        private readonly List<MyCubeGrid> _left = new List<MyCubeGrid>();
        private readonly Dictionary<MySlimBlock, LostBlock> _lost = new Dictionary<MySlimBlock, LostBlock>();
        private readonly List<MySlimBlock> _restored = new List<MySlimBlock>();

        private int _tick;
        private int _lastDestruction = -CombatTicks - 1;

        // All blocks that are removed in one go have the same reason, so it is only searched once.
        private int _reasonTick = -1;
        private MyCubeGrid _reasonGrid;
        private bool _reasonDismounted;
        private bool _reasonIsDamage;

        public ShipTracker(MyShipController controller)
        {
            Controller = controller;
            Anchor = controller.CubeGrid;
            UpdateGrids();
        }

        public MyShipController Controller { get; private set; }

        /// <summary>The grid with the cockpit.</summary>
        public MyCubeGrid Anchor { get; private set; }

        public string Name => Anchor.DisplayName;

        public bool IsClosed => IsGone(Anchor) && (IsGone(Controller) || IsGone(Controller.CubeGrid));

        public int BlockCount
        {
            get
            {
                int count = 0;
                foreach (MyCubeGrid grid in _grids)
                    count += grid.BlocksCount;
                return count;
            }
        }

        public bool Contains(MyCubeGrid grid) => _grids.Contains(grid);

        /// <summary>The player took a seat on this ship.</summary>
        public void SetController(MyShipController controller)
        {
            Controller = controller;
            Anchor = controller.CubeGrid;
        }

        public double GetDistance(Vector3D position)
        {
            double distance = double.MaxValue;
            foreach (MyCubeGrid grid in _grids)
            {
                if (!IsGone(grid))
                    distance = Math.Min(distance, grid.PositionComp.WorldAABB.Distance(position));
            }
            return distance;
        }

        public void Tick()
        {
            _tick++;
        }

        public void ClearLost()
        {
            _lost.Clear();
        }

        public DamageReport CreateReport()
        {
            UpdateGrids();
            UpdateLost();

            var report = new DamageReport();
            foreach (LostBlock lost in _lost.Values)
                report.Add(lost.Name, lost.State, 0f, lost.Armor);

            foreach (MyCubeGrid grid in _grids)
            {
                foreach (MySlimBlock block in grid.GetBlocks())
                {
                    // Unfinished blocks have less integrity too, but no damage.
                    float max = block.MaxIntegrity;
                    if (max <= 0f || block.CurrentDamage <= max * 0.001f)
                        continue;

                    report.Add(GetName(block), block.IsFunctional ? DamageState.Damaged : DamageState.Broken,
                        block.Integrity / max, block.FatBlock == null);
                }
            }
            return report;
        }

        public void Dispose()
        {
            foreach (MyCubeGrid grid in _grids)
                Unsubscribe(grid);
            _grids.Clear();
            _lost.Clear();
        }

        private void UpdateGrids()
        {
            // When the ship breaks apart or gets merged, the cockpit can end up on another grid.
            // Positions stay the same when a ship breaks apart.
            MyCubeGrid moved = IsGone(Controller) ? null : Controller.CubeGrid;
            MyCubeGrid previous = Anchor;
            if (moved != null && moved != Anchor && !IsGone(moved))
            {
                foreach (LostBlock lost in _lost.Values)
                {
                    if (lost.Grid == Anchor)
                        lost.Grid = moved;
                }
                Anchor = moved;
            }

            if (IsGone(Anchor))
                return;

            _found.Clear();
            var group = MyCubeGridGroups.Static.Mechanical.GetGroup(Anchor);
            if (group != null)
            {
                foreach (var node in group.Nodes)
                {
                    if (!IsGone(node.NodeData))
                        _found.Add(node.NodeData);
                }
            }
            _found.Add(Anchor);

            _left.Clear();
            foreach (MyCubeGrid grid in _grids)
            {
                if (!_found.Contains(grid))
                    _left.Add(grid);
            }
            foreach (MyCubeGrid grid in _left)
            {
                _grids.Remove(grid);
                Unsubscribe(grid);

                // For example the turret on a rotor that was shot.
                if (!IsGone(grid) && WasRecentlyHit())
                {
                    MyCubeGrid target = grid == previous ? Anchor : grid;
                    foreach (MySlimBlock block in grid.GetBlocks())
                        AddLost(block, target, DamageState.Detached);
                }
            }

            foreach (MyCubeGrid grid in _found)
            {
                if (_grids.Add(grid))
                    Subscribe(grid);
            }
        }

        /// <summary>Removes the blocks that were built again or came back with their part of the ship.</summary>
        private void UpdateLost()
        {
            _restored.Clear();
            foreach (KeyValuePair<MySlimBlock, LostBlock> pair in _lost)
            {
                LostBlock lost = pair.Value;
                MyCubeGrid current = lost.Block.CubeGrid;
                if (current != null && _grids.Contains(current) &&
                    current.GetCubeBlock(lost.Block.Position) == lost.Block)
                {
                    _restored.Add(pair.Key);
                    continue;
                }

                if (IsGone(lost.Grid))
                    continue;

                MySlimBlock replacement = lost.Grid.GetCubeBlock(lost.Position);
                if (replacement != null && replacement != lost.Block && replacement.IsFunctional &&
                    replacement.BlockDefinition.Id == lost.Definition && _grids.Contains(lost.Grid))
                    _restored.Add(pair.Key);
            }
            foreach (MySlimBlock block in _restored)
                _lost.Remove(block);
        }

        private void OnBlockRemoved(MySlimBlock block)
        {
            // The event comes from the grid that loses the block, the block still belongs to it.
            MyCubeGrid grid = block.CubeGrid;
            if (grid == null || IsGone(grid))
                return;

            if (block.IsMovedBySplit)
            {
                if (WasRecentlyHit())
                    AddLost(block, grid, DamageState.Detached);
            }
            else if (IsRemovedByDamage(grid, block.IsDestroyed))
            {
                _lastDestruction = _tick;
                AddLost(block, grid, DamageState.Destroyed);
            }
        }

        /// <summary>
        /// Blocks that are ground down and blocks that are destroyed look the same on a client of a
        /// server: both have no integrity left. Only the calling function of the game tells them apart.
        /// </summary>
        private bool IsRemovedByDamage(MyCubeGrid grid, bool dismounted)
        {
            if (_reasonTick == _tick && _reasonGrid == grid && _reasonDismounted == dismounted)
                return _reasonIsDamage;

            _reasonTick = _tick;
            _reasonGrid = grid;
            _reasonDismounted = dismounted;
            _reasonIsDamage = false;

            var trace = new StackTrace(2, false);
            for (int i = 0; i < trace.FrameCount && i < 16; i++)
            {
                string method = trace.GetFrame(i).GetMethod()?.Name;
                if (method == null)
                    continue;

                // RemoveSplit deletes small rests that broke off. Names can have a suffix from patches.
                if (method.Contains("RemoveDestroyedBlock") || method.Contains("BlocksDestroyed") ||
                    (method.Contains("RemoveSplit") && WasRecentlyHit()))
                {
                    _reasonIsDamage = true;
                    break;
                }
            }
            return _reasonIsDamage;
        }

        private void OnGridMerge(MyCubeGrid remaining, MyCubeGrid merged)
        {
            // The merged blocks get new positions, so it would never be noticed that they are repaired.
            _restored.Clear();
            foreach (LostBlock lost in _lost.Values)
            {
                if (lost.Grid == merged)
                    _restored.Add(lost.Block);
            }
            foreach (MySlimBlock block in _restored)
                _lost.Remove(block);
        }

        private void AddLost(MySlimBlock block, MyCubeGrid grid, DamageState state)
        {
            _lost[block] = new LostBlock
            {
                Block = block,
                Grid = grid,
                Position = block.Position,
                Definition = block.BlockDefinition.Id,
                Name = GetName(block),
                Armor = block.FatBlock == null,
                State = state
            };
        }

        private bool WasRecentlyHit() => _tick - _lastDestruction <= CombatTicks;

        private static string GetName(MySlimBlock block)
        {
            string name = (block.FatBlock as MyTerminalBlock)?.CustomName?.ToString();
            return string.IsNullOrWhiteSpace(name) ? block.BlockDefinition.DisplayNameText : name.Trim();
        }

        private static bool IsGone(VRage.Game.Entity.MyEntity entity)
        {
            return entity == null || entity.Closed || entity.MarkedForClose;
        }

        private void Subscribe(MyCubeGrid grid)
        {
            grid.OnBlockRemoved += OnBlockRemoved;
            grid.OnGridMerge += OnGridMerge;
        }

        private void Unsubscribe(MyCubeGrid grid)
        {
            grid.OnBlockRemoved -= OnBlockRemoved;
            grid.OnGridMerge -= OnGridMerge;
        }
    }
}
