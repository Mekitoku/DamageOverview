using System;
using System.Collections.Generic;
using System.IO;
using Sandbox.Game.Entities;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.FileSystem;
using VRage.Input;
using VRage.Plugins;
using VRage.Utils;

namespace DamageOverview
{
    /// <summary>
    /// Shows damaged and destroyed blocks of the own ship in a list on the right side of the HUD.
    /// It only reads values and draws, it never changes blocks.
    /// </summary>
    public class Plugin : IPlugin
    {
        // Someone who repairs a ship with another ship changes between them.
        private const int MaxShips = 3;

        // Big ships are read less often: one more tick for this many blocks.
        private const int MinInterval = 60, MaxInterval = 300, BlocksPerTick = 200;

        // On foot the list stays visible near the ship, for repairs.
        private const double MaxDistance = 200;

        private Settings _settings;
        private MyKeys _key;
        private bool _disabled;
        private bool _hidden;

        private MySession _session;
        private MyGuiScreenHudSpace _hud;
        private DamagePanel _panel;

        // The last used ship comes first.
        private readonly List<ShipTracker> _ships = new List<ShipTracker>();
        private int _countdown;

        public void Init(object gameInstance)
        {
            try
            {
                _settings = Settings.Load(Path.Combine(MyFileSystem.UserDataPath, "DamageOverview.cfg"));
                if (!Enum.TryParse(_settings.ToggleKey, true, out _key) || _key == MyKeys.None)
                {
                    Log("Unknown key " + _settings.ToggleKey + ", using " + Settings.DefaultKey);
                    _key = MyKeys.ScrollLock;
                }
                Log("Loaded, key: " + _key);
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        public void Update()
        {
            if (_disabled)
                return;

            try
            {
                if (!ReferenceEquals(MySession.Static, _session))
                {
                    Clear();
                    _session = MySession.Static;
                }

                MyGuiScreenHudSpace hud = MyGuiScreenHudSpace.Static;
                if (_session == null || hud == null)
                    return;

                AttachPanel(hud);
                foreach (ShipTracker ship in _ships)
                    ship.Tick();
                SelectShip();
                HandleKeys();

                if (--_countdown <= 0)
                    Refresh();
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        public void Dispose()
        {
            Clear();
        }

        /// <summary>The game removes all controls when it creates the HUD again, for example with a new resolution.</summary>
        private void AttachPanel(MyGuiScreenHudSpace hud)
        {
            if (ReferenceEquals(hud, _hud) && hud.Elements.Contains(_panel))
                return;

            _hud = hud;
            _panel = new DamagePanel(hud, _settings.MaxRows, Disable);
            hud.Elements.Add(_panel);
            _countdown = 0;
        }

        private void SelectShip()
        {
            // Turrets and cameras are no ship controllers, they keep the current ship.
            if (!(_session.ControlledEntity is MyShipController controller) || controller.CubeGrid == null)
                return;
            if (_ships.Count > 0 && _ships[0].Controller == controller)
                return;

            int index = _ships.FindIndex(ship => ship.Contains(controller.CubeGrid));
            ShipTracker selected;
            if (index >= 0)
            {
                selected = _ships[index];
                _ships.RemoveAt(index);
                selected.SetController(controller);
            }
            else
                selected = new ShipTracker(controller, Disable);

            _ships.Insert(0, selected);
            if (_ships.Count > MaxShips)
            {
                _ships[MaxShips].Dispose();
                _ships.RemoveAt(MaxShips);
            }
            _countdown = 0;
        }

        private void HandleKeys()
        {
            if (!MyInput.Static.IsNewKeyPressed(_key) || !(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay))
                return;

            if (MyInput.Static.IsAnyShiftKeyPressed())
            {
                if (_ships.Count > 0)
                    _ships[0].ClearLost();
                Notify(Texts.Cleared);
            }
            else
            {
                _hidden = !_hidden;
                Notify(_hidden ? Texts.Disabled : Texts.Enabled);
            }
            _countdown = 0;
        }

        private void Refresh()
        {
            for (int i = _ships.Count - 1; i >= 0; i--)
            {
                if (_ships[i].IsClosed)
                {
                    _ships[i].Dispose();
                    _ships.RemoveAt(i);
                }
            }

            bool visible = _ships.Count > 0 && !_hidden && IsNear(_ships[0]);

            // The other ships are updated as well, so that they notice parts that broke off.
            int blocks = 0;
            DamageReport shown = null;
            for (int i = 0; i < _ships.Count; i++)
            {
                DamageReport report = _ships[i].CreateReport(_session.LocalCharacter,
                    i == 0 && visible && _settings.ShowMaterials);
                blocks += _ships[i].BlockCount;
                if (i == 0)
                    shown = report;
            }
            _countdown = Math.Min(MaxInterval, MinInterval + blocks / BlocksPerTick);

            _panel.SetReport(visible ? _ships[0].Name : null, visible ? shown : null);
        }

        private bool IsNear(ShipTracker ship)
        {
            if (_session.ControlledEntity is MyShipController)
                return true;

            var character = _session.LocalCharacter;
            return character == null || ship.GetDistance(character.PositionComp.GetPosition()) <= MaxDistance;
        }

        private void Clear()
        {
            foreach (ShipTracker ship in _ships)
                ship.Dispose();
            _ships.Clear();
            _panel?.SetReport(null, null);
            _countdown = 0;
        }

        /// <summary>Turns the plugin off instead of crashing the game, for example after a game update.</summary>
        private void Disable(Exception e)
        {
            _disabled = true;
            Log("Disabled because of an error: " + e);
            try
            {
                Clear();
            }
            catch (Exception second)
            {
                Log("Error while turning off: " + second);
            }
        }

        private static void Notify(string text)
        {
            MyAPIGateway.Utilities?.ShowNotification(text, 2000);
        }

        private static void Log(string text)
        {
            MyLog.Default?.WriteLineAndConsole("[DamageOverview] " + text);
        }
    }
}
