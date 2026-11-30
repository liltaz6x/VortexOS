using System.Text.RegularExpressions;

namespace Vortex.Updater;

public sealed partial class SemanticVersion : IComparable<SemanticVersion>
{
    private readonly string[] core;
    private readonly string[] prerelease;
    private readonly string text;

    private SemanticVersion(string text, string[] core, string[] prerelease) =>
        (this.text, this.core, this.prerelease) = (text, core, prerelease);

    public bool IsPrerelease => prerelease.Length != 0;

    public static SemanticVersion Parse(string value)
    {
        if (value is null or { Length: > 128 } || !VersionPattern().IsMatch(value))
            throw new FormatException("Invalid semantic version.");
        var withoutBuild = value.Split('+', 2)[0];
        var parts = withoutBuild.Split('-', 2);
        var suffix = parts.Length == 1 ? [] : parts[1].Split('.');
        if (suffix.Any(item => IsNumber(item) && item.Length > 1 && item[0] == '0'))
            throw new FormatException("Numeric prerelease identifiers cannot have leading zeroes.");
        return new(value, parts[0].Split('.'), suffix);
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        for (var index = 0; index < core.Length; index++)
        {
            var comparison = CompareNumbers(core[index], other.core[index]);
            if (comparison != 0) return comparison;
        }
        if (IsPrerelease != other.IsPrerelease) return IsPrerelease ? -1 : 1;
        for (var index = 0; index < Math.Min(prerelease.Length, other.prerelease.Length); index++)
        {
            var left = prerelease[index];
            var right = other.prerelease[index];
            var comparison = (IsNumber(left), IsNumber(right)) switch
            {
                (true, true) => CompareNumbers(left, right),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(left, right)
            };
            if (comparison != 0) return comparison;
        }
        return prerelease.Length.CompareTo(other.prerelease.Length);
    }

    public override string ToString() => text;

    private static bool IsNumber(string value) => value.All(char.IsAsciiDigit);

    private static int CompareNumbers(string left, string right) =>
        left.Length == right.Length ? string.CompareOrdinal(left, right) : left.Length.CompareTo(right.Length);

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
