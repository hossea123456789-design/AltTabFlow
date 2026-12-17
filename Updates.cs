using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Net.Http;

static class Updates {
    const string Repo="hossea123456789-design/AltTabFlow";
    const string Prefix="captureflow-v";
    static bool running;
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
            if(manual&&MessageBox.Show("CaptureFlow "+latest+" 버전으로 업데이트할까요?","업데이트",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            if(App.Current.Busy){if(manual)App.Warn("편집·설정·녹화 창을 닫고 다시 시도하세요.");return;}
            string url="https://github.com/"+Repo+"/releases/download/"+Prefix+latest+"/CaptureFlow.exe";
            var expected=(await client.GetStringAsync(url+".sha256")).Trim();
            var bytes=await client.GetByteArrayAsync(url);
            if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new Exception("SHA-256 불일치");
            var exe=Environment.ProcessPath;
            var stage=Path.Combine(Path.GetDirectoryName(exe),"CaptureFlow.next.exe");
            await File.WriteAllBytesAsync(stage,bytes);
            if(App.Current.Busy||(!manual&&!App.Opt.Update))return;
            var psi=new ProcessStartInfo("powershell.exe"){UseShellExecute=false,CreateNoWindow=true};
            psi.Environment["CF_TARGET"]=exe;psi.Environment["CF_STAGE"]=stage;psi.Environment["CF_HASH"]=expected;
            psi.Environment["CF_PID"]=Environment.ProcessId.ToString();
            psi.ArgumentList.Add("-NoProfile");psi.ArgumentList.Add("-NonInteractive");psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add("""
                $ErrorActionPreference='Stop'
                $exe=$env:CF_TARGET
                $src=$env:CF_STAGE
                $bak=$exe+'.bak'
                $proc=Get-Process -Id $env:CF_PID -ErrorAction SilentlyContinue
                if ($proc -and !$proc.WaitForExit(30000)) {exit 1}
                try {
                    if ((Get-FileHash -LiteralPath $src).Hash -ne $env:CF_HASH){throw 'Hash mismatch'}
                    [IO.File]::Replace($src,$exe,$bak)
                    $child=Start-Process -FilePath $exe -PassThru
                    if ($child.WaitForExit(5000)) {throw 'Startup failed'}
                } catch {
                    if (!(Test-Path -LiteralPath $src) -and (Test-Path -LiteralPath $bak)) {Copy-Item -LiteralPath $bak -Destination $exe -Force}
                    Start-Process -FilePath $exe -ArgumentList '--recovered'
                }
                """);
            Process.Start(psi);App.Current.Quit(true);
        }catch(Exception ex){if(manual)App.Warn("업데이트 확인 실패 · "+ex.Message);}
        finally{running=false;}
    }
}
