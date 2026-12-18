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
    Bitmap desktop,dim;
    Point anchor;
    bool drag;
    int mode;
    readonly List<Point> path=new();
    FreehandMask mask;
    void ClearPath(){path.Clear();mask=null;box=Rectangle.Empty;}
    void Append(Point p){
        p=new Point(Math.Clamp(p.X,0,screen.Width-1),Math.Clamp(p.Y,0,screen.Height-1));
        if(path.Count>0&&path[^1]==p)return;
        var pixel=new Rectangle(p,new Size(1,1));
        box=path.Count==0?pixel:Rectangle.Union(box,pixel);
        path.Add(p);mask=null;
    }
    FreehandMask Mask()=>mask??=new FreehandMask(path,box);
    FlowLayoutPanel tools=new(){AutoSize=true,BackColor=FlowUI.Panel,Padding=new Padding(6),WrapContents=false};
    public Bitmap Result;
    public Rectangle Area {get;private set;}
    protected override Size DefaultMaximumSize=>new Size(65535,65535);
    readonly bool AllowVideo;
    public Selector(bool video,bool allowVideo=true){
        AllowVideo=allowVideo;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        TopMost=true;ShowInTaskbar=false;SetStyle(ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint,true);KeyPreview=true;Cursor=Cursors.Cross;
        desktop=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(desktop))g.CopyFromScreen(screen.Location,Point.Empty,screen.Size);
        dim=desktop.Clone(new Rectangle(Point.Empty,screen.Size),PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(dim))
        using(var shade=new SolidBrush(Color.FromArgb(104,6,12,26)))g.FillRectangle(shade,0,0,dim.Width,dim.Height);
        Bounds=screen;
        Controls.Add(tools);
        foreach(string name in new[]{"영역   1","창   2","전체   3","자유형   4","●  녹화   5","닫기   Esc"}){
            int id=tools.Controls.Count;
            var b=new FlowAction{Text=name,Margin=new Padding(2),AutoSize=false,Size=new Size(96*DeviceDpi/96,38*DeviceDpi/96),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,ForeColor=Color.White};
            b.FlatAppearance.BorderSize=0;b.Click+=(_,_)=>SelectMode(id);tools.Controls.Add(b);
        }
        Shown+=(_,_)=>{
            tools.Controls[4].Visible=AllowVideo;
            Bounds=screen;
            var r=Screen.FromPoint(Cursor.Position).Bounds;
            tools.Location=new Point(r.X-screen.X+(r.Width-tools.Width)/2,r.Y-screen.Y+18);
        };
        SelectMode(video?4:0);
    }
    public void Video(){if(!drag)SelectMode(4);}
    void SelectMode(int i){
        if(i==4&&!AllowVideo)return;
        if(i==5){Close();return;}
        mode=i;ClearPath();
        for(int j=0;j<6;j++)tools.Controls[j].BackColor=i==j?(i==4?FlowUI.Red:FlowUI.Mint):tools.BackColor;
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
        drag=false;ClearPath();tools.Show();Invalidate();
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
        drag=true;Capture=true;tools.Hide();anchor=e.Location;ClearPath();
        if(mode==3)Append(anchor);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(!drag&&mode!=1)return;
        var old=box;
        if(mode==1)box=WindowAt(e.Location);
        else if(mode==3){
            if(path[^1]==e.Location)return;
            Append(e.Location);
        }else box=Geo.Box(anchor,e.Location);
        if(mode!=3&&box==old)return;
        using var dirty=new Region();
        dirty.MakeEmpty();
        foreach(var r in new[]{old,box}){
            if(r.Width<=0||r.Height<=0)continue;
            dirty.Union(Rectangle.Inflate(r,3,3));
        }
        var common=Rectangle.Intersect(old,box);
        if(mode!=3&&common.Width>6&&common.Height>6)dirty.Exclude(Rectangle.Inflate(common,-3,-3));
        foreach(var r in new[]{old,box})
            if(r.Width>0&&r.Height>0)dirty.Union(Badge(r));
        Invalidate(dirty);
    }
    Rectangle Badge(Rectangle r){
        int h=Font.Height+10;
        return new Rectangle(Math.Clamp(r.Left,0,Math.Max(0,ClientSize.Width-176)),Math.Max(0,r.Top-h-5),176,h);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(!drag)return;
        if(e.Button!=MouseButtons.Left)return;
        if(mode==3)Append(e.Location);
        drag=false;Capture=false;
        Finish(mode==3?box:Geo.Box(anchor,e.Location));
    }
    void Finish(Rectangle r){
        r=Rectangle.Intersect(r,new Rectangle(Point.Empty,screen.Size));
        if(r.Width<(mode==4?16:2)||r.Height<(mode==4?16:2)||mode==3&&!Mask().HasInterior){
            ClearPath();tools.Show();Invalidate();return;
        }
        if(mode==4)Area=new Rectangle(r.X+screen.X,r.Y+screen.Y,r.Width&~1,r.Height&~1);
        else if(mode==3){
            Result=Mask().Extract(desktop);
        }else Result=desktop.Clone(r,PixelFormat.Format32bppArgb);
        Close();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        // The DC retains the true update region even when ClipRectangle spans the screen.
        void Blit(Bitmap source,Rectangle r){
            r=Rectangle.Intersect(e.ClipRectangle,r);
            if(r.Width>0&&r.Height>0)g.DrawImage(source,r,r,GraphicsUnit.Pixel);
        }
        if(box.Width<=0||box.Height<=0){Blit(dim,e.ClipRectangle);return;}
        using var pen=new Pen(mode==4?FlowUI.Red:FlowUI.Mint,2);
        if(mode==3){
            if(path.Count<3||!Mask().HasInterior)Blit(dim,e.ClipRectangle);
            else{
                using var shape=Mask().Shape();
                var state=g.Save();g.SetClip(shape,CombineMode.Exclude);Blit(dim,ClientRectangle);g.Restore(state);
                state=g.Save();g.SetClip(shape,CombineMode.Intersect);Blit(desktop,box);g.Restore(state);
            }
            if(path.Count>1){
                g.DrawLines(pen,path.ToArray());
                if(path.Count>2){
                    pen.DashStyle=DashStyle.Dash;
                    g.DrawLine(pen,path[^1],path[0]);
                }
            }
        }else{
            Blit(dim,new Rectangle(0,0,Width,box.Top));
            Blit(dim,new Rectangle(0,box.Bottom,Width,Height-box.Bottom));
            Blit(dim,new Rectangle(0,box.Top,box.Left,box.Height));
            Blit(dim,new Rectangle(box.Right,box.Top,Width-box.Right,box.Height));
            Blit(desktop,box);
            g.DrawRectangle(pen,box);
        }
        var badge=Badge(box);
        using var bg=new SolidBrush(FlowUI.Panel);
        g.FillRectangle(bg,badge);
        TextRenderer.DrawText(g,(mode==4?"REC  ":"")+box.Width+" × "+box.Height,Font,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool disposing){if(disposing){desktop?.Dispose();dim?.Dispose();}base.Dispose(disposing);}
}
