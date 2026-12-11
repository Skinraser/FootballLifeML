using System.Text.Json;
using Dapper;
using FootballLifeModing.Api;
using FootballLifeModing.Data;

namespace FootballLifeModing.Tests;

/// <summary>
/// A world published on one machine and installed on another: packed, read from a feed (a folder
/// here, the GitHub release in the apps), downloaded, and put in place as the app starts.
/// </summary>
public class WorldUpdatesTests
{
    /// <summary>The publishing machine: a world (marked with a name, to tell it apart), its structures, additions, nation names and crests.</summary>
    sealed class Publisher : IDisposable
    {
        public readonly TempDir Tmp = new();
        public string World => Path.Combine(Tmp.Path, "world.fl26db");
        public string Data => Tmp.Sub("data");
        public string Badges => Tmp.Sub("badges");
        public string Feed => Tmp.Sub("feed");

        public Publisher(string nation)
        {
            using (var db = WorldDb.Open(World)) db.SetMeta("test_marker", nation);
            File.WriteAllText(Path.Combine(Tmp.Sub("data/structures"), "england.json"), "{\"country\":\"ENG\"}");
            File.WriteAllText(Path.Combine(Tmp.Sub("data/additions"), "eng.json"), "{}");
            File.WriteAllText(Path.Combine(Data, "nations.csv"), "id,name\n1,England\n");
            File.WriteAllBytes(Path.Combine(Tmp.Sub("badges/clubs"), "1.png"), [1, 2, 3]);
        }

        /// <summary>What the database app's Publish does, short of uploading: the files land in the feed folder.</summary>
        public WorldManifest Publish(string version, WorldManifest? previous = null)
        {
            var copy = Path.Combine(Tmp.Sub("out"), "world.fl26db");
            using (var db = WorldDb.Open(World))
            {
                db.SetMeta("world_version", version);
                db.SetMeta("world_published_at", "2026-12-11 12:00:00");
                WorldPackage.CopyDatabase(db, copy);
            }
            return WorldPackage.Pack(copy, Data, Badges, Feed, version, "2026-12-11 12:00:00", "Moved a club", previous);
        }

        public void Dispose() => Tmp.Dispose();
    }

    /// <summary>A device: its world, data folder, crests and snapshots.</summary>
    sealed class Device : IDisposable
    {
        public readonly TempDir Tmp = new();
        public string World => Path.Combine(Tmp.Path, "world.fl26db");
        public string Data => Tmp.Path;
        public string Badges => Path.Combine(Tmp.Path, "badges");
        public string Snapshots => Path.Combine(Tmp.Path, "snapshots");

        public WorldUpdates Updates(string feed) => new(new FolderWorldFeed(feed), World, Badges, enabled: true);
        public string Install() => WorldPackage.Install(WorldUpdates.PendingDir(World), World, Data, Badges, Snapshots);

        public string? Nation()
        {
            using var db = WorldDb.OpenToRead(World);
            return db.GetMeta("test_marker");
        }

        public void Dispose() => Tmp.Dispose();
    }

    [Fact]
    public async Task A_device_downloads_the_published_world_and_installs_it_as_it_starts()
    {
        using var publisher = new Publisher("England");
        using var device = new Device();
        publisher.Publish("2026.12.11.1200");

        // a world of its own, copied by hand once
        using (var db = WorldDb.Open(device.World)) db.SetMeta("test_marker", "Old name");

        var updates = device.Updates(publisher.Feed);
        await updates.Check();
        Assert.Equal("ready", updates.Status.State);
        Assert.Equal("2026.12.11.1200", updates.Status.Version);
        Assert.Equal("Moved a club", updates.Status.Notes);
        Assert.Null(updates.Status.LocalEdits);   // copied by hand: its edits can't be told from the publisher's
        Assert.Equal("Old name", device.Nation());   // nothing replaced while the app runs

        Assert.Equal("2026.12.11.1200", device.Install());
        Assert.Equal("England", device.Nation());
        Assert.Equal("2026.12.11.1200", WorldUpdates.InstalledVersion(device.World));
        Assert.True(File.Exists(Path.Combine(device.Data, "structures", "england.json")));
        Assert.True(File.Exists(Path.Combine(device.Data, "additions", "eng.json")));
        Assert.True(File.Exists(Path.Combine(device.Data, "nations.csv")));
        Assert.True(File.Exists(Path.Combine(device.Badges, "clubs", "1.png")));
        Assert.Single(Directory.GetFiles(device.Snapshots, "*.fl26db"));   // the world it had, kept
        Assert.False(Directory.Exists(WorldUpdates.PendingDir(device.World)));

        // the same version again: nothing to do
        var next = device.Updates(publisher.Feed);
        await next.Check();
        Assert.Equal("none", next.Status.State);
    }

