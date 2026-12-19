using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.ComponentModel;

// Temporary, random-access frames. No forward dependency between them, so a
// lower output rate can skip decompression of the frames it doesn't need.
sealed class GifClip : IDisposable {
    internal const int Rate=60, MaxEdge=960;
    const long MaxBytes=768L*1024*1024;
    internal static Size Fit(Size r){
        double k=Math.Min(1d,(double)MaxEdge/Math.Max(r.Width,r.Height));
        return new Size(Math.Max(1,(int)Math.Round(r.Width*k)),Math.Max(1,(int)Math.Round(r.Height*k)));
    }
    internal readonly Size Size;
    internal Size Scaled(int percent)=>new(Math.Max(1,(Size.Width*percent+50)/100),Math.Max(1,(Size.Height*percent+50)/100));
    readonly record struct Frame(long Ms,long Offset,int Bytes);
    readonly List<Frame> frames=new();
    readonly FileStream file;
    readonly ushort[] previous;
    readonly byte[] packed;
    readonly long[] histogram=new long[32768];
    internal long Duration {get;private set;}
    internal bool LimitReached {get;private set;}
    internal int Count=>frames.Count;
    internal GifPalette Palette {get;private set;}
    internal GifClip(Size size){
        Size=size;
        previous=new ushort[size.Width*size.Height];
        packed=new byte[BrotliEncoder.GetMaxCompressedLength(previous.Length*2)];
        file=new FileStream(Drafts.New(".frames"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose|FileOptions.RandomAccess);
    }
    public void Dispose()=>file.Dispose();
    internal void Add(long ms,ushort[] pixels){
        if(LimitReached||Count>0&&pixels.AsSpan().SequenceEqual(previous))return;
        if(!BrotliEncoder.TryCompress(MemoryMarshal.AsBytes(pixels.AsSpan()),packed,out var length,1,20))
            throw new IOException("GIF 임시 프레임을 압축하지 못했습니다.");
        long offset=file.Position;
        file.Write(packed,0,length);
        frames.Add(new Frame(ms,offset,length));
        pixels.CopyTo(previous,0);
        int step=pixels.Length<65536?1:7;
        for(int i=0;i<pixels.Length;i+=step)histogram[pixels[i]]++;
        LimitReached=file.Position>=MaxBytes;
    }
    internal void Complete(long ms){
        if(Count==0)throw new OperationCanceledException();
        Duration=Math.Max(10,Math.Max(ms,frames[^1].Ms+1));
        file.Flush();
        Palette=new GifPalette(histogram);
    }
    internal int Source(long slot,int fps){
        // Nearest capture slot, holding the previous frame if capture fell behind.
        long cutoff=(slot*1000+fps/2)/fps+8;
        int lo=0,hi=Count;
        while(lo+1<hi){
            int mid=(lo+hi)/2;
            if(frames[mid].Ms<=cutoff)lo=mid;else hi=mid;
        }
        return lo;
    }
    internal sealed class Reader {
        readonly GifClip clip;
        readonly byte[] buffer;
        readonly ushort[] pixels;
        int loaded=-1;
        internal Reader(GifClip source){
            clip=source;buffer=new byte[clip.packed.Length];pixels=new ushort[clip.previous.Length];
        }
        internal void Render(int index,Size size,byte[] dest){
            if(loaded!=index){
                var f=clip.frames[index];
                int pos=0;
                while(pos<f.Bytes){
                    int n=RandomAccess.Read(clip.file.SafeFileHandle,buffer.AsSpan(pos,f.Bytes-pos),f.Offset+pos);
                    if(n==0)throw new EndOfStreamException();
                    pos+=n;
                }
                if(!BrotliDecoder.TryDecompress(buffer.AsSpan(0,pos),MemoryMarshal.AsBytes(pixels.AsSpan()),out int written)||written!=pixels.Length*2)
                    throw new IOException("GIF 임시 프레임을 읽지 못했습니다.");
                loaded=index;
            }
            var map=clip.Palette.Map;
            if(size==clip.Size){
                for(int i=0;i<dest.Length;i++)dest[i]=map[pixels[i]];
                return;
            }
            int w=clip.Size.Width,h=clip.Size.Height;
            for(int y=0,k=0;y<size.Height;y++){
                int top=y*h/size.Height*w,bot=((y+1)*h/size.Height-1)*w;
                for(int x=0;x<size.Width;x++){
                    int left=x*w/size.Width,right=(x+1)*w/size.Width-1;
                    int a=pixels[top+left],b=pixels[top+right],c=pixels[bot+left],d=pixels[bot+right];
                    const int rb=0x7c1f;
                    int sum=((a&rb)+(b&rb)+(c&rb)+(d&rb)+0x802)>>2;
                    int green=((a&992)+(b&992)+(c&992)+(d&992)+64)>>2;
                    dest[k++]=map[(sum&rb)|(green&992)];
                }
            }
        }
    }
    internal Task Capture(Rectangle area,Recorder recorder)=>Task.Run(()=>{
        using var screen=new GifScreen(area,Size);
        using var queue=new BlockingCollection<(long time,ushort[] pixels)>(4);
        var pool=new ConcurrentQueue<ushort[]>();
        long stopAt=0;
        var writer=Task.Run(()=>{
            try{
                foreach(var item in queue.GetConsumingEnumerable()){
                    if(recorder.Discard)break;
                    Add(item.time,item.pixels);
                    pool.Enqueue(item.pixels);
                    if(LimitReached){stopAt=item.time+17;recorder.Stop();break;}
                }
            }finally{recorder.Stop();}
        });
        var clock=new Stopwatch();
        bool accurate=timeBeginPeriod(1)==0;
        try{
            long slot=0;
            while(!recorder.Stopped){
                long target=(slot*1000+Rate/2)/Rate;
                long wait=target-clock.ElapsedMilliseconds;
                if(wait>0){Thread.Sleep((int)wait);continue;}
                if(!pool.TryDequeue(out var pixels))pixels=new ushort[previous.Length];
                long stamp=clock.ElapsedMilliseconds;
                screen.Grab(pixels);
                if(!clock.IsRunning){clock.Start();recorder.SignalFrame();}
                if(!queue.TryAdd((stamp,pixels)))pool.Enqueue(pixels);
                slot=Math.Max(slot+1,(stamp*Rate+500)/1000+1);
            }
        }finally{
            clock.Stop();
            if(accurate)timeEndPeriod(1);
            queue.CompleteAdding();
            writer.GetAwaiter().GetResult();
        }
        if(!recorder.Discard)Complete(stopAt>0?stopAt:clock.ElapsedMilliseconds);
    });
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
}

// Reuse one top-down DIB and reduce large selections before copying to managed memory.
sealed class GifScreen:IDisposable {
    readonly Rectangle area;
    readonly Size size;
    readonly int[] bgra;
    IntPtr screen,dc,dib,prior,bits;
    [StructLayout(LayoutKind.Sequential)] struct Header {
        public int bytes,width,height;
        public ushort planes,depth;
        public uint compression,length;
        public int xppm,yppm,used,important;
    }
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr w,IntPtr h);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr src);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref Header bi,uint usage,out IntPtr p,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern int SetStretchBltMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll")]static extern bool SetBrushOrgEx(IntPtr dc,int x,int y,IntPtr old);
    [DllImport("gdi32.dll")]static extern bool GdiFlush();
    [DllImport("gdi32.dll",SetLastError=true)]static extern bool StretchBlt(IntPtr dc,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,uint rop);
    internal GifScreen(Rectangle area,Size size){
        this.area=area;this.size=size;bgra=new int[size.Width*size.Height];
        var header=new Header{bytes=40,width=size.Width,height=-size.Height,planes=1,depth=32};
        screen=GetDC(0);
        if(screen==0||(dc=CreateCompatibleDC(screen))==0||(dib=CreateDIBSection(dc,ref header,0,out bits,0,0))==0||(prior=SelectObject(dc,dib))==0){
            Dispose();throw new InvalidOperationException("화면 녹화를 준비하지 못했습니다.");
        }
        SetStretchBltMode(dc,4);SetBrushOrgEx(dc,0,0,0);
    }
    internal void Grab(ushort[] pixels){
        if(!StretchBlt(dc,0,0,size.Width,size.Height,screen,area.X,area.Y,area.Width,area.Height,0x00cc0020))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        GdiFlush();
        Marshal.Copy(bits,bgra,0,bgra.Length);
        for(int i=0;i<bgra.Length;i++){
            int rgb=bgra[i];
            pixels[i]=(ushort)(((rgb>>9)&0x7c00)|((rgb>>6)&0x03e0)|((rgb>>3)&31));
        }
    }
    public void Dispose(){
        if(prior!=0)SelectObject(dc,prior);
        if(dib!=0)DeleteObject(dib);
        if(dc!=0)DeleteDC(dc);
        if(screen!=0)ReleaseDC(0,screen);
    }
}
