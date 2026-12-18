using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;

class Recorder {
    volatile bool stop;
    readonly TaskCompletionSource firstFrame=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task FirstFrame=>firstFrame.Task;
    public async Task WaitReady(Task encoding){
        var first=await Task.WhenAny(FirstFrame,encoding).WaitAsync(TimeSpan.FromSeconds(25));
        await first;
    }
    public bool Stopped=>stop;
    public void Stop()=>stop=true;
    public async Task Run(Rectangle rect,string file){
        if(stop)throw new OperationCanceledException();
        var stage=Path.Combine(Path.GetDirectoryName(file),".captureflow-"+Guid.NewGuid().ToString("N")+".mp4");
        try{
            await Encode(rect,stage);
            File.Move(stage,file);
        }finally{
            try{File.Delete(stage);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    async Task Encode(Rectangle rect,string file){
        const int fps=20;
        uint w=(uint)rect.Width,h=(uint)rect.Height;
        var raw=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,w,h);
        raw.FrameRate.Numerator=fps;raw.FrameRate.Denominator=1;
        var source=new MediaStreamSource(new VideoStreamDescriptor(raw)){BufferTime=TimeSpan.Zero,CanSeek=false};
        source.Starting+=(_,a)=>a.Request.SetActualStartPosition(TimeSpan.Zero);
        var clock=new Stopwatch();
        int count=0;
        Exception error=null;
        using var bmp=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppRgb);
        using var g=Graphics.FromImage(bmp);
        source.SampleRequested+=(_,a)=>{
            try{
                if(stop){a.Request.Sample=null;return;}
                if(!clock.IsRunning)clock.Start();
                var wait=(int)(count*1000L/fps-clock.ElapsedMilliseconds);
                if(wait>0)Thread.Sleep(wait);
                if(stop){a.Request.Sample=null;return;}
                var time=clock.Elapsed;
                g.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
                var bytes=Pixels(bmp,PixelFormat.Format32bppRgb);
                var sample=MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(),time);
                sample.Duration=TimeSpan.FromSeconds(1d/fps);
                count=Math.Max(count+1,(int)(time.TotalSeconds*fps)+1);
                a.Request.Sample=sample;
                firstFrame.TrySetResult();
            }catch(Exception ex){error=ex;a.Request.Sample=null;}
        };
        var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio=null;profile.Video.Width=w;profile.Video.Height=h;
        profile.Video.FrameRate.Numerator=fps;profile.Video.FrameRate.Denominator=1;
        profile.Video.Bitrate=(uint)Math.Clamp((long)w*h*4,1000000,36000000);
        var folder=await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(file));
        var output=await folder.CreateFileAsync(Path.GetFileName(file),CreationCollisionOption.FailIfExists);
        using var stream=await output.OpenAsync(FileAccessMode.ReadWrite);
        var transcoder=new MediaTranscoder();
        try{
            var job=await transcoder.PrepareMediaStreamSourceTranscodeAsync(source,stream,profile);
            if(!job.CanTranscode)throw new Exception(job.FailureReason.ToString());
            await job.TranscodeAsync();
        }catch(Exception) when(stop&&count==0&&error==null){throw new OperationCanceledException();}
        if(stop&&count==0&&error==null)throw new OperationCanceledException();
        if(error!=null)throw error;
        if(count==0||stream.Size<256)throw new Exception("영상 프레임이 없습니다.");
    }
    public static byte[] Pixels(Bitmap b,PixelFormat format){
        var d=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,format);
        try{var bytes=new byte[b.Width*b.Height*4];Marshal.Copy(d.Scan0,bytes,0,bytes.Length);return bytes;}
        finally{b.UnlockBits(d);}
    }
    public static async Task<(string text,List<Rectangle> boxes)> Scan(Bitmap b){
        var engine=OcrEngine.TryCreateFromUserProfileLanguages();
        if(engine==null)throw new Exception("Windows 설정에서 한국어 또는 영어 OCR 언어 팩을 설치하세요.");
        double scale=Math.Min(1,(double)OcrEngine.MaxImageDimension/Math.Max(b.Width,b.Height));
        using var scaled=new Bitmap(b,Math.Max(1,(int)(b.Width*scale)),Math.Max(1,(int)(b.Height*scale)));
        using var input=SoftwareBitmap.CreateCopyFromBuffer(Pixels(scaled,PixelFormat.Format32bppArgb).AsBuffer(),BitmapPixelFormat.Bgra8,scaled.Width,scaled.Height,BitmapAlphaMode.Ignore);
        var result=await engine.RecognizeAsync(input);
        var boxes=new List<Rectangle>();
        foreach(var line in result.Lines){
            if(!System.Text.RegularExpressions.Regex.IsMatch(line.Text,@"@|(?:\+?\d[\d\-\s().]{6,}\d)"))continue;
            var r=Rectangle.Empty;
            foreach(var word in line.Words){
                var bnd=word.BoundingRect;
                var part=Rectangle.FromLTRB((int)(bnd.X/scale),(int)(bnd.Y/scale),(int)Math.Ceiling(bnd.Right/scale),(int)Math.Ceiling(bnd.Bottom/scale));
                r=r.IsEmpty?part:Rectangle.Union(r,part);
            }
            if(!r.IsEmpty){r.Inflate(3,3);boxes.Add(Rectangle.Intersect(r,new Rectangle(Point.Empty,b.Size)));}
        }
        return (string.Join(Environment.NewLine,result.Lines.Select(x=>x.Text)),boxes);
    }
}
