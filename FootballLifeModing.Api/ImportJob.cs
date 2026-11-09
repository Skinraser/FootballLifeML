using FootballLifeModing.Import;

namespace FootballLifeModing.Api;

/// <summary>A NewLife import running in the background; the UI polls its state.</summary>
public sealed class ImportJob
{
    readonly Lock _lock = new();
    readonly List<string> _log = [];

    public bool Running { get; private set; }
    public string? Error { get; private set; }
    public ImportResult? Result { get; private set; }

    public object State()
    {
        lock (_lock) return new { Running, Error, Result, Log = _log.ToArray() };
    }

    public bool Start(World world, string folder, string? countryBin, string? nationsFile)
    {
        lock (_lock)
        {
            if (Running) return false;
            Running = true;
            Error = null;
            Result = null;
            _log.Clear();
        }
        var progress = new Progress<string>(m => { lock (_lock) _log.Insert(0, $"{DateTime.Now:HH:mm:ss}  {m}"); });
        _ = Task.Run(async () =>
        {
            try
            {
                var r = await world.Run(db => NewLifeImporter.Import(db, folder, countryBin, progress, nationsFile));
                lock (_lock) Result = r;
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                lock (_lock) Error = e.Message;
            }
            finally
            {
                lock (_lock) Running = false;
            }
        });
        return true;
    }
}
