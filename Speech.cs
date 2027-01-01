using System.Text.RegularExpressions;
using System.Net.Sockets;
using ScreenReader.Edge;
using ScreenReader.Speech;
using NAudio.Wave;

record Options(string Voice = "ru-RU-SvetlanaNeural", int Rate = 0, int Pitch = 0,
    int Volume = 90, bool SkipLinks = false, string Rules = "",
    Keys Read = Keys.Control | Keys.Alt | Keys.R,
    Keys Selection = Keys.Control | Keys.Alt | Keys.S,
    Keys Stop = Keys.Control | Keys.Alt | Keys.X)
{
    public Keys[] Shortcuts() => [Read, Selection, Stop];

    public string Prepare(string input)
    {
        if (input.Length > 200000) throw new Exception("Скопируйте фрагмент до 200 000 символов.");
        var text = Regex.Replace(input, @"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]", " ");
        if (SkipLinks) text = Regex.Replace(text, @"(?i)\b(?:https?://|www\.)\S+", " ");
        int number = 0;
        foreach (var line in Rules.Split('\n'))
        {
            number++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var pair = line.Split("=>", 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || pair[0].Length == 0)
                throw new Exception($"Правило в строке {number} должно иметь вид «текст => замена».");
            var matches = text.AsSpan().Count(pair[0]);
            if (text.Length + (long)matches * (pair[1].Length - pair[0].Length) > 200000)
                throw new Exception("После замен текст превышает 200 000 символов.");
            text = text.Replace(pair[0], pair[1], StringComparison.Ordinal);
        }
        return text.Trim();
    }
}

static class Speech
{
    static readonly EdgeSpeechClient Client = new();
    public static string Describe(Exception e)
    {
        if (e.GetBaseException() is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData })
            return "DNS не смог определить адрес Edge TTS.";
        return EdgeSpeechClient.DescribeFailure(e);
    }

    public static async Task<string[]> Voices() =>
        (await Client.GetVoicesAsync(CancellationToken.None)).Select(v => v.ShortName)
        .OrderByDescending(s => s.StartsWith("ru-")).ThenBy(s => s).ToArray();

    public static IEnumerable<string> Parts(string text)
    {
        for (int start = 0; start < text.Length;)
        {
            int length = Math.Min(start == 0 ? 420 : 1200, text.Length - start);
            if (start + length < text.Length)
            {
                var span = text.AsSpan(start, length);
                int cut = span.LastIndexOfAny(".!?\n".AsSpan());
                if (cut < length / 3) cut = span.LastIndexOf(' ');
                if (cut >= length / 3) length = cut + 1;
                if (char.IsHighSurrogate(text[start + length - 1])) length--;
            }
            var part = text.Substring(start, length);
            if (!string.IsNullOrWhiteSpace(part)) yield return part;
            start += length;
        }
    }


    internal static async Task<byte[]> Fetch(string part, Options o, CancellationToken token)
    {
        var request = new SpeechRequest(part, o.Voice, string.Join("-",o.Voice.Split('-')[..2]), o.Rate, o.Pitch);
        using var audio = new MemoryStream();
        await foreach (var packet in Client.StreamAsync(request, token))
            audio.Write(packet);
        if (audio.Length==0) throw new IOException("Edge TTS не вернул звук.");
        return audio.ToArray();
    }

    public static async Task Play(byte[] audio, int volume, CancellationToken ct)
    {
        using var stream = new MemoryStream(audio);
        using var reader = new Mp3FileReader(stream);
        using var output = new WaveOutEvent { DesiredLatency = 120 };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, e) => {
            if (e.Exception != null) done.TrySetException(e.Exception);
            else done.TrySetResult();
        };
        output.Init(new WaveChannel32(reader) { Volume = volume / 100f, PadWithZeroes = false });
        ct.ThrowIfCancellationRequested();
        output.Play();
        using var registration = ct.Register(output.Stop);
        await done.Task;
        ct.ThrowIfCancellationRequested();
    }


    public static async Task Read(string text, Options o, CancellationToken ct, Action started, AudioCache cache)
    {
        using var parts = Parts(text).GetEnumerator();
        if (!parts.MoveNext()) return;
        async Task<byte[]> Next(string part, int index)
        {
            if (cache.Find(index) is { } bytes) return bytes;
            var data = await Fetch(part,o,ct);
            ct.ThrowIfCancellationRequested();
            cache.Add(index,data);
            return data;
        }
        int i=0;
        var pending=Next(parts.Current,i);
        while(true)
        {
            var bytes=await pending;
            ct.ThrowIfCancellationRequested();
            if(i==0) started();
            bool more=parts.MoveNext();
            if(more) pending=Next(parts.Current,++i);
            await Play(bytes,o.Volume,ct);
            if(!more) break;
        }
    }
}
