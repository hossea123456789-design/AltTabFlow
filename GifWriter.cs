using System.Text;

// One adaptive palette for the entire loop prevents unchanged pixels from
// flickering as other parts of the picture move. Index zero means "keep".
sealed class GifPalette {
    internal readonly byte[] Map=new byte[32768];
    internal readonly Color[] Colors=new Color[256];
    static int Channel(int rgb,int shift)=>rgb>>shift&31;
    sealed class Box {
        internal int[] Items;
        internal int Axis;
        internal long Weight;
        internal double Score;
        internal Color Color;
        internal Box(int[] items,long[] histogram){
            Items=items;
            var values=new int[3];
            for(int j=0;j<3;j++){
                int shift=j*5,lo=31,hi=0;
                long sum=0,total=0;
                foreach(int i in items){
                    int c=Channel(i,shift);
                    lo=Math.Min(lo,c);hi=Math.Max(hi,c);
                    sum+=histogram[i]*c;total+=histogram[i];
                }
                Weight=total;
                values[j]=(int)Math.Round(sum*255d/(31d*total));
                double score=(hi-lo)*Math.Sqrt(total)*(j==1?1.2:1);
                if(score>Score){Score=score;Axis=shift;}
            }
            Color=System.Drawing.Color.FromArgb(values[2],values[1],values[0]);
        }
        internal (Box,Box) Split(long[] hist){
            Array.Sort(Items,(a,b)=>Channel(a,Axis).CompareTo(Channel(b,Axis)));
            long mass=0;int i=0;
            do{mass+=hist[Items[i++]];}while(i<Items.Length-1&&mass*2<Weight);
            return (new Box(Items[..i],hist),new Box(Items[i..],hist));
        }
    }
    internal GifPalette(long[] hist){
        var boxes=new List<Box>{new(Enumerable.Range(0,hist.Length).Where(i=>hist[i]>0).ToArray(),hist)};
        while(boxes.Count<255){
            var best=boxes.MaxBy(b=>b.Score);
            if(best.Score==0)break;
            var (left,right)=best.Split(hist);
            boxes.Remove(best);boxes.Add(left);boxes.Add(right);
        }
        Array.Fill(Colors,Color.Black);
        for(int j=0;j<boxes.Count;j++)Colors[j+1]=boxes[j].Color;
        for(int i=0;i<Map.Length;i++){
            int r=Channel(i,10)*255/31,g=Channel(i,5)*255/31,b=Channel(i,0)*255/31;
            int min=int.MaxValue;
            for(int j=1;j<=boxes.Count;j++){
                var c=Colors[j];int dr=r-c.R,dg=g-c.G,db=b-c.B;
                int d=dr*dr*2+dg*dg*3+db*db;
                if(d>=min)continue;
                min=d;Map[i]=(byte)j;
                if(d==0)break;
            }
        }
    }
}

