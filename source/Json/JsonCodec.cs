using System;

#if NET48
using Newtonsoft.Json;
#else
using System.Text.Json;
#endif

namespace QuickShelf
{
    /// <summary>
    /// One JSON surface for all three hosts.
    ///
    /// Rhino 7 runs Grasshopper on .NET Framework 4.8, which has no
    /// System.Text.Json, and shipping that package (plus its System.Memory
    /// chain) inside a .gha is a recipe for assembly conflicts. Rhino 7 does
    /// ship Newtonsoft.Json, so net48 uses that and the .NET builds keep
    /// System.Text.Json. Both emit and accept the same plain JSON, so a
    /// library or .qsconfig written by one version loads in the others.
    /// </summary>
    internal static class JsonCodec
    {
        public static string Serialize<T>(T value)
        {
            return Serialize(value, true);
        }

        public static string Serialize<T>(T value, bool indented)
        {
#if NET48
            return JsonConvert.SerializeObject(value,
                indented ? Formatting.Indented : Formatting.None);
#else
            var options = new JsonSerializerOptions
            {
                WriteIndented = indented
            };
            return JsonSerializer.Serialize(value, options);
#endif
        }

        public static T Deserialize<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
#if NET48
            return JsonConvert.DeserializeObject<T>(json);
#else
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                AllowTrailingCommas = true,
                ReadCommentHandling = JsonCommentHandling.Skip
            };
            return JsonSerializer.Deserialize<T>(json, options);
#endif
        }
    }
}
