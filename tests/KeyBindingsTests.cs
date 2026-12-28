using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using Binding = BlackBox.KeyBindings.Binding;

namespace BlackBox.Tests
{
    public class KeyBindingsTests
    {
        private static Binding Bind(string action, KeyCode[] keys, KeyCode[] usual) => new Binding { Action = action, Keys = keys, Usual = usual };

        private static KeyCode[] Keys(KeyCode first, KeyCode second = KeyCode.None, KeyCode controller = KeyCode.None) => new[] { first, second, controller };

        private static string[] Lines(params Binding[] bindings)
        {
            var sb = new StringBuilder();
            KeyBindings.Write(sb, bindings);
            return sb.ToString().TrimEnd('\n').Split('\n');
        }

        [Test]
        public void ChangedAndSharedKeysArePointedOut()
        {
            var lines = Lines(
                Bind("PickUp", Keys(KeyCode.F, KeyCode.Mouse0), Keys(KeyCode.F, KeyCode.Mouse0)),
                Bind("Inventory", Keys(KeyCode.Tab, KeyCode.Mouse0), Keys(KeyCode.Tab)),
                Bind("Hint", Keys(KeyCode.Mouse0), Keys(KeyCode.F1)));
            Assert.AreEqual("  PickUp: F, Mouse0, - [Mouse0 is also Inventory, Hint]", lines[0]);
            Assert.AreEqual("  Inventory: Tab, Mouse0, - (default Tab, -, -) [Mouse0 is also PickUp, Hint]", lines[1]);
            Assert.AreEqual("  Hint: Mouse0, -, - (default F1, -, -) [Mouse0 is also PickUp, Inventory]", lines[2]);
        }

        [Test]
        public void UnboundActionsShareNothingAndUnknownDefaultsAreLeftOut()
        {
            var lines = Lines(
                Bind("Custom1", Keys(KeyCode.None), Keys(KeyCode.None)),
                Bind("Custom2", Keys(KeyCode.None), Keys(KeyCode.None)),
                Bind("Hint", Keys(KeyCode.H), null));
            Assert.AreEqual(new[] { "  Custom1: -, -, -", "  Custom2: -, -, -", "  Hint: H, -, -" }, lines);
        }

        [TestCase("defaults")]
        [TestCase("defaults2")]
        [TestCase("defaultsC")]
        public void TheGameStillHasItsDefaultsWhereWeLook(string name)
        {
            var field = typeof(GameInput).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            Assert.AreEqual(typeof(KeyCode[]), field?.FieldType);
        }
    }
}
