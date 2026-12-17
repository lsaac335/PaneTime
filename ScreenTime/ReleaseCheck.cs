using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace ScreenTime;

internal static class ReleaseCheck
{
    private const string Repository = "lsaac335/windows-screen-time-open-source";
    public const string Releases = "https://github.com/" + Repository + "/releases";

    internal static Version Parse(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (!root.GetProperty("prerelease").GetBoolean() && !root.GetProperty("draft").GetBoolean()
            && Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v','V'), out var version)
            && version.Build >= 0 && version.Revision < 0) return version;
        throw new FormatException();
    }

    // On explicit user request only. Never execute files or follow links supplied in JSON.
    public static async Task<Version> Latest()
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 512 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PaneTime/" + AppSettings.CurrentVersion);
        return Parse(await client.GetStringAsync("https://api.github.com/repos/" + Repository + "/releases/latest").ConfigureAwait(false));
    }
}
