using System.Globalization;
using System.IO;

namespace DesktopBeautifier.Services;

public sealed record SteamUrlShortcut(
    string AppId,
    string? IconFile,
    int IconIndex)
{
    public static SteamUrlShortcut? TryRead(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".url", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path))
        {
            return null;
        }

        try
        {
            string? url = null;
            string? iconFile = null;
            var iconIndex = 0;

            foreach (var line in File.ReadLines(path))
            {
                var separatorIndex = line.IndexOf('=');
                if (separatorIndex <= 0)
                {
                    continue;
                }

                var key = line[..separatorIndex].Trim();
                var value = NormalizeShortcutValue(line[(separatorIndex + 1)..]);
                if (key.Equals("URL", StringComparison.OrdinalIgnoreCase))
                {
                    url = value;
                }
                else if (key.Equals("IconFile", StringComparison.OrdinalIgnoreCase))
                {
                    iconFile = string.IsNullOrWhiteSpace(value) ? null : value;
                }
                else if (key.Equals("IconIndex", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIconIndex))
                {
                    iconIndex = parsedIconIndex;
                }
            }

            var appId = TryParseAppId(url);
            return appId is null ? null : new SteamUrlShortcut(appId, iconFile, iconIndex);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? TryParseAppId(string? url)
    {
        const string prefix = "steam://rungameid/";
        if (string.IsNullOrWhiteSpace(url) ||
            !url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var appId = url[prefix.Length..].Trim();
        var delimiterIndex = appId.IndexOfAny(['?', '#', '/']);
        if (delimiterIndex >= 0)
        {
            appId = appId[..delimiterIndex];
        }

        return appId.Length > 0 && appId.All(char.IsDigit) ? appId : null;
    }

    private static string NormalizeShortcutValue(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed[0] == '"' && trimmed[^1] == '"') ||
            (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            return trimmed[1..^1].Trim();
        }

        return trimmed;
    }
}
