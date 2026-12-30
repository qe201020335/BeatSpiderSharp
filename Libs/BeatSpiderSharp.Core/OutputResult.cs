using BeatSpiderSharp.Models;

namespace BeatSpiderSharp.Core;

/// <param name="PlaylistPath">The saved playlist, null if the preset doesn't save one</param>
/// <param name="FailedSongs">Songs that could not be downloaded</param>
public record OutputResult(string? PlaylistPath, IReadOnlyCollection<BeatSpiderSong> FailedSongs);
