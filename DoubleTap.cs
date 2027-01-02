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
// selection before the second press. Caps Lock must not toggle on a shortcut.
sealed class SpecialKeys : IDisposable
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
    bool down,swallowed,capsDown,capsSwallowed;
    nint hook,origin;
    uint first;
    byte scan;
    public Func<bool>? Capturing { get; set; }
    public HashSet<Keys> Bindings { get; private set; }=[];

    public SpecialKeys(nint target)
    {
        this.target=target;
        callback=Handle;
        timer.Tick+=(_,_)=>Flush();
    }

    public void Configure(HashSet<Keys> bindings)
    {
        if (bindings.Count>0 && hook==0)
        {
            hook=SetWindowsHookExW(13,callback,GetModuleHandleW(0),0);
            if(hook==0) throw new InvalidOperationException($"Не удалось включить обработку специальных клавиш ({Marshal.GetLastWin32Error()}).");
        }
        Bindings=bindings;
        timer.Stop();
        if(bindings.Count==0 && hook!=0)
        {
            UnhookWindowsHookEx(hook);
            hook=0;
            down=swallowed=capsDown=capsSwallowed=false;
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
    bool CapsLock(bool up)
    {
        if(up)
        {
            capsDown=false;
            bool consume=capsSwallowed;
            capsSwallowed=false;
            return consume;
        }
        if(capsDown) return capsSwallowed;
        capsDown=true;
        if(Held(Keys.LWin) || Held(Keys.RWin) || Capturing?.Invoke()==true) return false;
        var key=Keys.CapsLock;
        if(Held(Keys.ControlKey)) key|=Keys.Control;
        if(Held(Keys.Menu)) key|=Keys.Alt;
        if(Held(Keys.ShiftKey)) key|=Keys.Shift;
        capsSwallowed=Bindings.Contains(key) && PostMessageW(target,MessageId,(int)key,GetForegroundWindow());
        return capsSwallowed;
    }

    nint Handle(int code,nint message,nint data)
    {
        if(code==0 && (Marshal.ReadInt32(data,8)&0x10)==0)
        {
            bool up=message is 0x101 or 0x105;
            var key=(Keys)Marshal.ReadInt32(data);
            if(key!=Keys.Oemtilde)
            {
                if(!up && timer.Enabled) Flush();
                if(key==Keys.CapsLock && CapsLock(up)) return 1;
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
                if(Bindings.Contains(Keys.Oemtilde) && Capturing?.Invoke()!=true && !Held(Keys.ControlKey) && !Held(Keys.ShiftKey) &&
                    !Held(Keys.Menu) && !Held(Keys.LWin) && !Held(Keys.RWin))
                {
                    swallowed=true;
                    uint now=unchecked((uint)Marshal.ReadInt32(data,12));
                    var window=GetForegroundWindow();
                    if(timer.Enabled && DoubleTap.Matches(first,now,origin,window))
                    {
                        timer.Stop();
                        PostMessageW(target,MessageId,(int)key,window);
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
        Configure([]);
        timer.Dispose();
    }
}
