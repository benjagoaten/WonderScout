using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

/// <summary>What WonderScout shows on the user's Discord profile ("Playing WonderScout").</summary>
public sealed record PresenceInfo(string Details, string State, string? LargeText);

/// <summary>
/// Discord Rich Presence through the local Discord app (named pipe discord-ipc-N), no extra package.
/// Nothing goes to the internet from here: the Discord app itself shows the status to the user's friends.
/// Needs a Discord application id (AppInfo.DiscordClientId); empty = switched off. If Discord isn't running
/// it simply tries again later.
/// </summary>
public sealed class DiscordPresence : IDisposable
{
    private readonly string _clientId;
    private readonly long _startedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private readonly object _gate = new();
    private NamedPipeClientStream? _pipe;
    private PresenceInfo? _wanted;
    private bool _enabled;
    private readonly System.Threading.Timer _timer;
    private DateTime _nextConnectTry = DateTime.MinValue;

    public DiscordPresence(string clientId)
    {
        _clientId = clientId;
        // a quiet heartbeat: (re)connects when Discord starts later, and pushes the latest status
        _timer = new System.Threading.Timer(_ => Push(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(20));
    }

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(AppInfo.DiscordClientId);

    /// <summary>Turns the status on or off (the Settings switch).</summary>
    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; ThreadPool.QueueUserWorkItem(_ => Push()); }
    }

    /// <summary>The status to show; sent at once if Discord is connected.</summary>
    public void Set(PresenceInfo info)
    {
        lock (_gate)
        {
            if (_wanted == info) return;
            _wanted = info;
        }
        ThreadPool.QueueUserWorkItem(_ => Push());
    }

    private void Push()
    {
        lock (_gate)
        {
            try
            {
                if (!_enabled || _wanted == null)
                {
                    if (_pipe?.IsConnected == true) Send(1, Activity(null));
                    return;
                }
                if (_pipe?.IsConnected != true && !Connect()) return;
                Send(1, Activity(_wanted));
                Read();   // Discord's answer (errors are logged by it, not needed here)
            }
            catch (Exception ex)
            {
                Log.Info($"Discord presence: {ex.Message}");
                Drop();
            }
        }
    }

    private bool Connect()
    {
        if (DateTime.UtcNow < _nextConnectTry) return false;
        _nextConnectTry = DateTime.UtcNow.AddSeconds(30);
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.None);
            try { pipe.Connect(150); }
            catch { pipe.Dispose(); continue; }
            _pipe = pipe;
            Send(0, new { v = 1, client_id = _clientId });   // handshake
            Read();
            Log.Info($"Discord presence: connected (discord-ipc-{i})");
            return true;
        }
        return false;   // Discord isn't running
    }

    private object Activity(PresenceInfo? p) => new
    {
        cmd = "SET_ACTIVITY",
        nonce = Guid.NewGuid().ToString(),
        args = new
        {
            pid = Environment.ProcessId,
            activity = p == null ? null : (object)new
            {
                details = Cut(p.Details),
                state = Cut(p.State),
                timestamps = new { start = _startedUnix },
                assets = new { large_image = "logo", large_text = Cut(p.LargeText ?? "WonderScout") },
                buttons = new[] { new { label = "Get WonderScout", url = "https://benjagoaten.github.io/WonderScout/" } },
            },
        },
    };

    private static string Cut(string s) => s.Length <= 120 ? (s.Length < 2 ? s + "  " : s) : s[..119] + "…";

    /// <summary>One frame: opcode (int32), length (int32), UTF-8 JSON.</summary>
    private void Send(int opcode, object payload)
    {
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        var frame = new byte[8 + json.Length];
        BitConverter.GetBytes(opcode).CopyTo(frame, 0);
        BitConverter.GetBytes(json.Length).CopyTo(frame, 4);
        json.CopyTo(frame, 8);
        _pipe!.Write(frame, 0, frame.Length);
        _pipe.Flush();
    }

    private void Read()
    {
        var head = new byte[8];
        if (!ReadExactly(head)) throw new IOException("Discord closed the connection");
        int len = BitConverter.ToInt32(head, 4);
        if (len is < 0 or > 1 << 20) throw new IOException("bad frame from Discord");
        var body = new byte[len];
        if (!ReadExactly(body)) throw new IOException("Discord closed the connection");
        if (BitConverter.ToInt32(head, 0) == 2) throw new IOException("Discord: " + Encoding.UTF8.GetString(body));
    }

    private bool ReadExactly(byte[] buf)
    {
        int got = 0;
        while (got < buf.Length)
        {
            int n = _pipe!.Read(buf, got, buf.Length - got);
            if (n <= 0) return false;
            got += n;
        }
        return true;
    }

    private void Drop()
    {
        try { _pipe?.Dispose(); } catch { }
        _pipe = null;
    }

    public void Dispose()
    {
        _timer.Dispose();
        lock (_gate)
        {
            try { if (_pipe?.IsConnected == true) Send(1, Activity(null)); } catch { }
            Drop();
        }
    }
}
