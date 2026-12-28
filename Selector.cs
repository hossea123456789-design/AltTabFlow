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
    public bool Gif=>mode==5;
    bool Recording=>mode==4||Gif;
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
    public Selector(bool video,bool allowVideo=true,bool gif=false){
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
        foreach(string name in new[]{"영역","창","전체","자유형","MP4","GIF","닫기"}){
            int id=tools.Controls.Count;
            var b=new ModeButton{Text=name,Mode=id,AccessibleName=name+" "+(id==6?"Esc":"Alt+"+(id+1))};
            b.FlatAppearance.BorderSize=0;b.Click+=(_,_)=>SelectMode(id);tools.Controls.Add(b);
        }
        Shown+=(_,_)=>{
            tools.Controls[4].Visible=tools.Controls[5].Visible=AllowVideo;
            Bounds=screen;
            var r=Screen.FromPoint(Cursor.Position).Bounds;
            int count=AllowVideo?7:5;
            int width=Math.Min(132*DeviceDpi/96,(r.Width-36)/count-4);
            foreach(Control c in tools.Controls)c.Size=new Size(width,42*DeviceDpi/96);
            tools.PerformLayout();
            tools.Location=new Point(r.X-screen.X+(r.Width-tools.Width)/2,r.Y-screen.Y+18);
            using var border=new GraphicsPath();
            int d=Math.Min(26*DeviceDpi/96,tools.Height-1);
            border.AddArc(0,0,d,d,180,90);border.AddArc(tools.Width-d,0,d,d,270,90);
            border.AddArc(tools.Width-d,tools.Height-d,d,d,0,90);border.AddArc(0,tools.Height-d,d,d,90,90);
            border.CloseFigure();tools.Region=new Region(border);
        };
        SelectMode(gif&&allowVideo?5:video&&allowVideo?4:0);
    }
    public void Video(){if(!drag)SelectMode(4);}
    void SelectMode(int i){
        if((i==4||i==5)&&!AllowVideo)return;
        if(i==6){Close();return;}
        mode=i;ClearPath();
        foreach(ModeButton b in tools.Controls){b.Active=b.Mode==i;b.Invalidate();}
        if(i==2)Finish(new Rectangle(Point.Empty,screen.Size));
        else Invalidate();
    }
    // Handle WM_SYSKEYDOWN before Windows treats Alt as a menu mnemonic.
    // This shortcut exists only in the picker, never in the global key hook.
    bool ModeKey(Keys key){
        var mods=key&Keys.Modifiers;
        if(mods!=Keys.None&&mods!=Keys.Alt)return false;
        var digit=key&Keys.KeyCode;
        int index;
        if(digit>=Keys.D1&&digit<=Keys.D6)index=(int)digit-(int)Keys.D1;
        else if(digit>=Keys.NumPad1&&digit<=Keys.NumPad6)index=(int)digit-(int)Keys.NumPad1;
        else return false;
        if(!drag)SelectMode(index);
        return true;
    }
    internal void CancelSelection(){
        if(Disposing||IsDisposed)return;
        drag=false;ClearPath();
        if(Capture)Capture=false;
        Close();
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(ModeKey(key))return true;
        if((key&Keys.KeyCode)==Keys.Escape){CancelSelection();return true;}
        if(key==Keys.Tab&&!drag){tools.Visible=!tools.Visible;return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(!drag||Capture||Disposing||IsDisposed)return;
        drag=false;ClearPath();tools.Show();Invalidate();
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(ModeKey(e.KeyData)){e.SuppressKeyPress=true;return;}
        if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;CancelSelection();return;}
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
        if(r.Width<(Recording?16:2)||r.Height<(Recording?16:2)||mode==3&&!Mask().HasInterior){
            ClearPath();tools.Show();Invalidate();return;
        }
        if(Gif)Area=new Rectangle(r.X+screen.X,r.Y+screen.Y,r.Width,r.Height);
        else if(mode==4)Area=new Rectangle(r.X+screen.X,r.Y+screen.Y,r.Width&~1,r.Height&~1);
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
        using var pen=new Pen(Recording?FlowUI.Red:FlowUI.Mint,2);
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
        TextRenderer.DrawText(g,(Gif?"GIF  ":mode==4?"REC  ":"")+box.Width+" × "+box.Height,Font,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool disposing){if(disposing){desktop?.Dispose();dim?.Dispose();}base.Dispose(disposing);}
}
