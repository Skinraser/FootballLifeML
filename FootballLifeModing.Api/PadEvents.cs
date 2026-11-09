using System.Threading.Channels;

namespace FootballLifeModing.Api;

/// <summary>
/// Gamepad presses on their way to the UI. The desktop shell reads the pad (SDL) and publishes
/// here; every open page listens on /api/pad/events (server-sent events).
/// </summary>
public sealed class PadEvents
{
    readonly List<Channel<string>> _listeners = [];
    readonly Lock _lock = new();

    /// <summary>The pad's name, or why there's none, for the UI's corner.</summary>
    public string Status { get; set; } = "No gamepad";

    public void Publish(string button)
    {
        lock (_lock)
            foreach (var l in _listeners) l.Writer.TryWrite(button);
    }

    public async IAsyncEnumerable<string> Listen([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (_lock) _listeners.Add(channel);
        try
        {
            await foreach (var b in channel.Reader.ReadAllAsync(ct)) yield return b;
        }
        finally
        {
            lock (_lock) _listeners.Remove(channel);
        }
    }
}
