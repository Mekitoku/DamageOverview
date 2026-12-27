using System;
using System.Collections.Generic;
using DamageOverview;

internal static class Program
{
    private static int _failed;

    private static int Main()
    {
        var report = new DamageReport();
        Check("empty", report.IsEmpty && report.GetRows().Count == 0);

        report.Add("Reactor", DamageState.Damaged, 0.8f, false);
        report.Add("Gyro", DamageState.Damaged, 0.5f, false);
        report.Add("Gyro", DamageState.Damaged, 0.3f, false);
        report.Add("Thruster", DamageState.Broken, 0.2f, false);
        report.Add("Gyro", DamageState.Destroyed, 0f, false);
        report.Add("Turret", DamageState.Detached, 0f, false);
        report.Add("Armor", DamageState.Destroyed, 0f, true);
        report.Add("Armor", DamageState.Damaged, 0.4f, true);

        List<DamageRow> rows = report.GetRows();
        Check("armor has no rows", rows.Count == 5);
        Check("order of states", rows[0].State == DamageState.Destroyed && rows[1].State == DamageState.Detached &&
                                 rows[2].State == DamageState.Broken && rows[3].State == DamageState.Damaged);
        Check("same name and state in one row", rows[3].Name == "Gyro" && rows[3].Count == 2 && rows[3].Percent == 30);
        Check("less damage last", rows[4].Name == "Reactor" && rows[4].Percent == 80);
        Check("counts", report.Count(DamageState.Damaged) == 3 && report.ArmorLost == 1 && report.ArmorDamaged == 1);

        report.AddMaterial("Steel Plate", 100, 200);
        report.AddMaterial("Computer", 30, 10);
        report.AddMaterial("Display", 5, 0);
        report.AddMaterial("Computer", 15, 5);
        report.AddMaterial("Motor", 0, 7);
        List<MaterialRow> materials = report.GetMaterials();
        Check("materials", materials.Count == 3 && materials[0].Name == "Computer" && materials[0].Needed == 45 &&
                           materials[0].Available == 15 && materials[0].Missing == 30);
        Check("covered materials last", materials[1].Name == "Display" && materials[2].Name == "Steel Plate" &&
                                        materials[2].Missing == 0);

        var armor = new DamageReport();
        armor.Add("Armor", DamageState.Damaged, 0.4f, true);
        Check("armor only is not empty", !armor.IsEmpty);

        Check("percent", DamageReport.ToPercent(0.9999f) == 99 && DamageReport.ToPercent(0.0001f) == 1 &&
                         DamageReport.ToPercent(float.NaN) == 1 && DamageReport.ToPercent(0.5f) == 50);

        Settings settings = Settings.Parse(new[] { "# ToggleKey=A", " togglekey = F8 ", "MaxRows=100", "nonsense" });
        Check("settings", settings.ToggleKey == "F8" && settings.MaxRows == 30);
        settings = Settings.Parse(new[] { "ToggleKey=", "MaxRows=x" });
        Check("settings fallback", settings.ToggleKey == Settings.DefaultKey && settings.MaxRows == Settings.DefaultMaxRows);
        Check("settings materials", settings.ShowMaterials && !Settings.Parse(new[] { "ShowMaterials=False" }).ShowMaterials);

        Console.WriteLine(_failed == 0 ? "All tests passed" : _failed + " tests failed");
        return _failed == 0 ? 0 : 1;
    }

    private static void Check(string name, bool ok)
    {
        if (ok)
            return;
        _failed++;
        Console.WriteLine("FAILED: " + name);
    }
}
