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
        StartPosition=FormStartPosition.Manual;ClientSize=new Size(378,48);Padding=new Padding(5);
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
            label.Text="●  "+clock.Elapsed.ToString(@"hh\:mm\:ss")+(recorder.SystemSound?"   PC":"")+(recorder.Microphone?"   MIC":"")+(!recorder.SystemSound&&!recorder.Microphone?"   무음":"");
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
    public static bool Confirm(Rectangle r,Recorder recorder){
        using var f=new Form{Text="녹화 영역 확인",FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.Manual,TopMost=true,BackColor=Color.White,ClientSize=new Size(470,145)};
        FlowUI.Style(f);
        var screen=Screen.FromRectangle(r).WorkingArea;
        f.Location=new Point(Math.Clamp(r.X+(r.Width-f.Width)/2,screen.Left,Math.Max(screen.Left,screen.Right-f.Width)),
            Math.Clamp(r.Top-f.Height-10>=screen.Top?r.Top-f.Height-10:r.Bottom+10,screen.Top,Math.Max(screen.Top,screen.Bottom-f.Height)));
        f.Controls.Add(new Label{ForeColor=FlowUI.Red,Text=$"{r.Width} × {r.Height} px      빨간 테두리 안쪽을 녹화합니다.",AutoSize=true,Location=new Point(20,14)});
        var pc=new FlowToggle{Text="PC 소리",Bounds=new Rectangle(20,46,192,32)};
        var mic=new FlowToggle{Text="마이크",Bounds=new Rectangle(250,46,200,32)};
        var cancel=new FlowAction{Text="취소  Esc",Bounds=new Rectangle(178,92,116,38),DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
        var start=new FlowAction{Text="●  녹화 시작",Bounds=new Rectangle(308,92,142,38),DialogResult=DialogResult.OK,BackColor=FlowUI.Red,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        f.Controls.AddRange([pc,mic,cancel,start]);f.CancelButton=cancel;f.AcceptButton=start;
        if(f.ShowDialog()!=DialogResult.OK)return false;
        recorder.SystemSound=pc.Checked;recorder.Microphone=mic.Checked;
        return true;
    }
}
