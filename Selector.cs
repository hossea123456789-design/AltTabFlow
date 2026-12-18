using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

class Selector:Form {
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr window,uint cmd);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT r);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out RECT rect,int size);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int val,int size);
    struct RECT{public int L,T,R,B;}
    Rectangle screen=SystemInformation.VirtualScreen,box;
    Bitmap desktop;
    Point anchor;
    bool drag;
    int mode;
    List<Point> path=new();
    FlowLayoutPanel tools=new(){AutoSize=true,BackColor=Color.FromArgb(28,36,54),Padding=new Padding(6),WrapContents=false};
    public Bitmap Result;
    public Rectangle Area {get;private set;}
    protected override Size DefaultMaximumSize=>new Size(65535,65535);
    public Selector(bool video){
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;KeyPreview=true;Cursor=Cursors.Cross;
        desktop=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(desktop))g.CopyFromScreen(screen.Location,Point.Empty,screen.Size);
        Bounds=screen;
        Controls.Add(tools);
        foreach(string name in new[]{"영역  1","창  2","전체  3","자유  4","● 녹화  5","취소  Esc"}){
            int id=tools.Controls.Count;
            var b=new Button{Text=name,AutoSize=true,Height=36,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,ForeColor=Color.White};
            b.FlatAppearance.BorderSize=0;b.Click+=(_,_)=>SelectMode(id);tools.Controls.Add(b);
        }
        Shown+=(_,_)=>{
            Bounds=screen;
            var r=Screen.FromPoint(Cursor.Position).Bounds;
            tools.Location=new Point(r.X-screen.X+(r.Width-tools.Width)/2,r.Y-screen.Y+18);
        };
        SelectMode(video?4:0);
    }
    public void Video(){if(!drag)SelectMode(4);}
    void SelectMode(int i){
        if(i==5){Close();return;}
        mode=i;box=Rectangle.Empty;path.Clear();
        for(int j=0;j<6;j++)tools.Controls[j].BackColor=i==j?(i==4?Color.Firebrick:App.Accent):tools.BackColor;
        if(i==2)Finish(new Rectangle(Point.Empty,screen.Size));
        else Invalidate();
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){Close();return true;}
        if(key==Keys.Tab&&!drag){tools.Visible=!tools.Visible;return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(!drag||Capture||Disposing||IsDisposed)return;
        drag=false;path.Clear();box=Rectangle.Empty;tools.Show();Invalidate();
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.KeyCode==Keys.Escape)Close();
        else if(!drag&&e.KeyCode>=Keys.D1&&e.KeyCode<=Keys.D5)SelectMode((int)e.KeyCode-(int)Keys.D1);
        base.OnKeyDown(e);
    }
    Rectangle WindowAt(Point p){
        for(IntPtr h=GetWindow(Handle,2);h!=0;h=GetWindow(h,2)){
            if(!IsWindowVisible(h)||IsIconic(h)||DwmGetWindowAttribute(h,14,out int hidden,4)==0&&hidden!=0)continue;
            if(DwmGetWindowAttribute(h,9,out RECT q,16)!=0&&!GetWindowRect(h,out q))continue;
            var r=Rectangle.FromLTRB(q.L-screen.X,q.T-screen.Y,q.R-screen.X,q.B-screen.Y);
            if(r.Contains(p))return Rectangle.Intersect(ClientRectangle,r);
        }
        return default;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left){Close();return;}
        if(mode==1){Finish(WindowAt(e.Location));return;}
        drag=true;Capture=true;tools.Hide();anchor=e.Location;path.Clear();path.Add(anchor);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(mode==1)box=WindowAt(e.Location);
        if(drag){
            if(mode==3){path.Add(e.Location);box=Envelope();}
            else box=Geo.Box(anchor,e.Location);
        }
        Invalidate();
    }
    Rectangle Envelope()=>Rectangle.FromLTRB(path.Min(p=>p.X),path.Min(p=>p.Y),path.Max(p=>p.X)+1,path.Max(p=>p.Y)+1);
    protected override void OnMouseUp(MouseEventArgs e){
        if(!drag)return;
        drag=false;Capture=false;
        Finish(mode==3?Envelope():Geo.Box(anchor,e.Location));
    }
    void Finish(Rectangle r){
        r=Rectangle.Intersect(r,new Rectangle(Point.Empty,screen.Size));
        if(r.Width<(mode==4?16:2)||r.Height<(mode==4?16:2)||mode==3&&path.Count<3){tools.Show();return;}
        if(mode==4)Area=new Rectangle(r.X+screen.X,r.Y+screen.Y,r.Width&~1,r.Height&~1);
        else if(mode==3){
            Result=new Bitmap(r.Width,r.Height);
            using var g=Graphics.FromImage(Result);using var shape=new GraphicsPath();
            shape.AddPolygon(path.ToArray());g.TranslateTransform(-r.X,-r.Y);g.SetClip(shape);g.DrawImageUnscaled(desktop,0,0);
        }else Result=desktop.Clone(r,PixelFormat.Format32bppArgb);
        Close();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.DrawImageUnscaled(desktop,0,0);
        using var shade=new SolidBrush(Color.FromArgb(105,0,0,0));
        using var pen=new Pen(mode==4?Color.OrangeRed:Color.White,2);
        using var shape=new GraphicsPath();
        if(mode==3&&path.Count>2)shape.AddPolygon(path.ToArray());else if(box.Width>0&&box.Height>0)shape.AddRectangle(box);
        if(shape.PointCount>0)g.SetClip(shape,CombineMode.Exclude);
        g.FillRectangle(shade,ClientRectangle);g.ResetClip();
        if(shape.PointCount>0){
            g.DrawPath(pen,shape);
            string s=(mode==4?"REC  ":"")+box.Width+" × "+box.Height;
            TextRenderer.DrawText(g,s,Font,new Point(Math.Max(0,box.X),Math.Max(0,box.Y-28)),Color.White,Color.Black);
        }
    }
    protected override void Dispose(bool disposing){if(disposing)desktop?.Dispose();base.Dispose(disposing);}
}
