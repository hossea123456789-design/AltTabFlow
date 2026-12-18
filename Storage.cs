using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class SafeFiles {
    // Stage beside the target. A failed encode never opens the existing image for writing.
    public static void Write(string file,Action<Stream> write,bool replace=true){
        var target=Path.GetFullPath(file);
        var stage=Path.Combine(Path.GetDirectoryName(target),".captureflow-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var stream=new FileStream(stage,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                write(stream);
                stream.Flush(true);
                if(stream.Length==0)throw new IOException("빈 파일은 저장하지 않았습니다.");
            }
            File.Move(stage,target,replace);
        }finally{try{File.Delete(stage);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    public static void Image(Bitmap b,string file,bool replace){
        var format=Path.GetExtension(file).ToLowerInvariant() switch{
            ".png"=>ImageFormat.Png,
            ".jpg" or ".jpeg"=>ImageFormat.Jpeg,
            _=>throw new ArgumentException("PNG 또는 JPG 확장자를 사용하세요.")
        };
        Write(file,stream=>b.Save(stream,format),replace);
    }
    public static void RefreshLegacyUninstaller(){
        // Old versions upgrade just the exe. Replace only the known, unmodified v0.1.0 script.
        try{
            if(!string.Equals(Environment.ProcessPath,Path.Combine(Options.Home,"CaptureFlow.exe"),StringComparison.OrdinalIgnoreCase))return;
            var path=Path.Combine(Options.Home,"Remove.cmd");
            if(!File.Exists(path))return;
            var old=Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n","\n"));
            var hash=Convert.ToHexString(SHA256.HashData(old));
            if(hash!="9C41A84672893DC2A7F20A68A783FFC96D169A6DD4D842F9D6D3D4C3059EFC4B"&&hash!="EC6C05E6E0ACFB38BB2DA7DC44927C1766A55118FFD205239E0901D04370E3C5")return;
            using var script=typeof(App).Assembly.GetManifestResourceStream("CaptureFlow.Remove.cmd");
            if(script!=null)Write(path,s=>script.CopyTo(s));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
