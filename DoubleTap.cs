using System.Runtime.InteropServices;

sealed class DoubleTap
{
    public const int Interval=400;
    public static bool Matches(uint start,uint end,nint origin,nint target) =>
        origin==target && unchecked(end-start)<=Interval;
    Keys pending;
    uint first;
    nint window;

    public bool Tap(Keys key, uint time, nint target)
    {
        if (pending==key && Matches(first,time,window,target))
        {
            Reset();
            return true;
        }
        pending=key;
        first=time;
        window=target;
        return false;
    }

    public void Reset() => pending=Keys.None;
}

// Delay the bare Ё key only. Letting it through immediately would replace a
// selection before the second press. Other bindings use RegisterHotKey.
sealed class TildeShortcut : IDisposable
{
    public const int MessageId=0x8002;
    delegate nint KeyboardProc(int code,nint message,nint data);
    [DllImport("user32.dll",SetLastError=true)] static extern nint SetWindowsHookExW(int type,KeyboardProc callback,nint module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook,int code,nint message,nint data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(Keys key);
    [DllImport("kernel32.dll")] static extern nint GetModuleHandleW(nint name);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint hwnd,int message,nint wParam,nint lParam);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,nuint extra);

    readonly KeyboardProc callback;
    readonly nint target;
    readonly System.Windows.Forms.Timer timer=new() { Interval=DoubleTap.Interval };
    bool down,swallowed;
    nint hook,origin;
    uint first;
    byte scan;
    public Func<bool>? Capturing { get; set; }
    public bool Enabled => hook!=0;

    public TildeShortcut(nint target)
    {
        this.target=target;
        callback=Handle;
        timer.Tick+=(_,_)=>Flush();
    }

    public void Configure(bool enable)
    {
        if (Enabled==enable) return;
        if (enable)
        {
            hook=SetWindowsHookExW(13,callback,GetModuleHandleW(0),0);
            if(hook==0) throw new InvalidOperationException($"Не удалось включить двойное нажатие ~ / Ё ({Marshal.GetLastWin32Error()}).");
        }
        else
        {
            timer.Stop();
            UnhookWindowsHookEx(hook);
            hook=0;
            down=swallowed=false;
        }
    }

    void Flush()
    {
        if(!timer.Enabled) return;
        timer.Stop();
        if(origin==0 || origin!=GetForegroundWindow() || Capturing?.Invoke()==true) return;
        keybd_event((byte)Keys.Oemtilde,scan,0,0);
        keybd_event((byte)Keys.Oemtilde,scan,2,0);
    }

    static bool Held(Keys key)=>GetAsyncKeyState(key)<0;
    nint Handle(int code,nint message,nint data)
    {
        if(code==0 && (Marshal.ReadInt32(data,8)&0x10)==0)
        {
            bool up=message is 0x101 or 0x105;
            if((Keys)Marshal.ReadInt32(data)!=Keys.Oemtilde)
            {
                if(!up && timer.Enabled) Flush();
            }
            else if(up)
            {
                down=false;
                if(swallowed) { swallowed=false; return 1; }
            }
            else if(down)
            {
                if(swallowed) return 1;
            }
            else
            {
                down=true;
                if(Capturing?.Invoke()!=true && !Held(Keys.ControlKey) && !Held(Keys.ShiftKey) &&
                    !Held(Keys.Menu) && !Held(Keys.LWin) && !Held(Keys.RWin))
                {
                    swallowed=true;
                    uint now=unchecked((uint)Marshal.ReadInt32(data,12));
                    var window=GetForegroundWindow();
                    if(timer.Enabled && DoubleTap.Matches(first,now,origin,window))
                    {
                        timer.Stop();
                        PostMessageW(target,MessageId,0,window);
                    }
                    else
                    {
                        Flush();
                        first=now;
                        origin=window;
                        scan=(byte)Marshal.ReadInt32(data,4);
                        timer.Start();
                    }
                    return 1;
                }
            }
        }
        return CallNextHookEx(hook,code,message,data);
    }

    public void Dispose()
    {
        Configure(false);
        timer.Dispose();
    }
}
