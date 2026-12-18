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
        BackColor=Color.FromArgb(32,40,55);ForeColor=Color.White;
        StartPosition=FormStartPosition.Manual;ClientSize=new Size(230,48);Padding=new Padding(5);
        var screen=Screen.FromRectangle(area).WorkingArea;
        int x=Math.Clamp(area.Left+(area.Width-Width)/2,screen.Left,Math.Max(screen.Left,screen.Right-Width));
        int y=area.Top-Height-8;
        if(y<screen.Top)y=area.Bottom+8;
        if(y+Height>screen.Bottom)y=screen.Top+12;
        Location=new Point(x,y);
        var label=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="녹화 준비 중…"};
        var stop=new Button{Dock=DockStyle.Right,Width=86,BackColor=Color.Firebrick,ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Text="■ 종료"};
        stop.Click+=(_,_)=>{recorder.Stop();stop.Enabled=false;stop.Text="저장 중";};
        Controls.Add(label);Controls.Add(stop);
        timer.Tick+=(_,_)=>{
            if(recorder.Stopped){label.Text="종료 중…";stop.Enabled=false;return;}
            if(!recorder.FirstFrame.IsCompletedSuccessfully)return;
            if(!clock.IsRunning)clock.Start();
            label.Text="●  REC  "+clock.Elapsed.ToString(@"hh\:mm\:ss");
        };
        Shown+=(_,_)=>{if(!SetWindowDisplayAffinity(Handle,0x11)&&Bounds.IntersectsWith(area))Hide();timer.Start();};
        FormClosing+=(_,_)=>recorder.Stop();Disposed+=(_,_)=>timer.Dispose();
    }
}
