using System.Diagnostics;
using System.Runtime.InteropServices;
class RecordingBar:Form {
    [DllImport("user32.dll")]static extern bool SetWindowDisplayAffinity(IntPtr handle,uint affinity);
    readonly System.Windows.Forms.Timer timer=new(){Interval=250};
    readonly Stopwatch clock=new();
    protected override bool ShowWithoutActivation=>true;
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){Close();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    public RecordingBar(Rectangle area,Recorder recorder){
        FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;
        BackColor=FlowUI.Panel;ForeColor=Color.White;
        StartPosition=FormStartPosition.Manual;ClientSize=new Size(456,48);Padding=new Padding(5);
        var screen=Screen.FromRectangle(area).WorkingArea;
        int x=Math.Clamp(area.Left+(area.Width-Width)/2,screen.Left,Math.Max(screen.Left,screen.Right-Width));
        int y=area.Top-Height-8;
        if(y<screen.Top)y=area.Bottom+8;
        if(y+Height>screen.Bottom)y=screen.Top+12;
        Location=new Point(x,y);
        var label=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="녹화 준비 중…"};
        var stop=new FlowAction{Dock=DockStyle.Right,Width=86,BackColor=FlowUI.Red,ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Text="■ 종료"};
        stop.Click+=(_,_)=>{recorder.Stop();stop.Enabled=false;stop.Text="종료 중";};
        var discard=new FlowAction{Dock=DockStyle.Right,Width=62,FlatStyle=FlatStyle.Flat,Text="폐기"};
        discard.Click+=(_,_)=>{recorder.Cancel();Close();};
        Controls.Add(label);Controls.Add(discard);Controls.Add(stop);
        timer.Tick+=(_,_)=>{
            if(recorder.Stopped){label.Text="종료 중…";stop.Enabled=false;return;}
            if(!recorder.FirstFrame.IsCompletedSuccessfully)return;
            if(!clock.IsRunning)clock.Start();
            label.Text=(recorder.Gif?"GIF":"MP4")+"  "+recorder.Fps+" fps   ●  "+clock.Elapsed.ToString(@"hh\:mm\:ss")+(recorder.SystemSound?"   PC":"")+(recorder.Microphone?"   MIC":"")+(!recorder.SystemSound&&!recorder.Microphone?"   무음":"");
        };
        Shown+=(_,_)=>{if(!SetWindowDisplayAffinity(Handle,0x11)&&Bounds.IntersectsWith(area))Hide();timer.Start();};
        FormClosing+=(_,_)=>{if(!recorder.Stopped)recorder.Cancel();};Disposed+=(_,_)=>timer.Dispose();
    }
}

// Outline windows stay outside the encoded rectangle and never take mouse input.
sealed class RecordFrame:IDisposable {
    sealed class Edge:Form {
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x20|0x80;return p;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=-1;return;}
            base.WndProc(ref m);
        }
        protected override Size DefaultMinimumSize=>Size.Empty;
    }
    readonly List<Form> edges=new();
    public RecordFrame(Rectangle r){
        void Line(int x,int y,int w,int h){
            var edge=new Edge{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,TopMost=true,BackColor=Color.FromArgb(245,61,77),AutoScaleMode=AutoScaleMode.None};
            edges.Add(edge);edge.Show();edge.Bounds=new Rectangle(x,y,w,h);
        }
        Line(r.X-3,r.Y-3,r.Width+6,3);Line(r.X-3,r.Bottom,r.Width+6,3);
        Line(r.X-3,r.Y,3,r.Height);Line(r.Right,r.Y,3,r.Height);
    }
    public void Dispose(){foreach(var edge in edges)edge.Dispose();}
    static int lastFps=20;
    public static bool Confirm(Rectangle r,Recorder recorder){
        bool gif=recorder.Gif;
        using var f=new Form{Text=gif?"GIF 캡처":"MP4 녹화",FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
            StartPosition=FormStartPosition.Manual,TopMost=true,ClientSize=new Size(504,gif?194:258),AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi};
        FlowUI.Style(f);
        f.SuspendLayout();
        void Note(string text,Color color,int top,int height)=>f.Controls.Add(new Label{ForeColor=color,Text=text,
            TextAlign=ContentAlignment.MiddleLeft,Bounds=new Rectangle(22,top,462,height)});
        Note($"●   {r.Width} × {r.Height} px      빨간 테두리 안쪽을 녹화합니다.",FlowUI.Red,12,32);
        var pc=new FlowToggle{Text="PC 소리",Bounds=new Rectangle(24,142,202,36)};
        var mic=new FlowToggle{Text="마이크",Bounds=new Rectangle(264,142,212,36)};
        int selected=gif?60:lastFps;
        if(gif){
            pc.Dispose();mic.Dispose();
            var fit=GifClip.Fit(r.Size);
            Note($"GIF    {fit.Width} × {fit.Height} px    /    60 fps    /    무음",FlowUI.Mint,53,30);
            Note("촬영 후 프레임과 크기를 조절하고 용량을 확인하세요.",FlowUI.Muted,83,30);
        }else{
            var rate=new Label{Bounds=new Rectangle(23,101,462,32),ForeColor=FlowUI.Muted,TextAlign=ContentAlignment.MiddleLeft};
            f.Controls.Add(rate);
            var choices=new List<FlowAction>();
            void SelectRate(int fps){
                selected=fps;
                foreach(var btn in choices)btn.BackColor=(int)btn.Tag==fps?FlowUI.Mint:FlowUI.High;
                double mb=Recorder.Bitrate(r.Width,r.Height,fps)/1e6;
                rate.Text=$"H.264    {mb:0.#} Mbps    ·    영상 약 {mb*7.5:0.#} MB/분"+(fps==60?"    ·    하드웨어 가속 우선":"");
            }
            foreach(var (title,fps) in new[]{("저부하   20 fps",20),("균형   30 fps",30),("고성능   60 fps",60)}){
                var b=new FlowAction{Bounds=new Rectangle(22+choices.Count*156,54,148,41),Text=title,Tag=fps};
                b.Click+=(_,_)=>SelectRate(fps);
                choices.Add(b);f.Controls.Add(b);
            }
            SelectRate(selected);
            f.Controls.AddRange([pc,mic]);
        }
        int y=gif?130:194;
        var cancel=new FlowAction{Text="취소  Esc",Bounds=new Rectangle(178,y,130,42),DialogResult=DialogResult.Cancel};
        var start=new FlowAction{Text=gif?"●  GIF 촬영 시작":"●  녹화 시작",Bounds=new Rectangle(320,y,162,42),DialogResult=DialogResult.OK,BackColor=FlowUI.Red};
        f.Controls.AddRange([cancel,start]);f.CancelButton=cancel;f.AcceptButton=start;
        f.ResumeLayout(true);
        var screen=Screen.FromRectangle(r).WorkingArea;
        f.Load+=(_,_)=>f.Location=new Point(Math.Clamp(r.X+(r.Width-f.Width)/2,screen.Left,Math.Max(screen.Left,screen.Right-f.Width)),
            Math.Clamp(r.Top-f.Height-10>=screen.Top?r.Top-f.Height-10:r.Bottom+10,screen.Top,Math.Max(screen.Top,screen.Bottom-f.Height)));
        if(f.ShowDialog()!=DialogResult.OK)return false;
        recorder.Fps=selected;
        if(!gif){lastFps=selected;recorder.SystemSound=pc.Checked;recorder.Microphone=mic.Checked;}
        return true;
    }
}
