using NAudio.Wave;

readonly record struct PlaybackState(double Position,double Duration,bool Estimated,bool Loading,bool Paused);

sealed class Playback
{
    readonly string[] parts;
    readonly double[] lengths;
    readonly bool[] measured;
    readonly object gate=new();
    int index,revision;
    double offset;
    bool paused, loading=true;

    public Playback(string text, int rate)
    {
        parts=Speech.Parts(text).ToArray();
        lengths=parts.Select(s=>Math.Max(1,s.Length/(14.0*(1+rate/100.0)))).ToArray();
        measured=new bool[parts.Length];
    }

    public PlaybackState State
    {
        get
        {
            lock(gate)
                return new(lengths.Take(index).Sum()+offset,lengths.Sum(),measured.Contains(false),loading,paused);
        }
    }

    public void TogglePause() { lock(gate) paused=!paused; }

    public void Seek(double seconds)
    {
        lock(gate)
        {
            if (parts.Length==0) return;
            seconds=Math.Clamp(seconds,0,Math.Max(0,lengths.Sum()-.05));
            index=0;
            while(index+1<parts.Length && seconds>=lengths[index]) seconds-=lengths[index++];
            offset=seconds;
            revision++;
            loading=true;
        }
    }

    internal void Measure(int part, double length)
    {
        lock(gate)
        {
            if (index==part && !measured[part]) offset=offset/lengths[part]*length;
            lengths[part]=length;
            measured[part]=true;
        }
    }

    public async Task Run(Options options, CancellationToken token, Action started, AudioCache cache)
    {
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(token);
        var ct=lifetime.Token;
        var pending=new Dictionary<int,Task<byte[]>>();
        bool reported=false;
        async Task<byte[]> Fetch(int part)
        {
            if (cache.Find(part) is { } data) return data;
            var bytes=await Speech.Fetch(parts[part],options,ct);
            ct.ThrowIfCancellationRequested();
            cache.Add(part,bytes);
            return bytes;
        }
        Task<byte[]> Get(int part)
        {
            if(!pending.TryGetValue(part,out var task)) pending.Add(part,task=Fetch(part));
            return task;
        }
        try
        {
            while(true)
            {
                ct.ThrowIfCancellationRequested();
                int current, stamp;
                lock(gate) { current=index; stamp=revision; loading=true; }
                if(current>=parts.Length) return;
                var request=Get(current);
                var bytes=await request;
                ct.ThrowIfCancellationRequested();
                lock(gate) if(stamp!=revision) continue;
                if(!reported) { started(); reported=true; }
                // Keep only the current and adjacent requests, in addition to the bounded history cache.
                foreach(int old in pending.Keys.Where(k=>Math.Abs(k-current)>1).ToArray())
                {
                    Observe(pending[old]);
                    pending.Remove(old);
                }
                if(current+1<parts.Length) _=Get(current+1);
                using var input=new MemoryStream(bytes);
                using var reader=new Mp3FileReader(input);
                Measure(current,reader.TotalTime.TotalSeconds);
                lock(gate)
                {
                    if(stamp!=revision) continue;
                    reader.CurrentTime=TimeSpan.FromSeconds(offset);
                    loading=false;
                }
                using var channel=new WaveChannel32(reader) { Volume=options.Volume/100f,PadWithZeroes=false };
                using var output=new WaveOutEvent { DesiredLatency=120 };
                var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                output.PlaybackStopped+=(_,e)=>{
                    if(e.Exception!=null) done.TrySetException(e.Exception);
                    else done.TrySetResult();
                };
                double start=reader.CurrentTime.TotalSeconds;
                output.Init(channel);
                bool playing=false;
                try
                {
                    while(!done.Task.IsCompleted)
                    {
                        ct.ThrowIfCancellationRequested();
                        bool hold;
                        lock(gate)
                        {
                            if(revision!=stamp) break;
                            hold=paused;
                            if(playing) offset=Math.Min(lengths[current],start+output.GetPosition()/(double)channel.WaveFormat.AverageBytesPerSecond);
                        }
                        if(playing && hold) { output.Pause(); playing=false; }
                        else if(!playing && !hold) { output.Play(); playing=true; }
                        await Task.WhenAny(done.Task,Task.Delay(60,ct));
                    }
                }
                finally
                {
                    if(output.PlaybackState!=NAudio.Wave.PlaybackState.Stopped) output.Stop();
                }
                if(done.Task.IsCompleted) await done.Task;
                lock(gate)
                {
                    if(stamp!=revision) continue;
                    index++;
                    offset=0;
                }
            }
        }
        finally
        {
            lifetime.Cancel();
            foreach(var task in pending.Values) Observe(task);
        }
    }

    // A seek or stop can abandon a prefetched request before it completes.
    static void Observe(Task task) => _=task.ContinueWith(t=>{ _=t.Exception; },
        CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted,TaskScheduler.Default);
}
