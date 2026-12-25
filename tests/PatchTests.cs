using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NUnit.Framework;

namespace BlackBox.Tests
{
    /// <summary>What the patches name must be in the installed game: an update can take it away without a build noticing.</summary>
    public class PatchTests
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // The game loads Crest itself; one of the patches finds it by name.
        [OneTimeSetUp]
        public void LoadCrest() => Assembly.Load("Crest");

        public static IEnumerable<Type> Patches() =>
            typeof(Plugin).Assembly.GetTypes().Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Any());

        [TestCaseSource(nameof(Patches))]
        public void TargetsAndTheirFieldsExist(Type patch)
        {
            var many = patch.GetMethod("TargetMethods", Any);
            List<MethodBase> targets;
            if (many != null)
                targets = ((IEnumerable<MethodBase>)many.Invoke(null, null)).ToList();
            else
            {
                var info = HarmonyMethod.Merge(HarmonyMethodExtensions.GetFromType(patch));
                targets = new List<MethodBase> { AccessTools.Method(info.declaringType, info.methodName) };
            }
            Assert.IsNotEmpty(targets);
            CollectionAssert.AllItemsAreNotNull(targets);
            foreach (var parameter in patch.GetMethods(Any).Where(m => m.Name == "Prefix" || m.Name == "Postfix").SelectMany(m => m.GetParameters()))
                if (parameter.Name.StartsWith("___"))
                    Assert.IsNotNull(AccessTools.Field(targets[0].DeclaringType, parameter.Name.Substring(3)), parameter.Name);
        }

        [Test]
        public void EveryPatchIsFound() => Assert.AreEqual(11, Patches().Count());
    }
}
