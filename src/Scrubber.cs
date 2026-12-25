using System;
using System.Text.RegularExpressions;

namespace BlackBox
{
    /// <summary>
    /// Takes the Windows user name out of paths, and anything that looks like a token or password out of text.
    /// The second is a backstop and can miss: it is not a reason to put more into a report.
    /// </summary>
    internal static class Scrubber
    {
        internal const string Removed = "[removed]";

        // Looked for before any regular expression runs, as nearly every line has none of them.
        private static readonly string[] Hints =
        {
            "gh", "bearer", "webhooks", "token", "password", "passwd", "secret", "api_key", "api-key", "apikey", "eyJ",
        };

        private static readonly Regex Known = new Regex(
            @"gh[pousr]_[A-Za-z0-9]{16,}|github_pat_[A-Za-z0-9_]{16,}|eyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]*",
            RegexOptions.CultureInvariant);
        private static readonly Regex After = new Regex(
            @"(bearer\s+|/webhooks/)[A-Za-z0-9_\-\.~+/=]{12,}",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex Named = new Regex(
            @"((?:token|password|passwd|secret|api[_\-]?key)[""']?\s*[=:]\s*)(""[^""]*""|'[^']*'|[^\s,;}&]+)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        internal static string Clean(string text, string profile)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            if (!string.IsNullOrEmpty(profile) && profile.Length >= 4)
            {
                text = Replace(text, profile, "%USERPROFILE%");
                text = Replace(text, profile.Replace('\\', '/'), "%USERPROFILE%");
                text = Replace(text, profile.Replace("\\", "\\\\"), "%USERPROFILE%"); // as JSON writes it
            }
            foreach (string hint in Hints)
                if (text.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Bearer before Named: "token: Bearer abc" would otherwise lose only the word Bearer.
                    text = Known.Replace(text, Removed);
                    text = After.Replace(text, "$1" + Removed);
                    return Named.Replace(text, "$1" + Removed);
                }
            return text;
        }

        internal static string UserProfile()
        {
            try { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
            catch { return null; }
        }

        private static string Replace(string text, string find, string with)
        {
            int at = text.IndexOf(find, StringComparison.OrdinalIgnoreCase);
            while (at >= 0)
            {
                text = text.Substring(0, at) + with + text.Substring(at + find.Length);
                at = text.IndexOf(find, at + with.Length, StringComparison.OrdinalIgnoreCase);
            }
            return text;
        }
    }
}
