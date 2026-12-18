using System.Runtime.InteropServices;
using System.Security.Principal;
using Timer=System.Windows.Forms.Timer;

partial class App {
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    string lastCapture="아직 입력 없음";
    static string SignalName(string token)=>@"Local\CaptureFlow.TakeOver."+token;
    static bool AcceptTakeover(string[] args,Mutex mutex){
        if(args.Length!=4||args[0]!="--background"||args[1]!="--takeover"||
            !Guid.TryParseExact(args[2],"N",out _)||!GameCompatibility.IsElevated)return false;
        using var id=WindowsIdentity.GetCurrent();
        if(args[3]!=id.User?.Value)return false;
        try{
            using var request=EventWaitHandle.OpenExisting(SignalName(args[2]));
            return GameCompatibility.TakeOver(mutex,()=>request.Set());
        }catch(WaitHandleCannotBeOpenedException){return false;}
    }
    bool HasWork=>starting||delayed>0||picker!=null||recorder!=null||Application.OpenForms.OfType<Editor>().Any();
    void GameRestart(){
        if(HasWork){Warn("편집이나 녹화를 마친 후 관리자 모드로 전환하세요.");return;}
        var token=Guid.NewGuid().ToString("N");
        var signal=new EventWaitHandle(false,EventResetMode.ManualReset,SignalName(token));
        var timer=new Timer{Interval=100};
        int ticks=0;
        timer.Tick+=(_,_)=>{
            bool accepted=signal.WaitOne(0);
            if(!accepted&&++ticks<150)return;
            timer.Dispose();signal.Dispose();
            if(accepted&&!quitting&&!HasWork)Quit(true);
        };
        GameCompatibility.RequestElevatedRestart(settings,token);
        timer.Start();
    }
    void BringPicker(Selector sel){
        if(sel!=picker||sel.IsDisposed||!sel.Visible)return;
        SetWindowPos(sel.Handle,-1,0,0,0,0,0x53);
        if(GetForegroundWindow()!=sel.Handle)SetForegroundWindow(sel.Handle);
        lastCapture=DateTime.Now.ToString("HH:mm:ss")+(GetForegroundWindow()==sel.Handle?"  ·  선택 창 활성":"  ·  포커스 요청 실패");
    }
    void RaisePicker(Selector sel){
        BringPicker(sel);
        var timer=new Timer{Interval=80};
        int count=0;
        timer.Tick+=(_,_)=>{
            if(sel!=picker||sel.IsDisposed||!sel.Visible||++count>3){timer.Dispose();return;}
            if(!sel.Capture)BringPicker(sel);
        };
        sel.FormClosed+=(_,_)=>timer.Dispose();timer.Start();
    }
}
