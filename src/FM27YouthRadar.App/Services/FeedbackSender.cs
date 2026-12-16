using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

public enum FeedbackKind { Bug, Idea, Other }

/// <summary>
/// "Send feedback": posts the user's message to a Discord channel through a webhook (feedback.json next to the
/// .exe, not in git). Only what the dialog shows is sent: the message, the type, the optional contact, the app
/// and FM version, the language, and the log file only if the user ticked it.
/// </summary>
public static class FeedbackSender
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static string? _webhook;
    private static bool _loaded;
    private static DateTime _lastSent = DateTime.MinValue;

    /// <summary>The webhook from feedback.json; null when the file is missing (the button is then hidden).</summary>
    public static string? Webhook
    {
        get
        {
            if (_loaded) return _webhook;
            _loaded = true;
            try
            {
                string file = Path.Combine(AppContext.BaseDirectory, "feedback.json");
                if (File.Exists(file))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    string? url = doc.RootElement.TryGetProperty("discordWebhook", out var v) ? v.GetString() : null;
                    if (url != null && url.StartsWith("https://discord.com/api/webhooks/", StringComparison.Ordinal)) _webhook = url;
                }
            }
            catch (Exception ex) { Log.Warn($"feedback.json unreadable: {ex.Message}"); }
            return _webhook;
        }
    }

    public static bool IsConfigured => Webhook != null;

    /// <summary>Seconds until another message may be sent (one per minute, so the channel can't be flooded).</summary>
    public static int WaitSeconds => Math.Max(0, 60 - (int)(DateTime.UtcNow - _lastSent).TotalSeconds);

    public static async Task<bool> SendAsync(FeedbackKind kind, string message, string? contact, bool attachLog,
                                             string appVersion, string fmBuild, string language)
    {
        if (Webhook is not { } url) return false;
        var (title, color) = kind switch
        {
            FeedbackKind.Bug => ("🐞 Bug", 0xF87171),
            FeedbackKind.Idea => ("💡 Idea", 0xFACC15),
            _ => ("💬 Feedback", 0x60A5FA),
        };
        var fields = new List<object>
        {
            new { name = "Version", value = Cut(appVersion, 100), inline = true },
            new { name = "FM build", value = Cut(fmBuild, 100), inline = true },
            new { name = "Language", value = Cut(language, 100), inline = true },
        };
        if (!string.IsNullOrWhiteSpace(contact)) fields.Add(new { name = "Contact", value = Cut(contact.Trim(), 200), inline = false });
        var payload = new
        {
            username = "WonderScout feedback",
            allowed_mentions = new { parse = Array.Empty<string>() },   // no @everyone from a message
            embeds = new[]
            {
                new
                {
                    title,
                    description = Cut(message.Trim(), 3900),
                    color,
                    fields,
                    footer = new { text = attachLog ? "WonderScout · log.txt attached" : "WonderScout" },
                    timestamp = DateTime.UtcNow.ToString("o"),
                }
            }
        };

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), "payload_json");
        if (attachLog && ReadLogTail() is { } log)
            form.Add(new ByteArrayContent(log), "files[0]", "log.txt");

        try
        {
            using var res = await Http.PostAsync(url + "?wait=true", form);
            if (!res.IsSuccessStatusCode)
            {
                Log.Warn($"Feedback not sent: HTTP {(int)res.StatusCode}");
                return false;
            }
            _lastSent = DateTime.UtcNow;
            Log.Info($"Feedback sent ({kind}, {message.Length} chars, log {(attachLog ? "attached" : "not attached")})");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Feedback not sent: {ex.Message}");
            return false;
        }
    }

    /// <summary>The last 2 MB of log.txt (plenty for one session; Discord allows far more).</summary>
    private static byte[]? ReadLogTail()
    {
        try
        {
            using var fs = new FileStream(Log.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long start = Math.Max(0, fs.Length - 2 * 1024 * 1024);
            fs.Seek(start, SeekOrigin.Begin);
            var buf = new byte[fs.Length - start];
            fs.ReadExactly(buf);
            return buf;
        }
        catch (Exception ex) { Log.Warn($"Log not attached: {ex.Message}"); return null; }
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
