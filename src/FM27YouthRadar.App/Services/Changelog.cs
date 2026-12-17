using System.IO;
using System.Text.RegularExpressions;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

/// <summary>One line of patch notes: a "### Fixed" heading, a "- item" or a plain paragraph.</summary>
public sealed record NoteBlock(NoteKind Kind, string Text);
public enum NoteKind { Heading, Item, Paragraph }

/// <summary>One version's notes from CHANGELOG.md ("## 1.0.1 – 2026-12-17").</summary>
public sealed record ChangelogEntry(Version Version, string Title, string? Date, IReadOnlyList<NoteBlock> Blocks);

/// <summary>
/// The patch notes for the "What's new" window, in the app's language: changelog\&lt;code&gt;.md next to the .exe
/// (Danish, Spanish...), and CHANGELOG.md in English (also the GitHub release notes and the website's What's new).
/// A version missing in the chosen language falls back to the English notes.
/// </summary>
public static class Changelog
{
    private static string? _lang;
    private static IReadOnlyList<ChangelogEntry>? _all;

    public static IReadOnlyList<ChangelogEntry> All
    {
        get
        {
            string lang = FM27YouthRadar.Core.Localization.L.Current.Code;
            if (_all == null || _lang != lang)
            {
                var english = Load(Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md"));
                var own = lang == "en" ? new List<ChangelogEntry>() : Load(Path.Combine(AppContext.BaseDirectory, "changelog", lang + ".md"));
                _all = english.Select(e => own.FirstOrDefault(o => o.Version == e.Version) ?? e)
                              .Concat(own.Where(o => english.All(e => e.Version != o.Version))).ToList();
                _lang = lang;
            }
            return _all;
        }
    }

    private static List<ChangelogEntry> Load(string file)
    {
        var list = new List<ChangelogEntry>();
        try
        {
            if (!File.Exists(file)) return list;
            ChangelogEntry? cur = null;
            List<NoteBlock>? blocks = null;
            foreach (var raw in File.ReadAllLines(file))
            {
                string line = raw.TrimEnd();
                var head = Regex.Match(line, @"^##\s+(\d+(?:\.\d+){1,3})\s*(?:[–-]\s*(.+))?$");
                if (head.Success)
                {
                    blocks = new List<NoteBlock>();
                    cur = new ChangelogEntry(Version.Parse(head.Groups[1].Value), head.Groups[1].Value,
                        head.Groups[2].Success ? head.Groups[2].Value.Trim() : null, blocks);
                    list.Add(cur);
                    continue;
                }
                if (blocks == null || line.StartsWith("# ")) continue;   // the file's own title and intro
                if (line.StartsWith("### ")) blocks.Add(new NoteBlock(NoteKind.Heading, line[4..].Trim()));
                else if (Regex.IsMatch(line, @"^\s*-\s+")) blocks.Add(new NoteBlock(NoteKind.Item, Regex.Replace(line, @"^\s*-\s+", "")));
                else if (line.Length > 0 && char.IsWhiteSpace(raw[0]) && blocks.Count > 0 && blocks[^1].Kind == NoteKind.Item)
                    blocks[^1] = blocks[^1] with { Text = blocks[^1].Text + " " + line.Trim() };   // a wrapped bullet
                else if (line.Trim().Length > 0) blocks.Add(new NoteBlock(NoteKind.Paragraph, line.Trim()));
            }
        }
        catch (Exception ex) { Log.Warn($"{Path.GetFileName(file)} unreadable: {ex.Message}"); }
        return list;
    }

    /// <summary>The versions after <paramref name="lastSeen"/> up to and including <paramref name="current"/>, newest first.</summary>
    public static IReadOnlyList<ChangelogEntry> Since(Version? lastSeen, Version current) =>
        All.Where(e => e.Version <= current && (lastSeen == null || e.Version > lastSeen)).OrderByDescending(e => e.Version).ToList();
}
