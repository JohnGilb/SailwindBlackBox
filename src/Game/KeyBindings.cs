using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// The game's key bindings, for state.txt. They are what is set in its controls menu, asked of the game by action: not
    /// the keys that are pressed, nor anything else in the registry, where the game keeps them. A key that does two things
    /// at once is easily bound by mistake and looks like a fault of some mod, so those are pointed out.
    /// </summary>
    internal static class KeyBindings
    {
        /// <summary>An action's keys: first, second and controller. Usual is null when the game's defaults can't be read.</summary>
        internal sealed class Binding
        {
            internal string Action;
            internal KeyCode[] Keys;
            internal KeyCode[] Usual;
        }

        internal static void Write(StringBuilder sb)
        {
            sb.Append("  controller enabled: ").Append(GameInput.controllerEnabled).Append('\n');
            Write(sb, Read());
        }

        private static List<Binding> Read()
        {
            // The game keeps its defaults to itself.
            var usual = new[] { "defaults", "defaults2", "defaultsC" }
                .Select(name => typeof(GameInput).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as KeyCode[])
                .ToArray();
            return Enum.GetValues(typeof(InputName)).Cast<InputName>().Select(action => new Binding
            {
                Action = action.ToString(),
                Keys = new[]
                {
                    GameInput.GetKeyCode(action, false, false),
                    GameInput.GetKeyCode(action, true, false),
                    GameInput.GetKeyCode(action, false, true)
                },
                Usual = usual.All(keys => keys != null && (int)action < keys.Length) ? usual.Select(keys => keys[(int)action]).ToArray() : null
            }).ToList();
        }

        internal static void Write(StringBuilder sb, IList<Binding> bindings)
        {
            foreach (var binding in bindings)
            {
                sb.Append("  ").Append(binding.Action).Append(": ").Append(Show(binding.Keys));
                if (binding.Usual != null && !binding.Usual.SequenceEqual(binding.Keys))
                    sb.Append(" (default ").Append(Show(binding.Usual)).Append(')');
                foreach (var key in binding.Keys.Where(k => k != KeyCode.None).Distinct())
                {
                    var others = bindings.Where(b => b != binding && b.Keys.Contains(key)).Select(b => b.Action).ToArray();
                    if (others.Length > 0)
                        sb.Append(" [").Append(key).Append(" is also ").Append(string.Join(", ", others)).Append(']');
                }
                sb.Append('\n');
            }
        }

        private static string Show(IEnumerable<KeyCode> keys) => string.Join(", ", keys.Select(k => k == KeyCode.None ? "-" : k.ToString()).ToArray());
    }
}
