# AGENTS.md

BeatSpiderSharp is a .NET rewrite of [BeatSpider](https://github.com/WGzeyu/BeatSpider): it filters Beat Saber maps and
produces playlists and/or downloaded song folders. Command-line only today; a GUI is planned but not started.

Keep this file short: only what the code does not make obvious. Update it when something here becomes untrue.

## Layout

- `BeatSpiderSharp.Cacher/` - crawls all of BeatSaver into one JSON file, GZip optional. User-facing text in Chinese.
- `BeatSpiderSharp.CLI/` - applies a preset's filters to that file, then exports/downloads. User-facing text in English.
- `Libs/BeatSpiderSharp.Core/` - filters, `PlaylistExporter`, `CoverRenderer`, `SongDownloader`, preset/playlist loading
- `Libs/BeatSpiderSharp.Models/` - BeatSaver DTOs, playlist formats, preset and filter options, filename templates
- `Libs/BeatSpiderSharp.Legacy/` - converts old Chinese `.brset` presets to the new format
- `Libs/BeatSpiderSharp.Extensions/` - JSON streaming, LINQ, string and collection helpers
- `Libs/BeatSpiderSharp.Shared/` - version constant and `HttpClientCreator`; the only library the Cacher references

Boundaries:

- Core must stay front-end agnostic: no console code or console packages, a GUI will reuse it.
- `BeatSpider` (Core, abstract) has the filter and output stages. `BeatSpiderCLI` subclasses it and does the rest:
  logger setup, preset loading, option overrides, opening the cache, narrowing by input source.
- The CLI never calls the BeatSaver API. It only downloads map zips (URLs come from the cache) and playlist URLs.

## Build and run

```powershell
dotnet build BeatSpiderSharp.slnx -c Release
dotnet run --project BeatSpiderSharp.CLI -- -i preset.json -s cache.json.gz -z -o ./playlists -O ./songs
```

- Non-Debug builds treat warnings as errors, so check with `-c Release`.
- Package versions go in `Directory.Packages.props` (central package management), never in a `.csproj`.
- `dotnet test BeatSpiderSharp.slnx` runs the tests in `Tests/BeatSpiderSharp.Tests/` (xunit). Next targets are marked
  `//TODO Unit tests`: `LogicSetOption` and `CombineRange`.
- The song cache is not in the repo, `README.md` links a download. `-z` is required for a GZipped one.
- `RunLegacyPresets.ps1` converts and runs every `.brset` in a directory, output goes to `./run-output/` (gitignored).
  Downloads are off unless `-AllowDownload` is given.

## Pipeline

`BeatSpiderCLI.RunAsync` is the entry point.

- **Cache order**: the Cacher's `docs` array must stay newest upload first, also with concurrent requests.
  `SortType.Latest` relies on it and does not sort.
- **Streaming**: the cache is too large to load whole. Songs flow as `IAsyncEnumerable`, so avoid operators that buffer
  everything (sort, `GroupBy`...). That is why sort + limit uses `TakeTopByAsync`, which returns the same result as
  `OrderByDescending().Take()`.
- **Cache reader**: `Utf8JsonStreamReader` resumes when a value spans two reads. After changing it, check it with very
  small chunks, every resume point must be restartable. Keep the 1 MiB pipe segments, the 4 KiB default is much slower.
- **Option overrides**: `-o`/`-O` only redirect an output the preset enables, they never enable one. `bool?` options
  default to `null` to tell "not specified" from "false".
- **Output directories** must already exist, the tool does not create them.
- **Playlist input**: a local `.json`/`.bplist`/`.blist`, or an `http(s)` URL which is always parsed as bplist. One that
  fails to load aborts the run.
- **Raw songs**: `Song.LatestVersion` throws when there are no versions. Filter with
  `BeatSpiderSong.ValidateBeatSaverSong` first.

## Filter semantics

Easy to get backwards, check before touching filter code.

- `Preset.FilterOptions` entries are **OR**'d. Inside one, search, song detail and level detail filters are **AND**ed.
- `Option` converts to `bool` as its `Enable` flag: in `filter.Njs && !filter.Njs.InRange(...)` the first operand is the
  enable check. Keep this idiom.
- Set options: enabled but empty passes, same as disabled.
- Range options: enabled without bounds is **not** the same as disabled, a missing value never passes.
- `LogicSetOption.IsOr`: true = any of the set (`Overlaps`), false = all of it (`IsSubsetOf`). `LogicExcludeOption`
  negates the result.
- `LevelDetailFilter`: characteristics and difficulties narrow the list of difficulties first, then at least **one**
  remaining difficulty must satisfy all other options by itself.
- `SearchFilter`: passes if **any** regex or advance term matches **any** enabled field. Also passes when there are no
  terms or no enabled fields. A song with no text in the enabled fields is excluded.
- A default `FilterConfig` is not pass-all: `AutoMapper` is enabled and excludes auto-mapped songs.
- `Downloads` and `Plays` throw when enabled, BeatSaver no longer reports them. `Chinese` is not implemented and filters
  nothing.

## Conventions

- `.editorconfig` is authoritative: CRLF, 120 columns, `var` everywhere, `_camelCase` private fields, `PascalCase`
  private constants and static readonly, `ALL_UPPER` non-private constants.
- `System.Text.Json` with the source generator for the song cache (`Models/BeatSaver`): name fields with
  `[JsonPropertyName]` and register new types in `BeatSaverJsonContext`. Collection properties must turn null into empty
  in their `init` accessor like `Song.Tags`, a plain `= []` is lost when the field is missing.
- Newtonsoft.Json for everything else. Playlist models name fields with `[JsonProperty]`, new presets use the C#
  property names as is.
- Serilog's static `Log` with message templates, never interpolated strings. Per-song exclusion reasons are `Verbose`.
- Create every `HttpClient` with `HttpClientCreator`, it sets the `User-Agent`.
- Compare paths with `FileUtils.PathComparer`, clean file names with `FileUtils.SanitizeFileName`.
- Debug builds throw where Release ignores: unknown JSON fields in the cache or legacy presets, unknown difficulties and
  characteristics. If BeatSaver added a field, add it to `Models/BeatSaver`. Every type there needs its own
  `#if DEBUG` `[JsonUnmappedMemberHandling]`, there is no global setting.

## Gotchas

- **Legacy conversion** is strict on purpose: throw `LegacyConversionException` for settings that conflict or cannot be
  represented, never drop them silently. A wrong playlist is worse than a failed conversion.
- **Song downloads** match existing and local songs by folder name (from the template), local zips by `{hash}.zip`.
  Order: skip existing, copy local folder, local zip, download. Write to a temporary name first, then move into place.
- **Playlist output** without post-processing intentionally matches what BeatSaberPlaylistsLib wrote, except for
  `customData.GeneratedBy`. Property order in the `Bplist` model is the field order in the file.
- **Playlist post-processing** exists to make the playlist info hard to find and strip with a text editor.
- **`CoverRenderer`** takes streams instead of paths so it can run in a browser later. Load a custom font once with
  `LoadTypeface` and reuse it, RichTextKit never releases one. Embedded asset names are hardcoded.
- **`Constants.Version`** is the version of the running exe, not of `Shared`.

## Git

Default branch is `master`, development happens on `dev`.
