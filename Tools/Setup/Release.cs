using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Obsidian.Setup;

/// <summary>A GitHub release that has the editor's zip and its checksums (Docs/markdown/Releasing.md).</summary>
public sealed record Release(string Tag, string ZipName, string ZipUrl, string SumsUrl, string? SetupUrl = null)
{
    public const string SetupName = "obsidian-setup.exe";

    private const string Api = "https://api.github.com/repos/pmdroide/obsidian/releases/latest";

    private static readonly HttpClient Http = CreateClient();
    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("obsidian-setup");
        return client;
    }

    /// <summary>The latest release, or null when there is none with an editor to download.</summary>
    public static Release? FindLatest()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            using var response = Http.GetAsync(Api, timeout.Token).GetAwaiter().GetResult();
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            return Parse(response.Content.ReadAsStringAsync(timeout.Token).GetAwaiter().GetResult());
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            throw new SetupException("GitHub could not be reached to look up the latest release. Check the connection and run setup again, or use --from-source.");
        }
    }

    public static Release? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        string tag = document.RootElement.GetProperty("tag_name").GetString() ?? "";
        (string Name, string Url)? zip = null, sums = null;
        string? setup = null;
        foreach (var asset in document.RootElement.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "", url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (Regex.IsMatch(name, @"^Anvil-[\w.\-]+-win-x64\.zip$")) zip = (name, url);
            else if (name == "SHA256SUMS.txt") sums = (name, url);
            else if (name == SetupName) setup = url;
        }
        return tag.Length > 0 && !tag.StartsWith('-') && zip != null && sums != null ? new Release(tag, zip.Value.Name, zip.Value.Url, sums.Value.Url, setup) : null;
    }

    /// <summary>Downloads the zip into <paramref name="folder"/> and checks it against the release's checksums.</summary>
    public string Download(string folder, Prompt prompt) => Download(ZipName, ZipUrl, folder, prompt);

    /// <summary>The release's own setup program, checked the same way. It installs its version over an older one.</summary>
    public string DownloadSetup(string folder, Prompt prompt) => SetupUrl != null ? Download(SetupName, SetupUrl, folder, prompt)
        : throw new SetupException($"Release {Tag} has no {SetupName}.");

    /// <summary>Whether this release's tag ("v1.30.0") is a later version than <paramref name="current"/>.</summary>
    public bool IsNewerThan(Version current) => System.Version.TryParse(Tag.TrimStart('v', 'V'), out var version)
        && version > new Version(current.Major, current.Minor, Math.Max(0, current.Build));

    private string Download(string name, string url, string folder, Prompt prompt)
    {
        string path = Path.Combine(folder, name);
        try
        {
            string expected = FindChecksum(Http.GetStringAsync(SumsUrl).GetAwaiter().GetResult(), name)
                ?? throw new SetupException($"The release has no checksum for {name}.");
            using (var response = Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                response.EnsureSuccessStatusCode();
                long? total = response.Content.Headers.ContentLength;
                using var from = response.Content.ReadAsStream();
                using var to = File.Create(path);
                var buffer = new byte[1 << 20];
                long done = 0, shown = -1;
                for (int read; (read = from.Read(buffer)) > 0;)
                {
                    to.Write(buffer, 0, read);
                    done += read;
                    if (done >> 22 == shown) continue;
                    shown = done >> 22;
                    prompt.Progress($"Downloading: {done >> 20} MB" + (total is long all ? $" of {all >> 20} MB" : ""));
                }
            }
            prompt.Say();
            CheckFile(path, expected);
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new SetupException("The download failed. Check the connection and free disk space, then try again.");
        }
    }

    public static void CheckFile(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new SetupException("The downloaded file doesn't match its checksum, so it was not installed. Try again.");
    }

    public static string? FindChecksum(string sums, string name) => sums.Split('\n')
        .Select(line => Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$"))
        .FirstOrDefault(match => match.Success && match.Groups[2].Value == name)?.Groups[1].Value;
}
