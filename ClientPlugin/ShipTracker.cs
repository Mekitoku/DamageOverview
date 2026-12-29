using System;
using System.Collections.Generic;
using System.Diagnostics;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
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
            public MyCubeBlockDefinition Definition;
            public string Name;
            public bool Armor;
            public DamageState State;
            public int Tick;
        }

        private readonly HashSet<MyCubeGrid> _grids = new HashSet<MyCubeGrid>();
        private readonly HashSet<MyCubeGrid> _found = new HashSet<MyCubeGrid>();
        private readonly List<MyCubeGrid> _left = new List<MyCubeGrid>();
        private readonly Dictionary<MySlimBlock, LostBlock> _lost = new Dictionary<MySlimBlock, LostBlock>();
        private readonly List<MySlimBlock> _restored = new List<MySlimBlock>();
        private readonly Dictionary<(MyCubeGrid, Vector3I, MyDefinitionId), LostBlock> _places =
            new Dictionary<(MyCubeGrid, Vector3I, MyDefinitionId), LostBlock>();

        // Components for the repair by subtype, and the blocks that are already part of it.
        private readonly Dictionary<string, int> _missing = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _available = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _missingInBlock = new Dictionary<string, int>();
        private readonly HashSet<MySlimBlock> _rebuilding = new HashSet<MySlimBlock>();

        private int _tick;
        private int _lastDestruction = -CombatTicks - 1;

        // All blocks that are removed in one go have the same reason, so it is only searched once.
        private int _reasonTick = -1;
        private MyCubeGrid _reasonGrid;
        private bool _reasonDismounted;
        private bool _reasonIsDamage;

        private readonly Action<Exception> _onError;

        public ShipTracker(MyShipController controller, Action<Exception> onError)
        {
            _onError = onError;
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

        /// <param name="character">Its inventory counts as available, can be null.</param>
        /// <param name="materials">Adds the components for the repair, which takes longer.</param>
        public DamageReport CreateReport(MyCharacter character, bool materials)
        {
            UpdateGrids();
            UpdateLost();

            var report = new DamageReport();
            _missing.Clear();
            _rebuilding.Clear();
            foreach (LostBlock lost in _lost.Values)
            {
                report.Add(lost.Name, lost.State, 0f, lost.Armor);
                if (materials)
                    AddMissing(lost);
            }

            foreach (MyCubeGrid grid in _grids)
            {
                foreach (MySlimBlock block in grid.GetBlocks())
                {
                    // Unfinished blocks have less integrity too, but no damage.
                    float max = block.MaxIntegrity;
                    if (max <= 0f || block.CurrentDamage <= max * 0.001f)
                        continue;

                    report.Add(GetName(block), block.IsFunctional ? DamageState.Damaged : DamageState.Broken,
                        block.Integrity / max, IsArmor(block));
                    if (materials && !_rebuilding.Contains(block))
                        AddMissing(block);
                }
            }

            if (!materials)
                return report;

            UpdateAvailable(character);
            foreach (KeyValuePair<string, int> pair in _missing)
            {
                _available.TryGetValue(pair.Key, out int available);
                report.AddMaterial(GetComponentName(pair.Key), pair.Value, available);
            }
            return report;
        }

        /// <summary>
        /// Counts the components of the player and the ship. A server sends changes of the ship's
        /// inventories to all players who have the ship loaded, so they arrive with a short delay.
        /// </summary>
        private void UpdateAvailable(MyCharacter character)
        {
            _available.Clear();
            if (_missing.Count == 0)
                return;

            if (!IsGone(character))
                AddAvailable(character);
            foreach (MyCubeGrid grid in _grids)
            {
                if (IsGone(grid))
                    continue;

                // Components in containers of other players can not be used for the repair.
                foreach (MyCubeBlock block in grid.Inventories)
                {
                    if (!(block is MyTerminalBlock terminal) || terminal.HasLocalPlayerAccess())
                        AddAvailable(block);
                }
            }
        }

        private void AddAvailable(VRage.Game.Entity.MyEntity owner)
        {
            for (int i = 0; i < owner.InventoryCount; i++)
            {
                MyInventory inventory = owner.GetInventory(i) as MyInventory;
                if (inventory == null)
                    continue;

                foreach (var item in inventory.GetItems())
                {
                    if (!(item.Content is MyObjectBuilder_Component component))
                        continue;

                    string subtype = component.SubtypeName;
                    if (!_missing.ContainsKey(subtype))
                        continue;
                    _available.TryGetValue(subtype, out int before);
                    _available[subtype] = before + item.Amount.ToIntSafe();
                }
            }
        }

        /// <summary>A lost block needs all components, or the rest if someone started to build it again.</summary>
        private void AddMissing(LostBlock lost)
        {
            MySlimBlock replacement = IsGone(lost.Grid) ? null : lost.Grid.GetCubeBlock(lost.Position);
            if (replacement != null && replacement != lost.Block &&
                replacement.BlockDefinition.Id == lost.Definition.Id)
            {
                if (_rebuilding.Add(replacement))
                    AddMissing(replacement);
                return;
            }

            foreach (MyCubeBlockDefinition.Component component in lost.Definition.Components)
                AddMissing(component.Definition.Id.SubtypeName, component.Count);
        }

        private void AddMissing(MySlimBlock block)
        {
            // The game subtracts what is already in the block from the whole dictionary,
            // so every block needs its own.
            _missingInBlock.Clear();
            block.GetMissingComponents(_missingInBlock);
            foreach (KeyValuePair<string, int> pair in _missingInBlock)
                AddMissing(pair.Key, pair.Value);
        }

        private void AddMissing(string subtype, int count)
        {
            _missing.TryGetValue(subtype, out int before);
            _missing[subtype] = before + count;
        }

        private static string GetComponentName(string subtype)
        {
            var id = new MyDefinitionId(typeof(MyObjectBuilder_Component), subtype);
            return MyDefinitionManager.Static.TryGetComponentDefinition(id, out MyComponentDefinition definition)
                ? definition.DisplayNameText
                : subtype;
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

        /// <summary>Removes the blocks that were built again or came back with their part of the ship, and duplicates.</summary>
        private void UpdateLost()
        {
            _restored.Clear();
            _places.Clear();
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

                // A block that was destroyed again during its repair is only missing once.
                var place = (lost.Grid, lost.Position, lost.Definition.Id);
                if (!_places.TryGetValue(place, out LostBlock other))
                    _places.Add(place, lost);
                else if (other.Tick > lost.Tick)
                    _restored.Add(lost.Block);
                else
                {
                    _restored.Add(other.Block);
                    _places[place] = lost;
                }

                if (IsGone(lost.Grid))
                    continue;

                MySlimBlock replacement = lost.Grid.GetCubeBlock(lost.Position);
                if (replacement != null && replacement != lost.Block && replacement.IsFunctional &&
                    replacement.BlockDefinition.Id == lost.Definition.Id && _grids.Contains(lost.Grid))
                    _restored.Add(pair.Key);
            }
            foreach (MySlimBlock block in _restored)
                _lost.Remove(block);
            _places.Clear();
        }

        // The game calls the two handlers while it removes or merges blocks. An error in there would crash it.
        private void OnBlockRemoved(MySlimBlock block)
        {
            try
            {
                HandleBlockRemoved(block);
            }
            catch (Exception e)
            {
                _onError(e);
            }
        }

        private void OnGridMerge(MyCubeGrid remaining, MyCubeGrid merged)
        {
            try
            {
                HandleGridMerge(merged);
            }
            catch (Exception e)
            {
                _onError(e);
            }
        }

        private void HandleBlockRemoved(MySlimBlock block)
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
            for (int i = 0; i < trace.FrameCount && i < 17; i++)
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

        private void HandleGridMerge(MyCubeGrid merged)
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
                Definition = block.BlockDefinition,
                Name = GetName(block),
                Armor = IsArmor(block),
                State = state,
                Tick = _tick
            };
        }

        private bool WasRecentlyHit() => _tick - _lastDestruction <= CombatTicks;

        /// <summary>Unfinished armor has a FatBlock for its construction model, so that alone is not enough.</summary>
        private static bool IsArmor(MySlimBlock block)
        {
            return block.FatBlock == null || block.BlockDefinition.BlockTopology == MyBlockTopology.Cube;
        }

        /// <summary>Names given by a player are only shown where the terminal of the game would show them too.</summary>
        private static string GetName(MySlimBlock block)
        {
            string name = block.FatBlock is MyTerminalBlock terminal && terminal.HasLocalPlayerAccess()
                ? terminal.CustomName?.ToString()
                : null;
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
