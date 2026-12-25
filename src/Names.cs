using System;
using System.Linq;

namespace BlackBox
{
    /// <summary>Makes what mods call things safe to use as names inside a zip, wherever it is unpacked.</summary>
    internal static class Names
    {
        internal static string Folder(string text) => Part(text);

        /// <summary>Keeps folders ("blueprints/a.json"), but nothing that would lead out of the mod's own.</summary>
        internal static string File(string text)
        {
            var parts = (text ?? "").Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Select(Part).ToArray();
            return parts.Length == 0 ? "unnamed" : string.Join("/", parts);
        }

        private static string Part(string text)
        {
            string clean = new string((text ?? "").Select(c => c < 32 || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c).ToArray()).Trim(' ', '.');
            if (clean.Length > 100)
                clean = clean.Substring(0, 100);
            return clean.Length == 0 ? "unnamed" : clean;
        }
    }
}
