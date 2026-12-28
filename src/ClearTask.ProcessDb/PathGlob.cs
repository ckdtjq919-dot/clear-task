using System.IO.Enumeration;
using static System.Environment;

namespace ClearTask.ProcessDb;

public static class PathGlob
{
    internal static readonly string[] Roots = ["%SystemRoot%", "%ProgramFiles%", "%ProgramFiles(x86)%",
        "%ProgramData%", "%LocalAppData%", "%AppData%"];

    private static readonly Dictionary<string, string> Directories = new()
    {
        [Roots[0]] = GetFolderPath(SpecialFolder.Windows),
        [Roots[1]] = GetFolderPath(SpecialFolder.ProgramFiles),
        [Roots[2]] = GetFolderPath(SpecialFolder.ProgramFilesX86),
        [Roots[3]] = GetFolderPath(SpecialFolder.CommonApplicationData),
        [Roots[4]] = GetFolderPath(SpecialFolder.LocalApplicationData),
        [Roots[5]] = GetFolderPath(SpecialFolder.ApplicationData)
    };

    private static bool SafePart(string part) => part.Length > 0 && !part.EndsWith('.') &&
        !part.EndsWith(' ') && !part.Equals("Downloads", StringComparison.OrdinalIgnoreCase);

    public static bool Allowed(string pattern)
    {
        var parts = pattern.Split('\\');
        return parts.Length >= 2 && Directories.ContainsKey(parts[0]) &&
            !pattern.Contains("**") && !pattern.Contains("..") && !parts[^1].Contains('*') &&
            parts[^1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            parts.Skip(1).All(p => SafePart(p) && p.IndexOfAny(['%', '?', '/', ':', '"', '<', '>', '|']) < 0
                && !p.Any(char.IsControl));
    }

    public static bool Matches(string pattern, string path)
    {
        if (!Allowed(pattern) || !Path.IsPathFullyQualified(path) || path.Contains('/')) return false;
        int first = pattern.IndexOf('\\');
        var root = Directories[pattern[..first]];
        if (root.Length == 0 || !path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        var actual = path[(root.Length + 1)..].Split('\\');
        var expected = pattern[(first + 1)..].Split('\\');
        return actual.Length == expected.Length && actual.All(p => SafePart(p) &&
            p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0) &&
            expected.Zip(actual).All(pair => FileSystemName.MatchesSimpleExpression(pair.First, pair.Second, true));
    }
}
