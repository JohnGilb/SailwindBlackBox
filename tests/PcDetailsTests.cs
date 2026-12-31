using System.IO;
using NUnit.Framework;

namespace BlackBox.Tests
{
    public class PcDetailsTests
    {
        [Test]
        public void NothingAboutThePcIsAllowedUntilThePlayerSaysSo() => Assert.IsFalse(PcDetails.Allowed);

        [Test]
        public void TheReadmeListsAllOfIt()
        {
            string folder = TestContext.CurrentContext.TestDirectory;
            while (!File.Exists(Path.Combine(folder, "README.md")))
                folder = Path.GetDirectoryName(folder);
            string readme = File.ReadAllText(Path.Combine(folder, "README.md"));
            foreach (string detail in PcDetails.List)
                StringAssert.Contains("- " + detail, readme);
        }
    }
}
