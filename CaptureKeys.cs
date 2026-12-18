using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Timer=System.Windows.Forms.Timer;

partial class App {
    delegate void ForegroundCallback(IntPtr registration,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr mod,ForegroundCallback cb,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr registration);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int length);
    [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr handle,uint flags,StringBuilder value,ref int size);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    ForegroundCallback foregroundCallback;
    readonly Timer settle=new(){Interval=180};
    IntPtr focusTarget;
    volatile string focusStatus="메이플 전환 대기";
    volatile string primaryStatus="아직 입력 없음";
    volatile string backupStatus="아직 입력 없음";
    volatile string protocolStatus="아직 요청 없음";
    int primaryError;
    static string Stamp(string s)=>DateTime.Now.ToString("HH:mm:ss")+"  "+s;
    internal static bool MapleName(string file,string cls)=>
        string.Equals(cls,"MapleStoryClass",StringComparison.OrdinalIgnoreCase)||
        string.Equals(file,"MapleStory.exe",StringComparison.OrdinalIgnoreCase)||
        string.Equals(file,"MapleStory64.exe",StringComparison.OrdinalIgnoreCase);
    static bool IsMaple(IntPtr window){
        if(window==0)return false;
        var cls=new StringBuilder(96);
        GetClassName(window,cls,cls.Capacity);
        if(MapleName("",cls.ToString()))return true;
        GetWindowThreadProcessId(window,out uint pid);
        if(pid==0||pid==Environment.ProcessId)return false;
        var process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(process==0)return false;
        try{
            int length=1024;
            var path=new StringBuilder(length);
            return QueryFullProcessImageName(process,0,path,ref length)&&MapleName(Path.GetFileName(path.ToString()),"");
        }finally{CloseHandle(process);}
    }
    // Out-of-context foreground notifications. Never run process lookups inside the key callback.
    internal Func<IntPtr,bool> GameWindow=IsMaple;
    void WatchFocus(){
        foregroundCallback=(_,_,hwnd,_,_,_,_)=>{
            if(!quitting&&hwnd!=0)QueueFocus(hwnd);
        };
        settle.Tick+=(_,_)=>{
            settle.Stop();
            if(quitting||focusTarget!=GetForegroundWindow()||!GameWindow(focusTarget))return;
            RefreshShortcut();
        };
        var subscription=SetWinEventHook(3,3,0,foregroundCallback,0,0,0);
        if(subscription==0)focusStatus="포커스 알림 실패 "+Marshal.GetLastWin32Error();
        else focusRegistration=subscription;
        QueueFocus(GetForegroundWindow());
    }
    IntPtr focusRegistration;
    void QueueFocus(IntPtr hwnd){
        if(hwnd==focusTarget)return;
        focusTarget=hwnd;settle.Stop();settle.Start();
    }
    void EndWatch(){
        if(focusRegistration!=0)UnhookWinEvent(focusRegistration);
        settle.Dispose();
    }
    void KeyReport(){
        var summary=$"CaptureFlow {Version}  ·  {(GameCompatibility.IsElevated?"관리자":"일반")}\r\n"+
            $"메이플 포커스    {focusStatus}\r\n"+
            $"Win + Shift + S    {primaryStatus}\r\n"+
            $"Ctrl + Shift + F11    {backupStatus}\r\n"+
            $"MS-SCREENCLIP    {protocolStatus}\r\n"+
            $"기본 키 등록    {(primary?"성공":"Windows 등록 거절 "+primaryError+" (키보드 훅 사용)")}\r\n"+
            $"최근 선택 창    {lastCapture}";
        using var f=new Form{Text="단축키 진단",ClientSize=new Size(542,386),StartPosition=FormStartPosition.CenterScreen,MinimumSize=new Size(490,290),Padding=new Padding(20)};
        FlowUI.Style(f);
        var text=new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,Text=summary.Replace("\r\n","\r\n\r\n"),BorderStyle=BorderStyle.None,BackColor=FlowUI.Base,ForeColor=FlowUI.Ink,ScrollBars=ScrollBars.Vertical};
        var foot=new Panel{Height=44,Dock=DockStyle.Bottom};
        var copy=new FlowAction{Text="진단 복사",Width=122,Dock=DockStyle.Right,BackColor=FlowUI.Mint};
        copy.Click+=(_,_)=>Safe(()=>{Clipboard.SetText(summary);copy.Text="복사 완료";});
        var close=new FlowAction{Text="닫기",Width=90,Dock=DockStyle.Right,DialogResult=DialogResult.Cancel};
        f.CancelButton=close;foot.Controls.Add(close);foot.Controls.Add(copy);
        f.Controls.Add(text);f.Controls.Add(foot);f.ShowDialog();
    }
    internal static bool IsCaptureKey(int vk,int scan)=>vk==0x53||(vk==0xE5&&scan==0x1F);
}
