using System.Text;
class Tests {
    public static int Run(){
        DirectoryInfo temp=null;
        try{
            temp=Directory.CreateTempSubdirectory("CaptureFlow-tests-");
            if(!Geo.Test())throw new Exception("Geometry");
            using var b=new Bitmap(200,100);
            using(var g=Graphics.FromImage(b))g.Clear(Color.Blue);
            if(Recorder.Pixels(b,System.Drawing.Imaging.PixelFormat.Format32bppArgb)[0]!=255)throw new Exception("BGRA");
            using var picker=new Selector(false);
            picker.Video();
            using var editor=new Editor((Bitmap)b.Clone());
            editor.CheckEdits();
            foreach(var ext in new[]{".png",".jpg"}){
                var file=Path.Combine(temp.FullName,"test"+ext);
                App.SaveImage(b,file);
                using var loaded=Image.FromFile(file);
                if(loaded.Size!=b.Size)throw new Exception("save");
            }
            if(Environment.GetEnvironmentVariable("CF_VIDEO_TEST")=="1"){
                var movie=Path.Combine(temp.FullName,"test.mp4");
                Task.Run(async ()=>{
                    var rec=new Recorder();
                    var task=rec.Run(new Rectangle(0,0,320,240),movie);
                    try{await rec.WaitReady(task);await Task.Delay(1800);}
                    finally{rec.Stop();}
                    await task.WaitAsync(TimeSpan.FromSeconds(35));
                }).GetAwaiter().GetResult();
                var data=Encoding.ASCII.GetString(File.ReadAllBytes(movie));
                foreach(var marker in new[]{"ftyp","mdat","moov","avc1"})
                    if(!data.Contains(marker))throw new Exception("MP4 missing "+marker);
            }
            return 0;
        }catch(Exception ex){
            File.WriteAllText(Path.Combine(Path.GetTempPath(),"CaptureFlow-error-"+Environment.ProcessId+".log"),ex.ToString());
            return 1;
        }finally{
            try{temp?.Delete(true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
