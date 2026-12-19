using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;
using System.Xml.Linq;




// One-time elevated task installation for the SAME interactive Windows user.
// A SYSTEM/service task is incorrect: it cannot display the switcher in the
// user's desktop session. Task Scheduler COM with InteractiveToken/Highest does.
internal static class ElevatedStartup
{
    internal static string TaskName(string sid)=>"CaptureFlow.Elevated."+sid.Replace('-','_');
    internal static bool UseRegistryRun(bool start,bool elevated)=>start&&!elevated;
    internal static bool UseElevatedTask(bool start,bool elevated)=>start&&elevated;
    internal static string LaunchArguments=>"--background";
    // A highest-privilege task must NOT point at a user-writable Downloads,
    // Desktop or AppData executable. Install the user-approved candidate
    // into the admin-protected Program Files folder first.
    internal static string ProtectedInstallPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "CaptureFlow",CurrentSid,"CaptureFlow.exe");
    static string CurrentSid {
        get{using var id=WindowsIdentity.GetCurrent();return id.User?.Value??throw new InvalidOperationException("사용자 계정을 확인할 수 없습니다.");}
    }
    internal const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal record State(bool Exists,bool Ready,string Problem,bool Unknown=false);
    internal static bool ValidTask(string xml,string path,string sid,string user){
        var root=XElement.Parse(xml);
        XNamespace n=root.Name.Namespace;
        var principals=root.Element(n+"Principals")?.Elements(n+"Principal").ToArray();
        if(principals?.Length!=1||root.Element(n+"Triggers")?.Elements().Count()!=1||
            root.Element(n+"Actions")?.Elements().Count()!=1)return false;
        var principal=principals[0];
        var trigger=root.Element(n+"Triggers")?.Elements().SingleOrDefault();
        var action=root.Element(n+"Actions")?.Elements().SingleOrDefault();
        var settings=root.Element(n+"Settings");
        bool Match(XElement e){
            string value=(string)e?.Element(n+"UserId");
            return !string.IsNullOrEmpty(value)&&(value.Equals(sid,StringComparison.OrdinalIgnoreCase)||value.Equals(user,StringComparison.OrdinalIgnoreCase));
        }
        return Match(principal)&&Match(trigger)&&
            (string)principal.Element(n+"RunLevel")=="HighestAvailable"&&
            ((string)principal.Element(n+"LogonType")??"InteractiveToken")=="InteractiveToken"&&
            trigger.Name==n+"LogonTrigger"&&((bool?)trigger.Element(n+"Enabled")??true)&&
            trigger.Element(n+"EndBoundary")==null&&action?.Name==n+"Exec"&&
            string.Equals(((string)action.Element(n+"Command"))?.Trim('"'),path,StringComparison.OrdinalIgnoreCase)&&
            (string)action.Element(n+"Arguments")==LaunchArguments&&
            string.Equals((string)action.Element(n+"WorkingDirectory"),Path.GetDirectoryName(path),StringComparison.OrdinalIgnoreCase)&&
            settings!=null&&((bool?)settings.Element(n+"Enabled")??true)&&
            !((bool?)settings.Element(n+"RunOnlyIfIdle")??false)&&
            !((bool?)settings.Element(n+"RunOnlyIfNetworkAvailable")??false)&&
            (string)settings.Element(n+"ExecutionTimeLimit")=="PT0S"&&
            (bool?)settings.Element(n+"DisallowStartIfOnBatteries")==false&&
            (bool?)settings.Element(n+"StopIfGoingOnBatteries")==false;
    }
    internal static State Inspect(){
        try{
            dynamic folder=OpenService().GetFolder("\\");
            dynamic task;
            try{task=folder.GetTask(TaskName(CurrentSid));}
            catch(Exception e) when((uint)e.HResult==0x80070002u||(uint)e.HResult==0x8004130Fu){
                return new(false,false,"등록 안 됨");
            }
            using var id=WindowsIdentity.GetCurrent();
            var path=ProtectedInstallPath;
            if(!(bool)task.Enabled||!ValidTask((string)task.Xml,path,CurrentSid,id.Name))
                return new(true,false,"작업 설정 복구 필요");
            if(!File.Exists(path))return new(true,false,"실행 파일 복구 필요");
            var installed=FileVersionInfo.GetVersionInfo(path);
            if(installed.ProductName!="CaptureFlow"||
                !Version.TryParse(installed.FileVersion,out var version)||version<Version.Parse(App.Version))
                return new(true,false,"자동 시작 버전 갱신 필요");
            return new(true,true,"관리자 자동 시작 정상");
        }catch(Exception e){return new(false,false,"등록 상태 확인 실패 ("+e.HResult.ToString("X8")+")",true);}
    }
    internal static bool IsInstalled {
        get{var s=Inspect();if(s.Unknown)throw new InvalidOperationException(s.Problem);return s.Exists;}
    }
    internal static bool EnsureLogin(IWin32Window owner){
        var state=Inspect();
        if(state.Unknown)throw new InvalidOperationException(state.Problem);
        if(!state.Ready&&!Configure(owner,true))return false;
        using var key=Registry.CurrentUser.OpenSubKey(RunKey,true);
        key?.DeleteValue("CaptureFlow",false);
        return true;
    }

    private static dynamic OpenService()
    {
        var type=Type.GetTypeFromProgID("Schedule.Service",throwOnError:true)
            ??throw new NotSupportedException("Windows 작업 스케줄러를 사용할 수 없습니다.");
        dynamic service=Activator.CreateInstance(type)!;
        service.Connect();
        return service;
    }

    internal static bool Configure(IWin32Window owner,bool enable,bool uninstall=false)
    {
        if(enable&&string.IsNullOrWhiteSpace(Environment.ProcessPath))
            throw new InvalidOperationException("실행 파일 경로를 확인할 수 없습니다.");
        if(enable&&MessageBox.Show(owner,
            "Windows 로그인 시 CaptureFlow를 관리자 권한으로 자동 실행합니다.\n\n한 번만 UAC 승인이 필요하며, 이후 로그인에서는 관리자 확인창 없이 실행됩니다.\n실행 파일은 보안을 위해 Program Files 보호 폴더에 설치됩니다.\n\n설정하시겠습니까?",
            "관리자 자동 시작 등록",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return false;

        var info=new ProcessStartInfo(Environment.ProcessPath!){
            UseShellExecute=true,Verb="runas",WorkingDirectory=AppContext.BaseDirectory
        };
        info.ArgumentList.Add("--startup-task");
        info.ArgumentList.Add(enable?"install":uninstall?"uninstall":"remove");
        info.ArgumentList.Add(CurrentSid);
        info.ArgumentList.Add(Environment.ProcessPath!);
        try {
            using var child=Process.Start(info)??throw new IOException("관리자 작업 등록 도우미를 실행하지 못했습니다.");
            if(!child.WaitForExit(90000))throw new TimeoutException("등록 응답이 늦어지고 있습니다. 설정을 다시 열어 등록 상태를 확인하세요.");
            if(child.ExitCode!=0)throw new InvalidOperationException("Windows 작업 스케줄러가 요청을 완료하지 못했습니다. 코드: "+child.ExitCode);
            var after=Inspect();
            if(after.Unknown||(enable?!after.Ready:after.Exists))
                throw new InvalidOperationException("자동 시작 확인 실패 · "+after.Problem);
            return true;
        } catch(Win32Exception ex) when(ex.NativeErrorCode==1223){
            return false; // UAC cancelled, leave original startup selection untouched.
        }
    }

    internal static int RunHelper(string[] args)
    {
        if(args.Length!=4||args[0]!="--startup-task"||
           (args[1]!="install"&&args[1]!="remove"&&args[1]!="uninstall"))return 2;
        if(!GameCompatibility.IsElevated)return 3;
        if(!string.Equals(args[2],CurrentSid,StringComparison.OrdinalIgnoreCase)){
            // Do not silently register a different administrative account's task.
            MessageBox.Show("관리자 승인이 현재 로그인한 Windows 계정과 다른 계정으로 이루어졌습니다.\n사용자의 관리자 권한 계정에서만 자동 시작을 설정할 수 있습니다.",
                "CaptureFlow 관리자 자동 시작",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 4;
        }
        try {
            using var identity=WindowsIdentity.GetCurrent();
            var service=OpenService();
            dynamic folder=service.GetFolder("\\");
            string name=TaskName(CurrentSid);
            if(args[1]=="remove"||args[1]=="uninstall") {
                var root=Path.GetDirectoryName(ProtectedInstallPath);
                if(args[1]=="uninstall"&&Directory.Exists(root)){
                    if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0||
                       (Directory.GetParent(root).Attributes&FileAttributes.ReparsePoint)!=0)return 5;
                    foreach(var leaf in new[]{"CaptureFlow.exe","CaptureFlow.exe.bak","CaptureFlow.next.exe","CaptureFlow.Updater.exe"})
                        File.Delete(Path.Combine(root,leaf));
                }
                try{folder.DeleteTask(name,0);}catch(Exception ex)
                    when((uint)ex.HResult==0x80070002u||(uint)ex.HResult==0x8004130Fu){}
                return 0;
            }
            string file=Path.GetFullPath(args[3]);
            if(!string.Equals(file,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)||!File.Exists(file)||!string.Equals(Path.GetFileName(file),"CaptureFlow.exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("유효한 CaptureFlow.exe가 아닙니다.");
            string protectedPath=ProtectedInstallPath;
            var parent=Directory.GetParent(Path.GetDirectoryName(protectedPath)).FullName;
            Directory.CreateDirectory(parent);
            if((File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0)return 5;
            Directory.CreateDirectory(Path.GetDirectoryName(protectedPath)!);
            if(!string.Equals(file,protectedPath,StringComparison.OrdinalIgnoreCase))
                {
                    var dir=Path.GetDirectoryName(protectedPath)!;
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0||
                       (Directory.GetParent(dir)!.Attributes&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("보호 폴더 경로가 올바르지 않습니다.");
                    if(!File.Exists(protectedPath)||!Version.TryParse(FileVersionInfo.GetVersionInfo(protectedPath).FileVersion,out var old)||old<=Version.Parse(FileVersionInfo.GetVersionInfo(file).FileVersion))
                        SafeFiles.Write(protectedPath,output=>{using var input=File.OpenRead(file);input.CopyTo(output);});
                }
            dynamic definition=service.NewTask(0);
            definition.RegistrationInfo.Description="CaptureFlow - Windows 로그인 시 현재 사용자로 관리자 권한 캡처 실행";
            definition.Principal.UserId=identity.Name;
            definition.Principal.LogonType=3;  // TASK_LOGON_INTERACTIVE_TOKEN
            definition.Principal.RunLevel=1;   // TASK_RUNLEVEL_HIGHEST
            dynamic trigger=definition.Triggers.Create(9); // TASK_TRIGGER_LOGON
            trigger.UserId=identity.Name;
            trigger.Enabled=true;
            dynamic action=definition.Actions.Create(0); // TASK_ACTION_EXEC
            action.Path=protectedPath;
            action.Arguments=LaunchArguments;
            action.WorkingDirectory=Path.GetDirectoryName(protectedPath)!;
            definition.Settings.Enabled=true;
            definition.Settings.StartWhenAvailable=true;
            definition.Settings.ExecutionTimeLimit="PT0S";
            definition.Settings.DisallowStartIfOnBatteries=false;
            definition.Settings.StopIfGoingOnBatteries=false;
            definition.Settings.RunOnlyIfIdle=false;
            definition.Settings.RunOnlyIfNetworkAvailable=false;
            definition.Settings.MultipleInstances=2; // TASK_INSTANCES_IGNORE_NEW
            folder.RegisterTaskDefinition(name,definition,6,identity.Name,null,3,null); // CREATE_OR_UPDATE, interactive
            return 0;
        } catch(Exception ex){
            MessageBox.Show("작업 스케줄러에 관리자 자동 시작을 등록하지 못했습니다.\n"+ex.Message,
                "CaptureFlow",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 5;
        }
    }
}


