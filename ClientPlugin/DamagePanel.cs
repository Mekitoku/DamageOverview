using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.Game.Gui;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace DamageOverview
{
    /// <summary>Draws the list on the right side of the HUD.</summary>
    public class DamagePanel : MyGuiControlBase
    {
        private const string Font = "White";
        private const float TextScale = 0.62f;
        private const float LineHeight = 0.0205f;
        private const float Padding = 0.008f;
        private const float PanelWidth = 0.27f;
        private const float Gap = 0.006f;

        // Shares of the screen. The ship info of the game starts below the lower end.
        private const float Right = 0.99f, Top = 0.06f, Bottom = 0.64f;

        private static readonly Color Background = new Color(20, 30, 38);
        private static readonly Color Title = new Color(150, 205, 230);
        private static readonly Color Text = new Color(220, 230, 235);
        private static readonly Color Dim = new Color(150, 165, 175);
        private static readonly Color Red = new Color(255, 85, 75);
        private static readonly Color Orange = new Color(255, 160, 60);
        private static readonly Color Green = new Color(120, 215, 120);
        private static readonly Color Yellow = new Color(240, 215, 95);

        private readonly MyGuiScreenHudSpace _hud;
        private readonly Action<Exception> _onError;
        private readonly int _maxRows;
        private readonly bool _showMaterials;

        private DamageReport _report;
        private List<DamageRow> _rows;
        private List<MaterialRow> _materials;
        private string _title;

        public DamagePanel(MyGuiScreenHudSpace hud, int maxRows, bool showMaterials, Action<Exception> onError)
            : base(size: Vector2.Zero, isActiveControl: false)
        {
            _hud = hud;
            _maxRows = maxRows;
            _showMaterials = showMaterials;
            _onError = onError;
        }

        /// <summary>Without a report nothing is drawn.</summary>
        public void SetReport(string ship, DamageReport report)
        {
            _report = report == null || report.IsEmpty ? null : report;
            _rows = _report?.GetRows();
            _materials = _showMaterials ? _report?.GetMaterials() : null;
            _title = Texts.Title + (string.IsNullOrEmpty(ship) ? "" : ": " + ship);
        }

        public override bool CheckMouseOver(bool use_IsMouseOverAll = true)
        {
            return false;
        }

        public override void Draw(float transitionAlpha, float backgroundTransitionAlpha)
        {
            if (_report == null || MyHud.IsHudMinimal || MyHud.MinimalHud || MyHud.CutsceneHud)
                return;

            try
            {
                DrawPanel(transitionAlpha);
            }
            catch (Exception e)
            {
                _report = null;
                _onError(e);
            }
        }

        private void DrawPanel(float alpha)
        {
            var hudTopRight = new Vector2(Right, Top);
            Vector2 topRight = MyGuiScreenHudBase.ConvertHudToNormalizedGuiPosition(ref hudTopRight);
            float available = GetBottom(topRight.X) - topRight.Y;

            bool armor = _report.ArmorLost + _report.ArmorDamaged > 0;
            int fixedLines = 2 + (armor ? 1 : 0);
            int space = Math.Min(_maxRows, (int)((available - 2 * Padding) / LineHeight) - fixedLines);
            int shown = _rows.Count <= space ? _rows.Count : Math.Max(0, space - 1);
            int hidden = _rows.Count - shown;
            int lines = fixedLines + shown + (hidden > 0 ? 1 : 0);

            Vector2 left = DrawBackground(topRight, lines, alpha);
            DrawLine(ref left, _title, Title, null, Title, alpha);
            DrawLine(ref left, Texts.Summary(_report), Dim, null, Dim, alpha);

            for (int i = 0; i < shown; i++)
            {
                DamageRow row = _rows[i];
                string name = row.Count > 1 ? row.Count + "x " + row.Name : row.Name;
                DrawLine(ref left, name, Text, Texts.State(row), GetColor(row.State), alpha);
            }

            if (hidden > 0)
                DrawLine(ref left, Texts.More(hidden), Dim, null, Dim, alpha);
            if (armor)
                DrawLine(ref left, Texts.Armor(_report), Dim, null, Dim, alpha);

            if (_materials != null && _materials.Count > 0)
                DrawMaterials(topRight, GetHeight(lines) + Gap, alpha);
        }

        /// <summary>Below the damage, or beside it if there is not enough space for all lines.</summary>
        private void DrawMaterials(Vector2 topRight, float offset, float alpha)
        {
            int needed = _materials.Count + 1;
            var position = new Vector2(topRight.X, topRight.Y + offset);
            float available = GetBottom(position.X) - position.Y;
            if (GetHeight(needed) > available)
            {
                position = new Vector2(topRight.X - PanelWidth - Gap, topRight.Y);
                available = GetBottom(position.X) - position.Y;
            }

            int space = Math.Max(2, (int)((available - 2 * Padding) / LineHeight));
            int shown = needed <= space ? _materials.Count : space - 2;
            int hidden = _materials.Count - shown;

            Vector2 left = DrawBackground(position, 1 + shown + (hidden > 0 ? 1 : 0), alpha);
            DrawLine(ref left, Texts.Materials, Title, null, Title, alpha);
            for (int i = 0; i < shown; i++)
            {
                MaterialRow row = _materials[i];
                DrawLine(ref left, row.Name, Text, row.Available.ToString("N0") + " / " + row.Needed.ToString("N0"),
                    row.Missing > 0 ? Orange : Green, alpha);
            }
            if (hidden > 0)
                DrawLine(ref left, Texts.More(hidden), Dim, null, Dim, alpha);
        }

        private static float GetHeight(int lines) => lines * LineHeight + 2 * Padding;

        /// <summary>Returns the position of the first line.</summary>
        private static Vector2 DrawBackground(Vector2 topRight, int lines, float alpha)
        {
            float opacity = MathHelper.Clamp(MySandboxGame.Config.HUDBkOpacity, 0.3f, 0.9f);
            MyGuiManager.DrawSpriteBatch(MyGuiConstants.BLANK_TEXTURE, topRight,
                new Vector2(PanelWidth, GetHeight(lines)), Background * (opacity * alpha),
                MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);
            return new Vector2(topRight.X - PanelWidth + Padding, topRight.Y + Padding);
        }

        /// <summary>The game shows help and the block in hand or in view on the same side, the lists end above it.</summary>
        private float GetBottom(float right)
        {
            var hudBottom = new Vector2(Right, Bottom);
            float bottom = MyGuiScreenHudBase.ConvertHudToNormalizedGuiPosition(ref hudBottom).Y;
            foreach (MyGuiControlBase control in _hud.Controls)
            {
                if (!control.Visible || !(control is MyGuiControlContextHelp || control is MyGuiControlBlockInfo))
                    continue;

                Vector2 topLeft = control.GetPositionAbsoluteTopLeft();
                if (topLeft.X < right)
                    bottom = Math.Min(bottom, topLeft.Y - Padding);
            }
            return bottom;
        }

        private static void DrawLine(ref Vector2 position, string text, Color color, string state, Color stateColor, float alpha)
        {
            float width = PanelWidth - 2 * Padding;
            if (state != null)
            {
                MyGuiManager.DrawString(Font, state, position + new Vector2(width, 0f), TextScale, stateColor * alpha,
                    MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);
                width -= MyGuiManager.MeasureString(Font, state, TextScale).X + Padding;
            }

            MyGuiManager.DrawString(Font, Shorten(text, width), position, TextScale, color * alpha);
            position.Y += LineHeight;
        }

        private static string Shorten(string text, float width)
        {
            float needed = MyGuiManager.MeasureString(Font, text, TextScale).X;
            if (needed <= width)
                return text;

            int length = Math.Max(1, (int)(text.Length * width / needed) - 2);
            return text.Substring(0, Math.Min(length, text.Length)).TrimEnd() + "...";
        }

        private static Color GetColor(DamageState state)
        {
            switch (state)
            {
                case DamageState.Destroyed:
                case DamageState.Detached:
                    return Red;
                case DamageState.Broken:
                    return Orange;
                default:
                    return Yellow;
            }
        }
    }
}