static class GifWriter {
    internal static int Encode(GifClip clip,int fps,int percent,Stream target,CancellationToken token,Action<int> progress=null){
        if(fps is not (60 or 30 or 15)||percent is not (100 or 75 or 50))throw new ArgumentOutOfRangeException();
        var size=clip.Scaled(percent);
        int w=size.Width,h=size.Height;
        var reader=new GifClip.Reader(clip);
        using var b=new BinaryWriter(target,Encoding.ASCII,true);
        b.Write("GIF89a"u8);
        b.Write((ushort)w);b.Write((ushort)h);
        b.Write((byte)0xf7);b.Write((ushort)0);
        foreach(var c in clip.Palette.Colors){b.Write(c.R);b.Write(c.G);b.Write(c.B);}
        b.Write(new byte[]{0x21,0xff,11});b.Write("NETSCAPE2.0"u8);
        b.Write(new byte[]{3,1,0,0,0});
        var previous=new byte[w*h];var current=new byte[w*h];var delta=new byte[w*h];
        var lzw=new Lzw();
        int last=-1,count=0,reported=-1;
        long start=0,delayPos=0,total=Math.Max(1,(clip.Duration+5)/10);
        void FinishFrame(long end){
            long pos=target.Position;target.Position=delayPos;
            b.Write(checked((ushort)(end-start)));target.Position=pos;
        }
        // Round absolute timestamps, not each delay, to avoid speed drift at
        // non-integral centisecond frame periods (60, 30 and 15 per second).
        for(long slot=0;;slot++){
            token.ThrowIfCancellationRequested();
            long now=(slot*100+fps/2)/fps;
            if(now>=total)break;
            int pct=(int)(now*100/total);
            if(pct!=reported){progress?.Invoke(pct);reported=pct;}
            int index=clip.Source(slot,fps);
            bool refresh=now-start>60000;
            if(index==last&&!refresh)continue;
            last=index;
            reader.Render(index,size,current);
            int left=0,top=0,right=w,bottom=h;
            if(count>0&&!refresh){
                left=w;top=h;right=bottom=0;
                for(int y=0;y<h;y++){
                    int row=y*w;
                    var a=current.AsSpan(row,w);var old=previous.AsSpan(row,w);
                    if(a.SequenceEqual(old))continue;
                    top=Math.Min(y,top);bottom=y+1;
                    int x=0;
                    while(a[x]==old[x])x++;
                    left=Math.Min(x,left);
                    x=w-1;while(a[x]==old[x])x--;
                    right=Math.Max(right,x+1);
                }
                if(bottom==0)continue;
            }
            if(count>0)FinishFrame(now);
            start=now;
            b.Write((byte)0x21);b.Write((byte)0xf9);b.Write((byte)4);
            b.Write((byte)(count==0?4:5)); // retain canvas, transparent unchanged pixels
            delayPos=target.Position;
            b.Write(0); // two delay bytes, transparency index, block terminator
            b.Write((byte)0x2c);
            b.Write((ushort)left);b.Write((ushort)top);b.Write((ushort)(right-left));b.Write((ushort)(bottom-top));
            b.Write((byte)0);
            int n=0;
            for(int y=top;y<bottom;y++){
                int end=y*w+right;
                for(int i=y*w+left;i<end;i++)delta[n++]=previous[i]==current[i]?(byte)0:current[i];
            }
            lzw.Write(b,delta,n);
            (previous,current)=(current,previous);count++;
        }
        FinishFrame(total);b.Write((byte)0x3b);b.Flush();progress?.Invoke(100);
        return count;
    }

    // GIF LZW uses little-endian codes packed into sub-blocks of up to 255
    // bytes. Generation tags reset the dictionary without clearing 1M entries.
    sealed class Lzw {
        readonly int[] table=new int[1<<20];
        readonly byte[] block=new byte[255];
        int generation;
        internal void Write(BinaryWriter output,byte[] pixels,int length){
            int next=258,width=9,buffer=0,bits=0,used=0;
            void Reset(){
                if(generation>=0x7ffff000){Array.Clear(table);generation=0;}
                generation+=4096;next=258;width=9;
            }
            void Put(int code){
                buffer|=code<<bits;bits+=width;
                while(bits>=8){
                    block[used++]=(byte)buffer;
                    if(used==255){output.Write((byte)255);output.Write(block);used=0;}
                    buffer>>=8;bits-=8;
                }
            }
            output.Write((byte)8);
            Reset();Put(256);
            int prefix=pixels[0];
            for(int i=1;i<length;i++){
                int value=pixels[i],key=(prefix<<8)|value;
                int found=table[key];
                if(found>=generation){prefix=found&4095;continue;}
                Put(prefix);
                if(next==(1<<width)&&width<12)width++;
                if(next<4096)table[key]=generation|next++;
                else{Put(256);Reset();}
                prefix=value;
            }
            Put(prefix);
            if(next==(1<<width)&&width<12)width++;
            Put(257);
            if(bits>0)block[used++]=(byte)buffer;
            if(used>0){output.Write((byte)used);output.Write(block,0,used);}
            output.Write((byte)0);
        }
    }
}
