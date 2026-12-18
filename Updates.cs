using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Net.Http;

static class Updates {
    const string Repo="hossea123456789-design/AltTabFlow";
    const string Prefix="captureflow-v";
    static bool running;
    // All paths are fixed siblings. No user-supplied target paths or shell commands.
    static string Sibling(string file)=>Path.Combine(Path.GetDirectoryName(Environment.ProcessPath),file);
    static string Target=>Sibling("CaptureFlow.exe");
    static string Stage=>Sibling("CaptureFlow.next.exe");
    static string Helper=>Sibling("CaptureFlow.Updater.exe");
    static string Backup=>Target+".bak";
    static bool Same(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
    static string Digest(string file){
        using var s=File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }
    static void Log(string text){
        try{
            Directory.CreateDirectory(Options.Home);
            File.AppendAllText(Path.Combine(Options.Home,"update.log"),DateTime.UtcNow.ToString("s")+"Z  "+text+Environment.NewLine);
        }catch{}
    }
    public static void Cleanup(){
        try{
            if(Same(Environment.ProcessPath,Target)&&File.Exists(Helper)&&File.Exists(Backup)&&Same(Digest(Helper),Digest(Backup)))
                File.Delete(Helper);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static async Task Check(bool manual){
        if(running)return;
        running=true;
        try{
            using var client=new HttpClient{Timeout=TimeSpan.FromMinutes(5)};
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CaptureFlow/"+App.Version);
            using var json=JsonDocument.Parse(await client.GetStringAsync("https://api.github.com/repos/"+Repo+"/releases?per_page=100"));
            var latest=json.RootElement.EnumerateArray().Where(x=>!x.GetProperty("draft").GetBoolean())
                .Select(x=>x.GetProperty("tag_name").GetString())
                .Where(x=>x.StartsWith(Prefix,StringComparison.Ordinal)&&Version.TryParse(x[Prefix.Length..],out _))
                .Select(x=>Version.Parse(x[Prefix.Length..])).OrderDescending().FirstOrDefault();
            if(latest==null||latest<=Version.Parse(App.Version)){
                if(manual)App.Warn(latest==null?"배포된 CaptureFlow 버전이 없습니다.":"최신 버전입니다.  "+App.Version);
                return;
            }
            if(!Same(Environment.ProcessPath,Target))throw new Exception("CaptureFlow.exe 파일 이름을 유지해 주세요.");
            if(manual&&MessageBox.Show("CaptureFlow "+latest+" 버전으로 업데이트할까요?","업데이트",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            if(App.Current.Busy){if(manual)App.Warn("편집·설정·녹화 또는 알림이 끝난 뒤 다시 시도하세요.");return;}
            string url="https://github.com/"+Repo+"/releases/download/"+Prefix+latest+"/CaptureFlow.exe";
            var expected=(await client.GetStringAsync(url+".sha256")).Trim();
            var bytes=await client.GetByteArrayAsync(url);
            if(!Same(Convert.ToHexString(SHA256.HashData(bytes)),expected))throw new Exception("SHA-256 불일치");
            if(App.Current.Busy||(!manual&&!App.Opt.Update))return;
            await Task.Run(()=>{
                SafeFiles.Write(Stage,s=>s.Write(bytes));
                // The running build performs the replacement. Never run the downloaded binary as installer.
                SafeFiles.Write(Helper,s=>{using var current=File.OpenRead(Target);current.CopyTo(s);});
                if(!Same(Digest(Helper),Digest(Target)))throw new IOException("업데이트 도구 검증 실패");
            });
            if(App.Current.Busy||(!manual&&!App.Opt.Update)){File.Delete(Stage);File.Delete(Helper);return;}
            var psi=new ProcessStartInfo(Helper){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Target)};
            psi.ArgumentList.Add("--apply-update");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            psi.ArgumentList.Add(expected);
            psi.ArgumentList.Add(latest.ToString());
            using var helper=Process.Start(psi)??throw new IOException("업데이트 도구 시작 실패");
            App.Current.Quit(true);
        }catch(Exception ex){
            Log("check: "+ex.Message);
            if(manual)App.Warn("업데이트 확인 실패 · "+ex.Message);
        }finally{running=false;}
    }
    static Process Launch(string arg)=>Process.Start(new ProcessStartInfo(Target){
        UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Target),Arguments=arg
    })??throw new IOException("앱 실행 실패");
    static void Retry(Action action){
        for(int i=0;;i++){
            try{action();return;}
            catch(Exception e) when(i<24&&(e is IOException or UnauthorizedAccessException)){
                Thread.Sleep(250);
            }
        }
    }
    public static int Apply(string[] args){
        if(args.Length!=4||!Same(Environment.ProcessPath,Helper)||!int.TryParse(args[1],out int pid)||
            pid<=0||pid==Environment.ProcessId||!Version.TryParse(args[3],out var latest)||latest<=Version.Parse(App.Version))return 2;
        bool replaced=false,mayRestart=false;
        try{
            try{
                using var parent=Process.GetProcessById(pid);
                if(!parent.WaitForExit(30000)){Log("old process still running");return 3;}
            }catch(ArgumentException){} // already exited
            if(!Same(Digest(Target),Digest(Helper)))throw new IOException("설치된 버전 변경 감지");
            mayRestart=true;
            if(!Same(Digest(Stage),args[2]))throw new IOException("교체 전 SHA-256 불일치");
            var fileVersion=Version.Parse(FileVersionInfo.GetVersionInfo(Stage).FileVersion);
            if(fileVersion.ToString(3)!=latest.ToString(3))throw new IOException("설치 파일 버전 불일치");
            Retry(()=>File.Replace(Stage,Target,Backup));
            replaced=true;
            if(!Same(Digest(Target),args[2]))throw new IOException("교체 후 SHA-256 불일치");
            var token=Guid.NewGuid().ToString("N");
            using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\CaptureFlow.Ready."+token);
            using var child=Launch("--updated "+token);
            for(int i=0;i<120;i++){
                if(child.HasExited)throw new IOException("새 버전 조기 종료 "+child.ExitCode);
                if(ready.WaitOne(250)){
                    Log(App.Version+" -> "+latest+" ready");
                    return 0;
                }
            }
            // A slow but live process can have unsaved work. Never terminate it.
            if(child.HasExited)throw new IOException("새 버전 시작 실패");
            Log("replacement running but readiness timed out");
            return 4;
        }catch(Exception ex){
            Log("apply: "+ex);
            try{
                if(replaced){
                    if(!Same(Digest(Backup),Digest(Helper)))throw new IOException("백업 무결성 확인 실패");
                    Retry(()=>File.Replace(Backup,Target,null));
                }
                if(mayRestart){using var prior=Launch("--recovered");}
            }catch(Exception recovery){Log("recovery: "+recovery);}
            return 1;
        }
    }
    public static void SignalReady(string token){
        if(!Guid.TryParseExact(token,"N",out _))return;
        try{
            using var ev=EventWaitHandle.OpenExisting(@"Local\CaptureFlow.Ready."+token);
            ev.Set();
        }catch(WaitHandleCannotBeOpenedException){}
    }
}
