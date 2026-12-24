using System.Globalization;
using System.Text;
using FM27YouthRadar.Core.Models;

namespace FM27YouthRadar.Core.Export;

/// <summary>Writes players to a CSV that Danish Excel opens correctly (';' separator, UTF-8 with BOM).</summary>
public static class CsvExporter
{
    public static void Write(string path, IEnumerable<Player> players, Currency? currency)
    {
        static string E(string? s) => s == null ? "" : s.Contains(';') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
        var sb = new StringBuilder();
        sb.AppendLine("uid;name;first_name;second_name;full_name;age;date_of_birth;nation;nation_code;club;club_nation;ca;pa;" +
                      "value;currency;not_for_sale;value_base;generated_by_game;positions;height_cm;weekly_wage_base;contract_expires;" +
                      string.Join(';', AttributeCatalog.All.Select(a => E(a.Danish))));
        foreach (var p in players)
            sb.AppendLine(string.Join(';',
                p.Uid, E(p.DisplayName), E(p.FirstName), E(p.SecondName), E(p.FullName), p.Age?.ToString() ?? "",
                p.DateOfBirth?.ToString("yyyy-MM-dd") ?? "", E(p.Nation?.DisplayName), E(p.Nation?.Code), E(p.Club?.Name),
                E(p.Club?.Nation?.DisplayName), p.CurrentAbility, p.PotentialAbility,
                p.HasValue ? Math.Round(currency?.FromBase(p.ValueBase) ?? p.ValueBase).ToString(CultureInfo.InvariantCulture) : "",
                E(currency?.Symbol), p.IsNotForSale ? "1" : "0", p.ValueBase, p.IsGenerated ? "1" : "0",
                E(p.PositionText), p.HeightCm?.ToString() ?? "", p.Contract?.WeeklyWageBase.ToString() ?? "",
                p.Contract?.Expires?.ToString("yyyy-MM-dd") ?? "",
                string.Join(';', AttributeCatalog.All.Select(a => p.Attributes?[a.Attr].ToString() ?? ""))));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }
}
