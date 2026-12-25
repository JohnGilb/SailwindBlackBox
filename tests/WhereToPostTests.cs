using NUnit.Framework;

namespace BlackBox.Tests
{
    public class WhereToPostTests
    {
        [Test]
        public void OnlyOtherModsMakeAGameModded()
        {
            Assert.IsFalse(WhereToPost.IsModded(new string[0]));
            Assert.IsFalse(WhereToPost.IsModded(new[] { Plugin.Guid }));
            Assert.IsTrue(WhereToPost.IsModded(new[] { Plugin.Guid, "com.test.mod" }));
        }

        [Test]
        public void EachKindOfGameHasItsLabelAndChannels()
        {
            Assert.AreEqual("Report Issue (Modded Game)", WhereToPost.Title(true));
            Assert.AreEqual("Report Issue (Base Game)", WhereToPost.Title(false));
            StringAssert.Contains("#modding-discussion", WhereToPost.Advice(true));
            StringAssert.Contains("#bugs-boats-and-physics", WhereToPost.Advice(false));
            StringAssert.Contains("#bugs-ui-and-controls", WhereToPost.Advice(false));
            StringAssert.DoesNotContain("modding", WhereToPost.Advice(false));
        }
    }
}
