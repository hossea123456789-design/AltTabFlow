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
    public bool SystemSound,Microphone;
    public volatile bool Discard;
    internal bool Gif {get;init;}
    internal int Fps {get;set;}=20;
    internal int Samples {get;private set;}
    internal static uint Bitrate(int width,int height,int fps)=>(uint)Math.Clamp(
        (long)width*height*(fps==60?10:fps==30?6:4),fps==60?3000000L:1000000L,fps==60?80000000L:36000000L);
    internal void SignalFrame(){Samples++;firstFrame.TrySetResult();}
    internal bool TestSilentTrack {get;init;}
    public void Cancel(){Discard=true;Stop();}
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
        int fps=Fps;
        if(fps is not (20 or 30 or 60))throw new ArgumentOutOfRangeException(nameof(Fps));
        var buffers=new System.Collections.Concurrent.ConcurrentQueue<byte[]>();
        uint w=(uint)rect.Width,h=(uint)rect.Height;
        var raw=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,w,h);
        raw.FrameRate.Numerator=(uint)fps;raw.FrameRate.Denominator=1;
        using var audio=SystemSound||Microphone||TestSilentTrack?new AudioMix(SystemSound,Microphone):null;
        var video=new VideoStreamDescriptor(raw);
        var source=audio==null?new MediaStreamSource(video):new MediaStreamSource(video,new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(48000,2,16)));
        source.BufferTime=TimeSpan.Zero;source.CanSeek=false;
        long audioBlocks=0;
        source.Starting+=(_,a)=>a.Request.SetActualStartPosition(TimeSpan.Zero);
        var clock=new Stopwatch();
        int count=0;
        Exception error=null;
        using var bmp=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppRgb);
        using var g=Graphics.FromImage(bmp);
        source.SampleRequested+=(_,a)=>{
            try{
                if(stop){a.Request.Sample=null;return;}
                lock(clock){
                    if(!clock.IsRunning){audio?.Start();clock.Start();}
                }
                if(a.Request.StreamDescriptor is AudioStreamDescriptor){
                    long ms=audioBlocks++*20;
                    int pause=(int)(ms-clock.ElapsedMilliseconds);
                    if(pause>0)Thread.Sleep(pause);
                    if(stop){a.Request.Sample=null;return;}
                    var block=MediaStreamSample.CreateFromBuffer(audio.Next().AsBuffer(),TimeSpan.FromMilliseconds(ms));
                    block.Duration=TimeSpan.FromMilliseconds(20);a.Request.Sample=block;return;
                }
                var wait=(int)((count*1000L+fps/2)/fps-clock.ElapsedMilliseconds);
                if(wait>0)Thread.Sleep(wait);
                if(stop){a.Request.Sample=null;return;}
                var time=clock.Elapsed;
                g.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
                if(!buffers.TryDequeue(out var bytes))bytes=new byte[checked(rect.Width*rect.Height*4)];
                CopyPixels(bmp,PixelFormat.Format32bppRgb,bytes);
                var sample=MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(),time);
                // Windows owns the buffer until the sample has been consumed.
                sample.Processed+=(_,_)=>{if(buffers.Count<5)buffers.Enqueue(bytes);};
                sample.Duration=TimeSpan.FromSeconds(1d/fps);
                count=Math.Max(count+1,(int)(time.TotalSeconds*fps)+1);
                a.Request.Sample=sample;
                SignalFrame();
            }catch(Exception ex){error=ex;stop=true;a.Request.Sample=null;}
        };
        var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio=audio==null?null:AudioEncodingProperties.CreateAac(48000,2,160000);profile.Video.Width=w;profile.Video.Height=h;
        profile.Video.FrameRate.Numerator=(uint)fps;profile.Video.FrameRate.Denominator=1;
        profile.Video.Bitrate=Bitrate(rect.Width,rect.Height,fps);
        var folder=await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(file));
        var output=await folder.CreateFileAsync(Path.GetFileName(file),CreationCollisionOption.FailIfExists);
        using var stream=await output.OpenAsync(FileAccessMode.ReadWrite);
        var transcoder=new MediaTranscoder{HardwareAccelerationEnabled=fps==60};
        try{
            PrepareTranscodeResult job;
            async Task<PrepareTranscodeResult> Prepare()=>await transcoder.PrepareMediaStreamSourceTranscodeAsync(source,stream,profile);
            try{job=await Prepare();}
            catch(Exception) when(fps==60&&!stop&&count==0&&error==null){job=null;}
            if((job==null||!job.CanTranscode)&&fps==60&&!stop&&count==0&&error==null){
                stream.Size=0;stream.Seek(0);
                transcoder=new MediaTranscoder{HardwareAccelerationEnabled=false};
                job=await Prepare();
            }
            if(job==null)throw new OperationCanceledException();
            if(!job.CanTranscode)throw new Exception(job.FailureReason.ToString());
            bool accurate=fps>20&&timeBeginPeriod(1)==0;
            try{await job.TranscodeAsync();}
            finally{if(accurate)timeEndPeriod(1);}
        }catch(Exception) when(stop&&count==0&&error==null){throw new OperationCanceledException();}
        if(stop&&count==0&&error==null)throw new OperationCanceledException();
        if(error!=null)throw error;
        if(count==0||stream.Size<256)throw new Exception("영상 프레임이 없습니다.");
    }
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    public static byte[] Pixels(Bitmap b,PixelFormat format){
        var bytes=new byte[b.Width*b.Height*4];
        CopyPixels(b,format,bytes);return bytes;
    }
    static void CopyPixels(Bitmap b,PixelFormat format,byte[] bytes){
        var d=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,format);
        try{Marshal.Copy(d.Scan0,bytes,0,bytes.Length);}
        finally{b.UnlockBits(d);}
    }
    public static async Task<(string text,List<Rectangle> boxes,string language)> Scan(Bitmap b){
        var engine=OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("ko-KR"))
            ??OcrEngine.TryCreateFromUserProfileLanguages();
        if(engine==null)throw new Exception("Windows 설정에서 한국어 또는 영어 OCR 언어 팩을 설치하세요.");
        double scale=Math.Min(Math.Min(3,Math.Sqrt(12000000d/b.Width/b.Height)),(double)OcrEngine.MaxImageDimension/Math.Max(b.Width,b.Height));
        using var scaled=new Bitmap(Math.Max(1,(int)(b.Width*scale)),Math.Max(1,(int)(b.Height*scale)),PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(scaled)){
            g.Clear(Color.White);
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.DrawImage(b,new Rectangle(Point.Empty,scaled.Size),0,0,b.Width,b.Height,GraphicsUnit.Pixel);
        }
        double sx=(double)scaled.Width/b.Width,sy=(double)scaled.Height/b.Height;
        using var input=SoftwareBitmap.CreateCopyFromBuffer(Pixels(scaled,PixelFormat.Format32bppArgb).AsBuffer(),BitmapPixelFormat.Bgra8,scaled.Width,scaled.Height,BitmapAlphaMode.Ignore);
        var result=await engine.RecognizeAsync(input);
        var boxes=new List<Rectangle>();
        foreach(var line in result.Lines){
            if(!System.Text.RegularExpressions.Regex.IsMatch(line.Text,@"@|(?:\+?\d[\d\-\s().]{6,}\d)"))continue;
            var r=Rectangle.Empty;
            foreach(var word in line.Words){
                var bnd=word.BoundingRect;
                var part=Rectangle.FromLTRB((int)(bnd.X/sx),(int)(bnd.Y/sy),(int)Math.Ceiling(bnd.Right/sx),(int)Math.Ceiling(bnd.Bottom/sy));
                r=r.IsEmpty?part:Rectangle.Union(r,part);
            }
            if(!r.IsEmpty){r.Inflate(3,3);boxes.Add(Rectangle.Intersect(r,new Rectangle(Point.Empty,b.Size)));}
        }
        return (string.Join(Environment.NewLine,result.Lines.Select(x=>x.Text)),boxes,engine.RecognizerLanguage.LanguageTag);
    }
}
