using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;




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
    private static WindowsIdentity Identity=>WindowsIdentity.GetCurrent();
    private static string CurrentSid=>Identity.User?.Value??throw new InvalidOperationException("Windows 사용자 SID를 확인할 수 없습니다.");

    public static bool IsInstalled {
        get {
            try {
                dynamic service=OpenService();
                dynamic folder=service.GetFolder("\\");
                dynamic task=folder.GetTask(TaskName(CurrentSid));
                return task!=null;
            } catch {return false;}
        }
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
            if(!child.WaitForExit(30000))throw new TimeoutException("작업 등록 시간이 초과되었습니다.");
            if(child.ExitCode!=0)throw new InvalidOperationException("Windows 작업 스케줄러가 요청을 완료하지 못했습니다. 코드: "+child.ExitCode);
            if(enable&&!IsInstalled)throw new InvalidOperationException("관리자 자동 시작 작업을 확인하지 못했습니다.");
            if(!enable&&IsInstalled)throw new InvalidOperationException("관리자 자동 시작 작업이 남아 있습니다.");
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
                try{folder.DeleteTask(name,0);}catch(System.Runtime.InteropServices.COMException ex)
                    when((uint)ex.HResult==0x80070002u){}
                return 0;
            }
            string file=Path.GetFullPath(args[3]);
            if(!string.Equals(file,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)||!File.Exists(file)||!string.Equals(Path.GetFileName(file),"CaptureFlow.exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("유효한 CaptureFlow.exe가 아닙니다.");
            string protectedPath=ProtectedInstallPath;
            Directory.CreateDirectory(Path.GetDirectoryName(protectedPath)!);
            if(!string.Equals(file,protectedPath,StringComparison.OrdinalIgnoreCase))
                {
                    var dir=Path.GetDirectoryName(protectedPath)!;
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0||
                       (Directory.GetParent(dir)!.Attributes&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("보호 폴더 경로가 올바르지 않습니다.");
                    SafeFiles.Write(protectedPath,output=>{using var input=File.OpenRead(file);input.CopyTo(output);});
                }
            dynamic definition=service.NewTask(0);
            definition.RegistrationInfo.Description="CaptureFlow - Windows 로그인 시 현재 사용자로 관리자 권한 캡처 실행";
            definition.Principal.UserId=Identity.Name;
            definition.Principal.LogonType=3;  // TASK_LOGON_INTERACTIVE_TOKEN
            definition.Principal.RunLevel=1;   // TASK_RUNLEVEL_HIGHEST
            dynamic trigger=definition.Triggers.Create(9); // TASK_TRIGGER_LOGON
            trigger.UserId=Identity.Name;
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
            definition.Settings.MultipleInstances=2; // TASK_INSTANCES_IGNORE_NEW
            folder.RegisterTaskDefinition(name,definition,6,Identity.Name,null,3,null); // CREATE_OR_UPDATE, interactive
            return 0;
        } catch(Exception ex){
            MessageBox.Show("작업 스케줄러에 관리자 자동 시작을 등록하지 못했습니다.\n"+ex.Message,
                "CaptureFlow",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 5;
        }
    }
}