    [Fact]
    public async Task Crests_that_did_not_change_are_neither_uploaded_nor_downloaded_again()
    {
        using var publisher = new Publisher("England");
        using var device = new Device();
        var first = publisher.Publish("2026.12.11.1200");
        await device.Updates(publisher.Feed).Check();
        device.Install();

        var second = publisher.Publish("2026.12.12.0900", first);
        Assert.Equal(first.Badges, second.Badges);

        var updates = device.Updates(publisher.Feed);
        await updates.Check();
        Assert.Equal("ready", updates.Status.State);
        Assert.Equal(second.World.Size, updates.Status.Size);   // the world's zip and nothing else
        var pending = WorldPackage.ReadManifest(Path.Combine(WorldUpdates.PendingDir(device.World), WorldPackage.ManifestFile))!;
        Assert.Null(pending.Badges);
    }

    [Fact]
    public async Task Edits_made_on_the_device_since_its_world_was_published_are_counted_before_it_is_replaced()
    {
        using var publisher = new Publisher("England");
        using var device = new Device();
        var first = publisher.Publish("2026.12.11.1200");
        await device.Updates(publisher.Feed).Check();
        device.Install();
        using (var db = WorldDb.Open(device.World))
            db.Connection.Execute("""
                INSERT INTO edit_log (at, origin, entity, entity_id, field, old_value, new_value)
                VALUES ('2026-12-11 15:00:00', 'edit', 'nation', 1, 'name', 'England', 'Mine')
                """);

        publisher.Publish("2026.12.12.0900", first);
        var updates = device.Updates(publisher.Feed);
        await updates.Check();
        Assert.Equal(1, updates.Status.LocalEdits);
    }

    [Fact]
    public async Task A_world_made_by_a_newer_app_waits_for_that_app()
    {
        using var publisher = new Publisher("England");
        using var device = new Device();
        var m = publisher.Publish("2026.12.11.1200");
        File.WriteAllText(Path.Combine(publisher.Feed, WorldPackage.ManifestFile),
            JsonSerializer.Serialize(m with { Schema = WorldDb.SchemaVersion + 1 }, WorldPackage.Json));

        var updates = device.Updates(publisher.Feed);
        await updates.Check();
        Assert.Equal("needs-app", updates.Status.State);
        Assert.False(Directory.Exists(WorldUpdates.PendingDir(device.World)));
    }

    [Fact]
    public async Task A_download_that_does_not_match_its_manifest_is_never_installed()
    {
        using var publisher = new Publisher("England");
        using var device = new Device();
        var m = publisher.Publish("2026.12.11.1200");
        File.WriteAllText(Path.Combine(publisher.Feed, WorldPackage.ManifestFile),
            JsonSerializer.Serialize(m with { World = m.World with { Sha256 = new string('0', 64) } }, WorldPackage.Json));

        var updates = device.Updates(publisher.Feed);
        await updates.Check();
        Assert.Equal("error", updates.Status.State);
        Assert.False(Directory.Exists(WorldUpdates.PendingDir(device.World)));
    }

    [Fact]
    public async Task The_machine_that_publishes_never_takes_a_world()
    {
        using var publisher = new Publisher("England");
        publisher.Publish("2026.12.11.1200");
        var updates = new WorldUpdates(new FolderWorldFeed(publisher.Feed), publisher.World, null, enabled: false);
        await updates.Check();
        Assert.Equal("none", updates.Status.State);
        Assert.False(updates.Status.Enabled);
    }
}
