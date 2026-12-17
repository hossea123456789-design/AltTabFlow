class Tests {
    public static int Run(){
        try{
            if(!Geo.Test())throw new Exception("Geometry");
            using var b=new Bitmap(200,100);
            using(var g=Graphics.FromImage(b))g.Clear(Color.Blue);
            if(Recorder.Pixels(b,System.Drawing.Imaging.PixelFormat.Format32bppArgb)[0]!=255)throw new Exception("BGRA");
            using var picker=new Selector(false);
            picker.Video();
            using var editor=new Editor((Bitmap)b.Clone());
            editor.CheckEdits();
            foreach(var ext in new[]{".png",".jpg"}){
                var file="test"+ext;
                App.SaveImage(b,file);
                using(var loaded=Image.FromFile(file))if(loaded.Size!=b.Size)throw new Exception("save");
                File.Delete(file);
            }
            if(Environment.GetEnvironmentVariable("CF_VIDEO_TEST")=="1"){
                Task.Run(async ()=>{
                    var rec=new Recorder();
                    var task=rec.Run(new Rectangle(0,0,320,240),Path.GetFullPath("test.mp4"));
                    await Task.Delay(1800);rec.Stop();
                    await task.WaitAsync(TimeSpan.FromSeconds(35));
                }).GetAwaiter().GetResult();
            }
            return 0;
        } catch(Exception ex){File.WriteAllText("error.log",ex.ToString());return 1;}
    }
}
