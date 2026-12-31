using System;
using BepInEx.Configuration;

namespace BlackBox
{
    /// <summary>One of our settings. When it can't be read, its default stands in, so that recording goes on.</summary>
    internal sealed class Setting<T>
    {
        private readonly ConfigEntry<T> _entry;
        private T _default;

        internal Setting(ConfigFile config, string section, string key, T value, string text, AcceptableValueBase allowed = null)
        {
            _default = value;
            try
            {
                _entry = config.Bind(section, key, value, new ConfigDescription(text, allowed));
            }
            catch (Exception e)
            {
                Plugin.Error("The setting " + key + " could not be read, so it is " + value + ": " + e);
            }
        }

        internal T Value
        {
            get => _entry == null ? _default : _entry.Value;
            set
            {
                if (_entry == null)
                    _default = value; // for this session
                else
                    _entry.Value = value;
            }
        }
    }
}
