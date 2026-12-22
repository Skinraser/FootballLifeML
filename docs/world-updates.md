# World updates: from the machine that edits it to the devices that play it

The world is edited in one place — the database app run from the checkout — and played on other
devices with the installed apps. Publishing sends it to them; they take it on their own, the way
they take a new version of the app (README, *Releases and updates*).

## Publishing

**Database → Publish the world**, on the machine where the world is edited. It needs the GitHub
CLI:

```bash
brew install gh
```

and a GitHub account that can write to the repository. A Mac may hold several accounts, so the
publish doesn't just take gh's active one; it writes with, in order:

1. `FL26_PUBLISH_TOKEN`, when set;
2. the token pasted in the Publish panel — kept in `~/.config/fl26/publish-token`, readable by
   the user alone and never in the checkout; pasting an empty one keeps the saved one;
3. gh's own account named like the repository's owner (`gh auth login` with that account adds it
   without changing the active one);
4. gh's active account.

The account is checked for write access first; one that can't write stops the publish with its
name, before anything is copied or uploaded. A classic token needs the `repo` scope (`public_repo`
is enough for a public repository); a fine-grained one, **Contents: read and write** on the
repository.

Publishing (`Api.WorldPublishJob`):

1. stamps the world with a version — `yyyy.MM.dd.HHmm`, the time — and the time it was published,
   in its `meta` (`world_version`, `world_published_at`);
2. copies it with `VACUUM INTO`, so the copy is one file, compact, with no log beside it;
3. packs the copy with `data/structures`, `data/additions` and `nations.csv` into
   `world-<version>.zip`, the crests into `badges-<hash>.zip` and the extracted kit library
   (`data/kits`, docs/kits.md) into `kits-<hash>-N.zip` (in parts of about 1 GB, cut between kit folders) — each only when it changed since the last
   world, told by a hash of the files themselves. A kit part over GitHub's 2 GB limit for one
   release file leaves the kit library out, and the publish log says so;
4. writes `world.json`, the manifest: the version, the schema it was made with, the notes, and
   each file's name, size and SHA-256;
5. uploads them to the repository's release tagged `world` (made the first time, never marked
   latest), the manifest last, so a device reading it finds its files already there; and removes
   older worlds' files, keeping the one before for a device half way through downloading it.

The notes are what you write in the box, and a count of the edits since the last world by kind.
A world is about 35 MB to download; the crests about 180 MB, once, and then again only when they
change.

## On a device

An installed app takes the published world; a copy run from a checkout doesn't (it is where the
world comes from), unless `FL26_WORLD_UPDATES=1` says so; `FL26_WORLD_UPDATES=0` turns it off.
Like the app's update (`Api.WorldUpdates`):

- a few seconds after the app opens, and every ten minutes, it reads `world.json`;
- a version newer than the one its world is, made with a schema its app can open, is downloaded
  in the background into `world-update.part` beside the world, each file checked against its
  SHA-256, and moved to `world-update` whole — a half-done or damaged download is never installed;
- a world made by a newer app waits for that app: it is downloaded once the app has updated;
- the crests and the kit library are only downloaded when the device doesn't already have that set.

Then the **Updates ready** popup offers it, with the app's update when there is one. *Update and
restart* closes the app and opens it again; *Later* leaves it for the next time the app opens.
Either way it is installed as the app starts, before anything opens the database
(`WorldUpdates.InstallPending`, from `DesktopShell`):

1. the world the device has is kept as a snapshot (`snapshots/…-before-world-<version>.fl26db`);
2. the database is replaced, and the structures, additions and `nations.csv` beside it;
3. the crests are written over the device's own, keeping any it fetched that the world hasn't got;
4. the kit library is written into the device's `kits` folder the same way.

If the other app has the world open (Windows won't let the file be replaced), nothing is replaced:
the download waits, and the popup says to close the other app.

**Edits made on the device are replaced.** The popup counts the ones made since its world was
published (edit_log after `world_published_at`); they are still in the snapshot. A world copied by
hand, never published, can't tell its own edits from the publisher's, so it shows no count. Edit
the world on the machine that publishes it.

## Careers

Saves are files of their own, and a new world doesn't touch them. Each career takes the new
world's rows and structure files at its own moments (docs/world-sync.md): a country's leagues
when it settles its season, a cup when no edition of it is being played, new countries at the turn
of the year. A new career starts on the new world at once.

## The files

```
github.com/<repo>/releases/download/world/world.json
github.com/<repo>/releases/download/world/world-2026.12.11.1453.zip     world.fl26db, structures/, additions/, nations.csv
github.com/<repo>/releases/download/world/badges-3f2a9c1e04b7.zip       clubs/, competitions/, nations/
```

The repository is public, so the world is downloadable by anyone with the link.
`FL26_UPDATE_REPO` points both the app and the world at another repository.
