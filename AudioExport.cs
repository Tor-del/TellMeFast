static class AudioExport
{
    public static async Task Save(Recent entry, string path, IProgress<int> progress, CancellationToken token)
    {
        var parts=Speech.Parts(entry.Text).ToArray();
        if(parts.Length==0) throw new InvalidDataException(Ui.NoAudio);
        var options=entry.VoiceSettings(100);
        // Keep the destination intact until every fragment has been written.
        string temp=Path.Combine(Path.GetDirectoryName(path)!,Path.GetRandomFileName());
        var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        try
        {
            using(output)
            {
                for(int i=0;i<parts.Length;i++)
                {
                    token.ThrowIfCancellationRequested();
                    var audio=await entry.Cache.Get(i,parts[i],options,token);
                    // Edge streams MP3 frames with the same format for every part.
                    await output.WriteAsync(audio,token);
                    progress.Report((i+1)*100/parts.Length);
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,path,true);
        }
        finally { File.Delete(temp); }
    }
}
