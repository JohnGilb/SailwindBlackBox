namespace BlackBox
{
    /// <summary>
    /// What Black Box collects about the player's PC, when they allow it. The choice window, the setting and the README
    /// list these: whatever GameSnapshot.Pc reads must be here, and in the README.
    /// </summary>
    internal static class PcDetails
    {
        internal static readonly string[] List =
        {
            "Windows version",
            "processor model and number of threads",
            "amount of memory",
            "graphics card, its memory and graphics API version",
            "display resolution and refresh rate",
            "system language and how it writes numbers",
            "names of connected controllers",
        };

        /// <summary>Whether they may be collected: the setting IncludePcDetails. Nothing is read while this is false.</summary>
        internal static bool Allowed;
    }
}
