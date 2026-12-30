using System.Text;

namespace Runnel.Git;

internal static class RefName
{
    private const string Forbidden = "~^:?*[\\|\"<>";

    // What Git allows, made from what was typed. Each run of letters that can't be there becomes one dash.
    public static string For(string typed)
    {
        var name = new StringBuilder();
        foreach (var letter in typed.Trim())
        {
            var isAllowed = letter > ' ' && letter != '\x7F' && !Forbidden.Contains(letter)
                && !(letter == '.' && (name.Length == 0 || name[^1] is '.' or '/')) && !(letter == '/' && (name.Length == 0 || name[^1] == '/')) && !(letter == '{' && name.Length > 0 && name[^1] == '@');
            if (isAllowed)
            {
                _ = name.Append(letter);
            }
            else if (name.Length > 0 && name[^1] != '-')
            {
                _ = name.Append('-');
            }
        }

        var result = name.ToString().TrimStart('-').TrimEnd('.', '/');
        return result.EndsWith(".lock", StringComparison.Ordinal) ? $"{result[..^5]}-lock" : result;
    }
}