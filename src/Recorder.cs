namespace BlackBox
{
    /// <summary>What is being kept in memory. Set up before the settings are read, so start-up isn't missed.</summary>
    internal static class Recorder
    {
        internal const long Megabyte = 1024 * 1024;

        internal static readonly MemoryBudget LogBudget = new MemoryBudget(16 * Megabyte);
        internal static readonly MemoryBudget ModBudget = new MemoryBudget(64 * Megabyte);
        internal static readonly LogRecorder Log = new LogRecorder(LogBudget, 2 * Megabyte);

        private static long _perMod = 32 * Megabyte;

        /// <summary>The most one mod's buffers may hold together.</summary>
        internal static long PerModBytes
        {
            get => _perMod;
            set
            {
                _perMod = value;
                foreach (var mod in Reports.All())
                    mod.Budget.Limit = value;
            }
        }
    }
}
