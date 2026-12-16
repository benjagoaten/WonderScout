using FM27YouthRadar.Core.Localization;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using FM27YouthRadar.App.ViewModels;
using FM27YouthRadar.Core.Analysis;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// Writes a single, self-contained HTML report (dark theme, click a column header to sort) and returns its path.
/// Faces, flags and club logos are linked straight from your FM graphics folder (file:// links), so the
/// report shows them when opened on this PC without copying any pictures.
/// </summary>
public static class HtmlReport
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    public static void Write(string path, string gameDate, string filterText,
        IReadOnlyList<PlayerRow> players, IReadOnlyList<CohortNationRow> classes, string cohortTitle)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <!DOCTYPE html>
            <html><head><meta charset="utf-8">
            <title>WonderScout</title>
            <style>
            body{background:#0f1115;color:#e9ecf2;font-family:"Segoe UI",system-ui,sans-serif;margin:32px;}
            h1{font-size:26px;margin:0 0 4px} h2{font-size:18px;margin:34px 0 10px}
            .muted{color:#9aa3b2} .faint{color:#646c7b;font-size:12px}
            .cards{display:flex;gap:12px;margin:18px 0}
            .card{background:#171a21;border:1px solid #262b36;border-radius:12px;padding:12px 16px;min-width:170px}
            .card b{display:block;font-size:24px;margin-top:4px}
            table{border-collapse:collapse;width:100%;background:#171a21;border:1px solid #262b36;border-radius:12px;overflow:hidden}
            td.nw,.nw{white-space:nowrap} th{text-align:left;font-size:11.5px;color:#646c7b;font-weight:600;padding:10px;border-bottom:1px solid #262b36;cursor:pointer;user-select:none;white-space:nowrap}
            th:hover{color:#e9ecf2} td{padding:7px 10px;border-bottom:1px solid #1f232c;vertical-align:middle}
            tr:hover td{background:#1e222b}
            .face{width:34px;height:34px;border-radius:50%;object-fit:cover;object-position:top;background:#1e222b;vertical-align:middle;margin-right:10px;border:1.5px solid #3a4152}
            .flag{width:20px;height:13px;object-fit:contain;vertical-align:middle;margin-right:6px}
            .logo{width:18px;height:18px;object-fit:contain;vertical-align:middle;margin-right:7px}
            .score{display:inline-block;min-width:34px;text-align:center;background:#1e222b;border-radius:8px;padding:2px 8px;font-weight:700}
            .pill{border-radius:10px;padding:2px 10px;font-size:12px;font-weight:600;white-space:nowrap}
            .t3{color:#c4b5fd;background:#33285a} .t2{color:#5eead4;background:#123f3c} .t1{color:#bef264;background:#283a10}
            .disc{color:#5eead4;font-size:12px}
            </style></head><body>
            """);

        int wonder = players.Count(p => p.IsWonderkid), gems = players.Count(p => p.IsHiddenGem);
        sb.Append($"<h1>WonderScout</h1><div class='muted'>{E(L.F("Spillets dato {0} · lavet {1}", gameDate, DateTime.Now.ToString("g", L.Culture)))}</div>");
        sb.Append($"<div class='faint'>{E(L.T("Filtre:"))} {E(filterText)}</div>");
        sb.Append("<div class='cards'>");
        sb.Append($"<div class='card'><span class='muted'>{E(L.T("Spillere i rapporten"))}</span><b>{players.Count.ToString("N0", L.Culture)}</b></div>");
        sb.Append($"<div class='card'><span class='muted'>{E(L.T("Wonderkids"))}</span><b style='color:#c4b5fd'>{wonder.ToString("N0", L.Culture)}</b></div>");
        sb.Append($"<div class='card'><span class='muted'>{E(L.T("Skjulte perler"))}</span><b style='color:#5eead4'>{gems.ToString("N0", L.Culture)}</b></div>");
        sb.Append("</div>");

        // ---- players
        sb.Append($"<h2>{E(L.T("Spillere"))}</h2><table class='sortable'><thead><tr>");
        foreach (var h in new[] { "Spiller", "Alder", "Pos", "Nation", "Klub", "Klubstyrke", "CA", "PA", "Score", "Vurdering", "Værdi" })
            sb.Append($"<th>{E(L.T(h))}</th>");
        sb.Append("</tr></thead><tbody>");
        foreach (var p in players)
        {
            string face = Img(GraphicsLibrary.Current.GetPath(PictureKind.Person, p.Uid), "face", p.Name);
            string flag = Img(p.Player.Nation is { } n ? GraphicsLibrary.Current.GetPath(PictureKind.Nation, n.Uid) : null, "flag", "");
            string logo = Img(p.Player.Club is { } c ? GraphicsLibrary.Current.GetPath(PictureKind.Club, c.Uid) : null, "logo", "");
            string tier = p.Tier switch { TalentTier.WorldClass => "t3", TalentTier.Star => "t2", TalentTier.Good => "t1", _ => "" };
            sb.Append("<tr>");
            sb.Append($"<td data-v='{E(p.Name)}'>{face}<b>{E(p.Name)}</b>{(p.DiscoveryText != "" ? $" <span class='disc nw'>· {E(p.DiscoveryText)}</span>" : "")}</td>");
            sb.Append($"<td data-v='{p.Age}'>{p.Age}</td><td>{E(p.MainPosition)}</td>");
            sb.Append($"<td data-v='{E(p.NationName)}'>{flag}{E(p.NationName)}</td>");
            sb.Append($"<td data-v='{E(p.ClubName)}'>{logo}{E(p.ClubName)}</td>");
            sb.Append($"<td class='nw' data-v='{(p.ClubStrength ?? 0).ToString("0", CultureInfo.InvariantCulture)}'>{E(p.ClubStrengthText)}</td>");
            sb.Append($"<td data-v='{p.CA}'>{p.CA}</td><td data-v='{p.PA}'>{p.PA}</td>");
            sb.Append($"<td data-v='{p.Score.ToString(CultureInfo.InvariantCulture)}'><span class='score'>{p.ScoreText}</span></td>");
            sb.Append($"<td data-v='{p.Score.ToString(CultureInfo.InvariantCulture)}'>{(tier == "" ? "" : $"<span class='pill {tier}'>{E(p.TierText)}</span>")}</td>");
            sb.Append($"<td class='nw' data-v='{p.ValueSort.ToString(CultureInfo.InvariantCulture)}'>{E(p.ValueText)}</td>");
            sb.Append("</tr>");
        }
        sb.Append("</tbody></table>");

        // ---- class of the year
        if (classes.Count > 0)
        {
            sb.Append($"<h2>{E(L.T("Stærkeste lande"))} · {E(cohortTitle)}</h2><table class='sortable'><thead><tr>");
            foreach (var h in new[] { "#", "Land", "Spillere", "Verdensklasse", "Stjerne-emner", "Gode talenter", "Snit-score", "Bedste spiller" })
                sb.Append($"<th>{E(L.T(h))}</th>");
            sb.Append("</tr></thead><tbody>");
            foreach (var c in classes)
            {
                string flag = Img(GraphicsLibrary.Current.GetPath(PictureKind.Nation, c.Nation.Uid), "flag", "");
                var best = c.Best;
                sb.Append($"<tr><td data-v='{c.Rank}'>{c.Rank}</td><td data-v='{E(c.NationName)}'>{flag}<b>{E(c.NationName)}</b></td>");
                sb.Append($"<td data-v='{c.Count}'>{c.Count}</td>");
                sb.Append($"<td data-v='{c.WorldClass}' style='color:#c4b5fd;font-weight:700'>{c.WorldClass}</td>");
                sb.Append($"<td data-v='{c.Stars}' style='color:#5eead4;font-weight:700'>{c.Stars}</td>");
                sb.Append($"<td data-v='{c.Good}' style='color:#bef264;font-weight:700'>{c.Good}</td>");
                sb.Append($"<td data-v='{c.AverageScore.ToString(CultureInfo.InvariantCulture)}'>{c.AverageScoreText}</td>");
                sb.Append(best == null ? "<td></td>" :
                    $"<td data-v='{best.Score.ToString(CultureInfo.InvariantCulture)}'>{E(best.Name)} <span class='muted'>· {E(best.ClubName)}</span> <span class='score'>{best.ScoreText}</span></td>");
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table>");
        }

        sb.Append($"<p class='faint'>{E(L.T("Score = appens talent-score (0–100): potentiale, foran sin alder, mentalitet, nøgleattributter og fysik. Klik på en kolonne for at sortere."))}</p>");
        // Click-to-sort: numbers sort high to low first, text A–Z; click again to reverse.
        sb.Append("""
            <script>
            document.querySelectorAll('table.sortable').forEach(t=>{
              t.querySelectorAll('th').forEach((th,i)=>{
                let asc=false;
                th.addEventListener('click',()=>{
                  const rows=[...t.tBodies[0].rows];
                  const val=r=>{const c=r.cells[i];const v=c.dataset.v??c.textContent.trim();const n=parseFloat(v);return isNaN(n)?v.toLowerCase():n;};
                  rows.sort((a,b)=>{const x=val(a),y=val(b);const r=(typeof x==='number'&&typeof y==='number')?x-y:String(x).localeCompare(String(y),'da');return asc?r:-r;});
                  asc=!asc; rows.forEach(r=>t.tBodies[0].appendChild(r));
                });
              });
            });
            </script></body></html>
            """);

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string Img(string? file, string cls, string alt) =>
        file == null ? (cls == "face" ? "<span class='face' style='display:inline-block'></span>" : "")
                     : $"<img class='{cls}' src='{new Uri(file).AbsoluteUri}' alt='{E(alt)}' loading='lazy'>";
}
