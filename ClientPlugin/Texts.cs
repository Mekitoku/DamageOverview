using System.Collections.Generic;
using Sandbox;
using VRage;

namespace DamageOverview
{
    /// <summary>German if the game is set to German, otherwise English.</summary>
    public static class Texts
    {
        private static bool German => MySandboxGame.Config?.Language == MyLanguagesEnum.German;

        public static string Title => German ? "Schäden" : "Damage";

        public static string Enabled => German ? "Schadensübersicht an" : "Damage overview on";

        public static string Disabled => German ? "Schadensübersicht aus" : "Damage overview off";

        public static string Cleared => German ? "Liste der zerstörten Blöcke geleert" : "List of destroyed blocks cleared";

        public static string Materials => German ? "Material (vorhanden / nötig)" : "Components (available / needed)";

        public static string More(int count) => German ? $"+ {count} weitere" : $"+ {count} more";

        public static string State(DamageRow row)
        {
            switch (row.State)
            {
                case DamageState.Destroyed:
                    return German ? "zerstört" : "destroyed";
                case DamageState.Detached:
                    return German ? "abgerissen" : "torn off";
                case DamageState.Broken:
                    return (German ? "defekt " : "broken ") + row.Percent + " %";
                default:
                    return row.Percent + " %";
            }
        }

        public static string Summary(DamageReport report)
        {
            return Join(
                report.Count(DamageState.Destroyed) + report.Count(DamageState.Detached), German ? "verloren" : "lost",
                report.Count(DamageState.Broken), German ? "defekt" : "broken",
                report.Count(DamageState.Damaged), German ? "beschädigt" : "damaged",
                German ? "Nur Panzerung betroffen" : "Only armor affected");
        }

        public static string Armor(DamageReport report)
        {
            return (German ? "Panzerung: " : "Armor: ") + Join(
                report.ArmorLost, German ? "verloren" : "lost",
                0, null,
                report.ArmorDamaged, German ? "beschädigt" : "damaged", "");
        }

        private static string Join(int first, string firstText, int second, string secondText, int third, string thirdText, string none)
        {
            var parts = new List<string>();
            if (first > 0)
                parts.Add(first + " " + firstText);
            if (second > 0)
                parts.Add(second + " " + secondText);
            if (third > 0)
                parts.Add(third + " " + thirdText);
            return parts.Count == 0 ? none : string.Join(", ", parts);
        }
    }
}
