using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

sealed class GifReview:Form {
    readonly GifClip clip;
    readonly GifClip.Reader reader;
    readonly PictureBox preview=new(){BackColor=Color.FromArgb(12,15,20),SizeMode=PictureBoxSizeMode.Zoom};
    readonly Label info=new(),notice=new(),amount=new();
    readonly FlowAction save=new(),copy=new();
    readonly FlowAction[] rates=new FlowAction[3],scales=new FlowAction[3];
    readonly System.Windows.Forms.Timer timer=new(){Interval=15};
    readonly Stopwatch playback=new();
    readonly Dictionary<(int,int),long> sizes=new();
    CancellationTokenSource cancellation;
    Task work=Task.CompletedTask;
    string draft;
    int fps=60,percent=100,last=-1;
    byte[] pixels;
    Bitmap bitmap;
    bool closing;
    internal GifReview(GifClip clip){
        this.clip=clip;reader=new GifClip.Reader(clip);
        Text="CaptureFlow   /   GIF 내보내기";StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(752,488);AutoScroll=true;
        FlowUI.Style(this);SuspendLayout();
        void Place(Control c,int x,int y,int w,int h){
            c.Bounds=new Rectangle(x,y,w,h);Controls.Add(c);
        }
        void Note(Label c,string label,int x,int y,int w,int h,Color color){
            c.ForeColor=color;c.Text=label;c.TextAlign=ContentAlignment.MiddleLeft;Place(c,x,y,w,h);
        }
        Note(new Label(),"GIF   /   반복 재생",22,12,210,38,FlowUI.Mint);
        Note(info,"",245,12,480,38,FlowUI.Ink);info.TextAlign=ContentAlignment.MiddleRight;
        Place(preview,22,58,406,265);
        Note(new Label(),"초당 프레임",450,52,275,33,FlowUI.Ink);
        Note(new Label(),"출력 크기",450,184,275,32,FlowUI.Ink);
        for(int j=0;j<3;j++){
            int rate=new[]{60,30,15}[j],scale=new[]{100,75,50}[j];
            var a=rates[j]=new FlowAction{Tag=rate,AccessibleName=rate+" fps",Name="fps"+rate};
            var b=scales[j]=new FlowAction{Tag=scale,Text=scale+"%",Name="scale"+scale};
            Place(a,450+j*96,92,89,78);Place(b,450+j*96,224,89,45);
            a.Click+=(_,_)=>Change(rate,percent);b.Click+=(_,_)=>Change(fps,scale);
        }
        Note(amount,"",450,282,284,46,FlowUI.Mint);
        Note(notice,"",22,334,708,66,FlowUI.Muted);
        var cancel=new FlowAction{Text="폐기   Esc"};
        Place(cancel,22,416,128,46);cancel.Click+=(_,_)=>Close();
        save.Text="다른 이름으로 저장";copy.Text="저장 후 복사";copy.BackColor=FlowUI.Mint;
        Place(save,367,416,183,46);Place(copy,562,416,168,46);
        save.Click+=(_,_)=>App.Safe(()=>SaveResult(false));
        copy.Click+=(_,_)=>App.Safe(()=>SaveResult(true));
        save.Enabled=copy.Enabled=false;
        timer.Tick+=(_,_)=>{
            try{DrawPreview();}
            catch(Exception ex){timer.Stop();notice.Text="미리보기 실패 · "+ex.Message;}
        };
        Shown+=(_,_)=>{playback.Start();Change(60,100);timer.Start();};
        FormClosing+=OnClosing;
        Disposed+=(_,_)=>{
            timer.Dispose();bitmap?.Dispose();
            if(draft!=null)Drafts.Delete(draft);
        };
        ResumeLayout(true);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(key==Keys.Escape){Close();return true;}
        if(key==(Keys.Control|Keys.S)){save.PerformClick();return true;}
        return base.ProcessCmdKey(ref m,key);
    }
    async void OnClosing(object sender,FormClosingEventArgs args){
        timer.Stop();closing=true;
        if(work.IsCompleted)return;
        args.Cancel=true;
        cancellation?.Cancel();
        Enabled=false;
        await work;
        if(!IsDisposed)BeginInvoke((Action)Close);
    }
    void DrawPreview(){
        long elapsed=playback.ElapsedMilliseconds%clip.Duration;
        int index=clip.Source(elapsed*fps/1000,fps);
        if(index==last)return;
        reader.Render(index,bitmap.Size,pixels);
        var d=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.WriteOnly,PixelFormat.Format8bppIndexed);
        try{
            for(int y=0;y<bitmap.Height;y++)Marshal.Copy(pixels,y*bitmap.Width,d.Scan0+y*d.Stride,bitmap.Width);
        }finally{bitmap.UnlockBits(d);}
        last=index;preview.Invalidate();
    }
    static string LengthText(long n)=>n>=1048576?$"{n/1048576d:0.##} MB":$"{n/1024d:0.#} KB";
    void Buttons(){
        foreach(var a in rates){
            int rate=(int)a.Tag;
            a.BackColor=rate==fps?FlowUI.Mint:FlowUI.High;
            a.Text=rate+" fps";
            a.Detail=sizes.TryGetValue((rate,percent),out long n)?LengthText(n):rate==60?"원본":rate==30?"균형":"용량 절약";
        }
        foreach(var b in scales)b.BackColor=(int)b.Tag==percent?FlowUI.Mint:FlowUI.High;
    }
    void Change(int rate,int scale){
        if(closing)return;
        cancellation?.Cancel();
        save.Enabled=copy.Enabled=false;
        if(draft!=null){Drafts.Delete(draft);draft=null;}
        fps=rate;percent=scale;last=-1;
        var size=clip.Scaled(percent);
        if(bitmap?.Size!=size){
            preview.Image=null;bitmap?.Dispose();
            bitmap=new Bitmap(size.Width,size.Height,PixelFormat.Format8bppIndexed);
            var colors=bitmap.Palette;
            clip.Palette.Colors.CopyTo(colors.Entries,0);bitmap.Palette=colors;
            pixels=new byte[size.Width*size.Height];preview.Image=bitmap;
        }
        Buttons();
        info.Text=$"{clip.Duration/1000d:0.00}초    /    {size.Width} × {size.Height} px    /    {rate} fps";
        notice.Text=(clip.LimitReached?"임시 저장 한도에 도달해 촬영을 마쳤습니다.\n":"")+
            (fps==60?"60 fps GIF는 일부 앱에서 느리게 재생될 수 있습니다. 이때는 30 fps를 선택하세요.":"프레임을 줄여도 촬영 길이는 유지됩니다. 같은 장면은 한 프레임으로 합칩니다.");
        amount.Text="GIF 변환 준비 중…";
        cancellation=new CancellationTokenSource();
        work=ConvertAsync(work,cancellation,rate,scale);
    }
    async Task ConvertAsync(Task before,CancellationTokenSource source,int rate,int scale){
        var token=source.Token;
        string path=null;
        try{
            await before;
            token.ThrowIfCancellationRequested();
            path=Drafts.New(".gif");
            IProgress<int> progress=new Progress<int>(v=>{
                if(!closing&&source==cancellation)amount.Text=$"GIF 변환 중    {v}%";
            });
            long bytes=await Task.Run(()=>{
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536);
                GifWriter.Encode(clip,rate,scale,output,token,progress.Report);
                return output.Length;
            },token);
            token.ThrowIfCancellationRequested();
            draft=path;path=null;sizes[(rate,scale)]=bytes;
            amount.Text="저장 용량    "+LengthText(bytes);
            save.Enabled=copy.Enabled=true;Buttons();
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception ex){if(!token.IsCancellationRequested){amount.Text="변환 실패 · 다시 선택하세요";notice.Text=ex.Message;}}
        finally{
            if(path!=null)Drafts.Delete(path);
            if(cancellation==source)cancellation=null;
            source.Dispose();
        }
    }
    void SaveResult(bool clipboard){
        if(draft==null)return;
        string dest;
        if(clipboard)dest=App.Opt.Next(".gif");
        else{
            using var dialog=new SaveFileDialog{Filter="GIF 애니메이션|*.gif",InitialDirectory=App.Opt.Folder,FileName="Capture_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".gif"};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            dest=dialog.FileName;
            if(!Path.GetExtension(dest).Equals(".gif",StringComparison.OrdinalIgnoreCase))throw new IOException("GIF 확장자를 사용하세요.");
        }
        SafeFiles.Write(dest,s=>{using var input=File.OpenRead(draft);input.CopyTo(s);},!clipboard);
        if(clipboard){
            try{Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection{dest});}
            catch{Drafts.Delete(dest);throw;}
        }
        Close();
    }
}
