using System.Text.RegularExpressions;
using System.Net.Sockets;
using ScreenReader.Edge;
using ScreenReader.Speech;
using Markdig;


record Options(string Voice = "ru-RU-SvetlanaNeural", int Rate = 0, int Pitch = 0,
    int Volume = 90, bool SkipLinks = false, string Rules = "",
    Keys Read = Keys.Control | Keys.Alt | Keys.R,
    Keys Selection = Keys.Control | Keys.Alt | Keys.S,
    Keys Stop = Keys.Control | Keys.Alt | Keys.X,
    ThemeMode Theme = ThemeMode.System, bool ShowWidget = true,
    bool DoubleRead = false, bool DoubleSelection = false, bool DoubleStop = false,
    bool HotkeysEnabled = true, bool CleanMarkdown = true, string? UiLanguage = null)
{
    static readonly MarkdownPipeline Pipeline=new MarkdownPipelineBuilder()
        .DisableHtml().UsePipeTables().UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
        .Build();
    public bool[] Doubles() => [DoubleRead, DoubleSelection, DoubleStop];
    public Keys[] Shortcuts() => [Read, Selection, Stop];

    public string Prepare(string input)
    {
        if (input.Length > 200000) throw new Exception(Ui.TextLimit);
        var text = Regex.Replace(input, @"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]", " ");
        if (CleanMarkdown)
            text = Markdown.ToPlainText(text, Pipeline);
        if (SkipLinks) text = Regex.Replace(text, @"(?i)\b(?:https?://|www\.)\S+", " ");
        int number = 0;
        foreach (var line in Rules.Split('\n'))
        {
            number++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var pair = line.Split("=>", 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || pair[0].Length == 0)
                throw new Exception(Ui.RuleError(number));
            var matches = text.AsSpan().Count(pair[0]);
            if (text.Length + (long)matches * (pair[1].Length - pair[0].Length) > 200000)
                throw new Exception(Ui.ResultLimit);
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
            return Ui.DnsError;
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
        if (audio.Length==0) throw new IOException(Ui.NoAudio);
        return audio.ToArray();
    }
}
