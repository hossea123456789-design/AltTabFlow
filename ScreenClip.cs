using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Security.Principal;

// Register only this app's capability. Windows owns the actual user's choice.
static class ScreenClip {
    internal const string Id="CaptureFlow.ScreenClip";
    internal const string Cap=@"Software\CaptureFlow\Capabilities";
    internal const string Class=@"Software\Classes\"+Id;
    const string Apps=@"Software\RegisteredApplications";
    [DllImport("shell32.dll")]static extern void SHChangeNotify(uint change,uint flags,IntPtr first,IntPtr second);
    internal static bool Valid(string[] args)=>args.Length==2&&args[0]=="--screenclip"&&
        args[1].StartsWith("ms-screenclip:",StringComparison.OrdinalIgnoreCase);
    public static void Offer(){
        if(MessageBox.Show("Windows 기본 앱 목록에 CaptureFlow를 추가하고 설정을 엽니다.\n\nMS-SCREENCLIP 항목을 CaptureFlow로 바꾸면 다른 앱에서 요청하는 캡처에도 영향을 줄 수 있습니다. 이 경로는 영역 선택만 지원합니다. 원래대로 돌아가려면 Windows 캡처 도구를 선택하세요.\n\n설정을 열까요?",
            "Windows 기본 캡처 앱",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes)return;
        Register();
        App.Launch(OperatingSystem.IsWindowsVersionAtLeast(10,0,22621)?
            "ms-settings:defaultapps?registeredAppUser=CaptureFlow":"ms-settings:defaultapps");
    }
    internal static void Register(){
        string exe=Environment.ProcessPath;
        using(var prog=Registry.CurrentUser.CreateSubKey(Class)){
            prog.SetValue("","CaptureFlow");prog.SetValue("URL Protocol","");
            using var icon=prog.CreateSubKey("DefaultIcon");icon.SetValue("",$"\"{exe}\",0");
            using var command=prog.CreateSubKey(@"shell\open\command");
            command.SetValue("",$"\"{exe}\" --screenclip \"%1\"");
        }
        using(var cap=Registry.CurrentUser.CreateSubKey(Cap)){
            cap.SetValue("ApplicationName","CaptureFlow");
            cap.SetValue("ApplicationDescription","화면에서 영역을 직접 선택하고 복사합니다.");
            cap.SetValue("ApplicationIcon",$"\"{exe}\",0");
            using var urls=cap.CreateSubKey("URLAssociations");urls.SetValue("ms-screenclip",Id);
        }
        using var apps=Registry.CurrentUser.CreateSubKey(Apps);apps.SetValue("CaptureFlow",Cap);
        SHChangeNotify(0x8000000,0,0,0);
    }
    public static void Remove(){
        using var apps=Registry.CurrentUser.OpenSubKey(Apps,true);
        if(!Equals(apps?.GetValue("CaptureFlow"),Cap))return;
        apps.DeleteValue("CaptureFlow",false);
        Registry.CurrentUser.DeleteSubKeyTree(Cap,false);
        Registry.CurrentUser.DeleteSubKeyTree(Class,false);
        SHChangeNotify(0x8000000,0,0,0);
    }
    public static string EventName {
        get{using var id=WindowsIdentity.GetCurrent();return @"Local\CaptureFlow.ScreenClip."+id.User.Value;}
    }
    public static bool Forward(){
        for(int i=0;i<12;i++){
            try{using var target=EventWaitHandle.OpenExisting(EventName);return target.Set();}
            catch(WaitHandleCannotBeOpenedException){Thread.Sleep(50);}
            catch(UnauthorizedAccessException){return false;}
        }
        return false;
    }
}
partial class App {
    EventWaitHandle requestClip;
    RegisteredWaitHandle clipWatch;
    void ListenScreenClip(){
        try{
            requestClip=new EventWaitHandle(false,EventResetMode.AutoReset,ScreenClip.EventName);
            clipWatch=ThreadPool.RegisterWaitForSingleObject(requestClip,(_,_)=>{
                if(quitting)return;
                try{dispatch.BeginInvoke((Action)OpenScreenClip);}
                catch(InvalidOperationException){}
            },null,Timeout.Infinite,false);
        }catch(Exception e) when(e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException){
            protocolStatus="요청 전달 연결 실패";
        }
    }
    void StopScreenClip(){clipWatch?.Unregister(null);requestClip?.Dispose();}
    // URI data never controls mode, output, destination, or an existing recording.
    void OpenScreenClip(){
        if(quitting)return;
        protocolStatus=Stamp("Windows 요청 수신");
        if(picker!=null||recorder!=null||starting)return;
        pressed=0;
        Start(false);
    }
    // A non-elevated shell may not be able to signal an elevated instance.
    // Keep this invocation interactive and independent of the other instance.
    static int StandaloneClip(){
        Opt=Options.Load();
        using var sel=new Selector(false){AllowVideo=false};
        sel.ShowDialog();
        using var image=sel.Result;
        if(image!=null)Copy(image);
        return 0;
    }
}
