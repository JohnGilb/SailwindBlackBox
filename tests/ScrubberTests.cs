using NUnit.Framework;

namespace BlackBox.Tests
{
    public class ScrubberTests
    {
        private const string Profile = @"C:\Users\Some Person";

        [TestCase(@"at C:\Users\Some Person\AppData\x and c:/users/some person/y", @"at %USERPROFILE%\AppData\x and %USERPROFILE%/y")]
        [TestCase(@"{""p"":""C:\\Users\\Some Person\\x""}", @"{""p"":""%USERPROFILE%\\x""}")]
        [TestCase("using ghp_abcdefghijklmnopqrstuvwxyz0123456789 now", "using [removed] now")]
        [TestCase("github_pat_11ABCDEFG0abcdefghijkl_mnop", "[removed]")]
        [TestCase("Authorization: Bearer abc.def-ghi_jkl012345", "Authorization: Bearer [removed]")]
        [TestCase("Token: Bearer abc.def-ghi_jkl012345", "Token: [removed] [removed]")]
        [TestCase("https://discord.com/api/webhooks/1234567890123/AbC-dEf", "https://discord.com/api/webhooks/[removed]")]
        [TestCase("GitHubToken = abc123, next", "GitHubToken = [removed], next")]
        [TestCase(@"{""password"": ""two words"", ""a"": 1}", @"{""password"": [removed], ""a"": 1}")]
        [TestCase("api_key=xyz&b=2", "api_key=[removed]&b=2")]
        public void Removes(string text, string expected) => Assert.AreEqual(expected, Scrubber.Clean(text, Profile));

        [TestCase("Right through the night, 12 ghosts")]
        [TestCase("Collected 3 tokens from the secretary")]
        [TestCase("[Info   : Swan] hull = 12.5, heading: 270")]
        [TestCase("")]
        [TestCase(null)]
        public void LeavesAlone(string text) => Assert.AreEqual(text, Scrubber.Clean(text, Profile));

        [Test]
        public void DoesWithoutAProfile() => Assert.AreEqual("x", Scrubber.Clean("x", null));
    }
}
