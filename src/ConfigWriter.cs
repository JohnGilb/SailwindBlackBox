using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Configuration;

namespace BlackBox
{
    /// <summary>
    /// A mod's settings as a .cfg, from the settings it has declared, not from the file: what an older version of it
    /// left in the file stays out.
    /// </summary>
    internal static class ConfigWriter
    {
        internal static string Text(ConfigFile config, ICollection<string> except)
        {
            var sb = new StringBuilder();
            string section = null;
            foreach (var key in config.Keys.OrderBy(k => k.Section, StringComparer.Ordinal).ThenBy(k => k.Key, StringComparer.Ordinal).ToList())
            {
                if (key.Section != section)
                    sb.Append(section == null ? "" : "\n").Append('[').Append(section = key.Section).Append("]\n");
                if (except.Contains(key.Key) || except.Contains(key.Section + "." + key.Key))
                {
                    sb.Append("# ").Append(key.Key).Append(" (left out by the mod)\n");
                    continue;
                }
                var entry = config[key];
                string value = entry.GetSerializedValue();
                string standard = entry.DefaultValue == null ? "" : TomlTypeConverter.ConvertToString(entry.DefaultValue, entry.SettingType);
                if (value != standard)
                    sb.Append("# changed; default: ").Append(standard).Append('\n');
                sb.Append(key.Key).Append(" = ").Append(value).Append('\n');
            }
            return sb.ToString();
        }
    }
}
