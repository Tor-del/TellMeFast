using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

sealed class AudioCache
{
    readonly Dictionary<int,byte[]> chunks = [];
    int size;
    public void Add(int index, byte[] bytes)
    {
        lock(chunks)
        {
            if (size+bytes.Length<=2_000_000 && chunks.TryAdd(index,bytes)) size+=bytes.Length;
        }
    }
    public byte[]? Find(int index) { lock(chunks) return chunks.GetValueOrDefault(index); }

    public async Task<byte[]> Get(int index, string part, Options options, CancellationToken token)
    {
        if (Find(index) is { } data) return data;
        var bytes=await Speech.Fetch(part,options,token);
        token.ThrowIfCancellationRequested();
        Add(index,bytes);
        return bytes;
    }
}

sealed record Recent(string Text, string Voice, int Rate, int Pitch, DateTimeOffset When, string? OriginalText=null)
{
    public static Recent FromInput(string raw, Options options) =>
        new(options.Prepare(raw),options.Voice,options.Rate,options.Pitch,DateTimeOffset.Now,raw);

    [JsonIgnore] public AudioCache Cache { get; } = new();
    [JsonIgnore] public string CopyText => OriginalText ?? Text;
    [JsonIgnore] public string CopyHint => OriginalText==null ? Ui.CopyProcessed : Ui.CopyOriginal;
    [JsonIgnore] public string Caption => $"{When.ToLocalTime():dd.MM · HH:mm}     {Voice}";
    [JsonIgnore] public string Preview => Text[..Math.Min(240,Text.Length)].Replace('\r',' ').Replace('\n',' ');
    public Options VoiceSettings(int volume) => new(Voice, Rate, Pitch, volume);
}

sealed class RecentHistory
{
    const int Limit=20;
    readonly string file;
    public ObservableCollection<Recent> Items { get; } = [];
    public string? Warning { get; private set; }
    public RecentHistory(string path)
    {
        file=path;
        if(!File.Exists(path)) return;
        try
        {
            var data=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
            foreach(var entry in (JsonSerializer.Deserialize<Recent[]>(data)??[]).Take(Limit))
                Items.Add(entry);
        }
        catch(Exception) { Warning=Ui.HistoryError; }
    }
    public void Add(Recent entry)
    {
        Items.Insert(0,entry);
        while(Items.Count>Limit) Items.RemoveAt(Items.Count-1);
        Save();
    }
    public void Remove(Recent? item)
    {
        if(item==null) Items.Clear(); else Items.Remove(item);
        Save();
    }
    void Save()
    {
        try
        {
            if(Items.Count==0)
            {
                File.Delete(file);
                File.Delete(file+".tmp");
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var data=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(Items),null,DataProtectionScope.CurrentUser);
                File.WriteAllBytes(file+".tmp",data);
                File.Move(file+".tmp",file,true);
            }
            Warning=null;
        }
        catch(Exception) { Warning=Ui.HistorySaveError; }
    }
}
