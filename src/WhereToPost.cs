using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackBox
{
    /// <summary>
    /// What the player is told about where a report goes. With any mod installed besides this one it is for the modding
    /// channel; without, the game itself is at fault, and its own bug channels are the place.
    /// </summary>
    internal static class WhereToPost
    {
        internal const string DiscordUrl = "https://discord.gg/u4C8RQG6X9";

        internal static bool IsModded(IEnumerable<string> pluginGuids) =>
            pluginGuids.Any(g => !string.Equals(g, Plugin.Guid, StringComparison.OrdinalIgnoreCase));

        internal static string Title(bool modded) => modded ? "Report Issue (Modded Game)" : "Report Issue (Base Game)";

        internal static string Advice(bool modded) => modded
            ? "Post your issue, with the zip, in #modding-discussion on the official Sailwind Discord."
            : "Post your issue, with the zip, in one of the bug report channels on the official Sailwind Discord, "
              + "like #bugs-boats-and-physics or #bugs-ui-and-controls.";
    }
}
