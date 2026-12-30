using BeatSpiderSharp.Extensions;
using BeatSpiderSharp.Models.Exceptions;
using BeatSpiderSharp.Models.Preset;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Serilog;

namespace BeatSpiderSharp.Core.Utilities;

public static class PresetLoader
{
    private static readonly JsonSerializer PresetSerializer = JsonSerializer.Create(new JsonSerializerSettings
    {
        Formatting = Formatting.Indented,
        DateTimeZoneHandling = DateTimeZoneHandling.Utc,
        Converters = [new StringEnumConverter()]
    });
    
    public static Preset LoadPreset(string path)
    {
        Log.Information("Loading preset from {Path}", path);
        try
        {
            return PresetSerializer.DeserializeObject<Preset>(path) ??
                   throw new InvalidDataException("Preset is empty");
        }
        catch (Exception e)
        {
            throw new PresetLoadException(path, e);
        }
    }

    public static void SavePreset(Preset preset, string path)
    {
        Log.Information("Writing preset to {Path}", path);
        try
        {
            PresetSerializer.Serialize(preset, path);
        }
        catch (Exception e)
        {
            throw new PresetSaveException(path, e);
        }
    }
}