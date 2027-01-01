using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed record Release(Version Version, Uri Url, long Size, string Digest, bool Installed)
{
    internal const string Repository = "Tor-del/TellMeFast";
    internal const long MaxBytes = 256L * 1024 * 1024;
    internal static readonly Version Current = Version.Parse(
        typeof(Release).Assembly.GetName().Version!.ToString(3));
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(25),
        DefaultRequestHeaders = { { "User-Agent", $"TellMeFast/{Current}" } }
    };

    internal static Release? Parse(string json, Version current, bool installed)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()) return null;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"\Av[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z"))
            throw new InvalidDataException("Неизвестный формат версии GitHub.");
        var version = Version.Parse(tag[1..]);
        if (version <= current) return null;
        var name = $"TellMeFast-{version}-" + (installed ? "Setup-x64.exe" : "Portable-x64.zip");
        var url = $"https://github.com/{Repository}/releases/download/v{version}/{name}";
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name) continue;
            if (asset.GetProperty("browser_download_url").GetString() != url)
                throw new InvalidDataException("Неожиданный адрес загрузки обновления.");
            var size = asset.GetProperty("size").GetInt64();
            if (size is <= 0 or > MaxBytes) throw new InvalidDataException("Недопустимый размер обновления.");
            if (!asset.TryGetProperty("digest",out var field) || field.GetString() is not string digest ||
                !Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
                throw new InvalidDataException("GitHub не предоставил SHA-256 для проверки обновления.");
            return new Release(version,new Uri(url),size,digest[7..],installed);
        }
        throw new InvalidDataException("В выпуске пока нет подходящего файла. Повторите проверку позже.");
    }

    internal static async Task<Release?> Latest(bool installed, CancellationToken ct)
    {
        var url = $"https://api.github.com/repos/{Repository}/releases/latest";
        using var response = await Http.GetAsync(url, ct).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new IOException("GitHub ограничил запросы. Повторите проверку позже.");
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false), Current, installed);
    }

    internal static bool AllowedRedirect(Uri url) => url.IsAbsoluteUri && url.Scheme=="https" &&
        url.IsDefaultPort && url.UserInfo.Length==0 &&
        url.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github.com";

    internal async Task Download(string file, IProgress<int> progress, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        var token = deadline.Token;
        var url = Url;
        for (int i=0;i<5;i++)
        {
            using var response = await Http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if ((int)response.StatusCode is >=300 and <400)
            {
                if (response.Headers.Location is not Uri next || !AllowedRedirect(next))
                    throw new InvalidDataException("GitHub вернул недопустимое перенаправление.");
                url = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using var dest = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
            await CopyVerified(source,dest,progress,token).ConfigureAwait(false);
            return;
        }
        throw new IOException("Слишком много перенаправлений при загрузке.");
    }

    internal async Task CopyVerified(Stream source, Stream dest, IProgress<int>? progress, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        long received = 0;
        int previous = 0;
        while (true)
        {
            int n = await source.ReadAsync(buffer,ct).ConfigureAwait(false);
            if (n==0) break;
            received += n;
            if (received>Size) throw new InvalidDataException("Размер файла превышает указанный GitHub.");
            hash.AppendData(buffer,0,n);
            await dest.WriteAsync(buffer.AsMemory(0,n),ct).ConfigureAwait(false);
            int percent = (int)(received*100/Size);
            if (percent!=previous) progress?.Report(previous=percent);
        }
        if (received!=Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Проверка SHA-256 не пройдена. Обновление отменено.");
    }
}
