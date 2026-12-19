using System;
using System.Text.RegularExpressions;

namespace NOVR.VrUi.SpecialBehavior;

internal static class CockpitAlertMath
{
    private static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled);
    internal static string LatestFeed(string source, int count = 3)
    {
        // Feed text is presentation only. Strip rich tags before truncation so
        // a truncated opening tag or an injected size tag cannot enlarge it.
        var plain = Tags.Replace(source ?? "", "").Replace("\r", "");
        var lines = plain.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (count <= 0)
            return "";
        return string.Join("\n", lines, Math.Max(0, lines.Length - count), Math.Min(count, lines.Length));
    }
}
