using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

static class FlowUI {
    public static readonly Color Base=Color.FromArgb(20,23,29),Panel=Color.FromArgb(32,36,44),
        High=Color.FromArgb(49,56,69),Ink=Color.FromArgb(235,240,248),Muted=Color.FromArgb(169,183,204),
        Mint=Color.FromArgb(113,230,202),Red=Color.FromArgb(255,115,126);
    public static readonly Icon Logo=Load(32),Small=Load(16),Large=Load(64);
    static Icon Load(int size){
        using var stream=typeof(FlowUI).Assembly.GetManifestResourceStream("CaptureFlow.ico");
        using var icon=new Icon(stream,size,size);
        return (Icon)icon.Clone();
    }
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    public static void Style(Form form){
        form.BackColor=Base;form.ForeColor=Ink;form.Icon=Logo;
        form.HandleCreated+=(_,_)=>{
            int dark=1,color=ColorTranslator.ToWin32(Base);
            DwmSetWindowAttribute(form.Handle,20,ref dark,4);
            DwmSetWindowAttribute(form.Handle,35,ref color,4);
        };
    }
    public static void Round(Graphics g,Rectangle r,int radius,Color color){
        if(r.Width<=1||r.Height<=1)return;
        int d=Math.Min(2*radius,Math.Min(r.Width,r.Height));
        using var path=new GraphicsPath();
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();
        using var brush=new SolidBrush(color);g.SmoothingMode=SmoothingMode.AntiAlias;g.FillPath(brush,path);
    }
    sealed class MenuRenderer:ToolStripSystemRenderer {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)=>e.Graphics.Clear(Panel);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            using var p=new Pen(High);e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(e.Item.Selected)Round(e.Graphics,new Rectangle(3,1,e.Item.Width-6,e.Item.Height-2),6,High);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            e.TextColor=e.Item.Selected?Mint:Ink;base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using var p=new Pen(High);e.Graphics.DrawLine(p,8,e.Item.Height/2,e.Item.Width-8,e.Item.Height/2);
        }
    }
    public static ContextMenuStrip Menu(){
        var m=new ContextMenuStrip{Renderer=new MenuRenderer(),ShowImageMargin=false,BackColor=Panel,ForeColor=Ink};
        m.ItemAdded+=(_,e)=>{if(e.Item is ToolStripMenuItem)e.Item.Padding=new Padding(10,6,10,6);};
        return m;
    }
}
// Keep status text on one baseline, even for long device or file errors.
sealed class FlowNote:Label {
    readonly ToolTip tip=new();
    const TextFormatFlags Flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
        TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis;
    public FlowNote(){AutoSize=false;UseMnemonic=false;DoubleBuffered=true;}
    protected override void OnPaint(PaintEventArgs e){
        TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,Flags);
    }
    protected override void OnMouseEnter(EventArgs e){
        string full=TextRenderer.MeasureText(Text,Font,Size.Empty,Flags).Width>Width?Text:null;
        tip.SetToolTip(this,full);
        base.OnMouseEnter(e);
    }
    protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
}
sealed class FlowAction:Button {
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Detail {get=>detail;set{detail=value;Invalidate();}}
    string detail;
    bool over;
    public FlowAction(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
        BackColor=FlowUI.High;ForeColor=FlowUI.Ink;DoubleBuffered=true;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Parent?.BackColor??FlowUI.Base);
        bool bold=BackColor==FlowUI.Mint||BackColor==FlowUI.Red;
        var fill=!Enabled?FlowUI.Panel:over?ControlPaint.Light(BackColor,.15f):BackColor;
        FlowUI.Round(g,new Rectangle(0,0,Width,Height),Math.Max(5,DeviceDpi/12),fill);
        var label=ClientRectangle;
        if(detail!=null){
            label.Y=8;label.Height=Height/2-5;
            using var note=new Font(Font.FontFamily,8.5f);
            TextRenderer.DrawText(g,detail,note,new Rectangle(0,Height/2,Width,Height/2-5),bold?FlowUI.Base:FlowUI.Muted,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        TextRenderer.DrawText(g,Text,Font,label,!Enabled?FlowUI.Muted:bold?FlowUI.Base:FlowUI.Ink,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),ForeColor,fill);
    }
}
sealed class FlowToggle:CheckBox {
    internal string Detail;
    public FlowToggle(){Cursor=Cursors.Hand;DoubleBuffered=true;AutoSize=false;SetStyle(ControlStyles.UserPaint,true);}
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);
        int h=Math.Min(Height-4,20*DeviceDpi/96),w=h*2,x=Width-w-2,y=(Height-h)/2;
        FlowUI.Round(g,new Rectangle(x,y,w,h),h,Checked&&Enabled?FlowUI.Mint:Color.FromArgb(73,84,104));
        g.FillEllipse(Checked&&Enabled?Brushes.Black:Brushes.White,x+3+(Checked?w-h:0),y+3,h-6,h-6);
        if(Detail!=null){
            var f=Parent?.FindForm()?.Font??Font;
            using var note=new Font(f.FontFamily,9f);
            TextRenderer.DrawText(g,Detail,note,new Rectangle(0,Height/2,x-8,Height/2-1),FlowUI.Muted,
                TextFormatFlags.Left|TextFormatFlags.Top|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        }
        TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-6,Detail==null?Height:Height/2),Enabled?FlowUI.Ink:FlowUI.Muted,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,FlowUI.Ink,BackColor);
    }
}
sealed class FlowCard:Panel {
    public FlowCard(){DoubleBuffered=true;BackColor=FlowUI.Panel;ForeColor=FlowUI.Ink;ResizeRedraw=true;}
    protected override void OnPaintBackground(PaintEventArgs e){
        e.Graphics.Clear(Parent?.BackColor??FlowUI.Base);
        FlowUI.Round(e.Graphics,ClientRectangle,DeviceDpi/7,BackColor);
        using var line=new Pen(Color.FromArgb(55,62,74));
        int pad=DeviceDpi/5;
        foreach(var row in Controls.OfType<FlowToggle>().OrderBy(r=>r.Top).Skip(1))
            e.Graphics.DrawLine(line,pad,row.Top-2,Width-pad,row.Top-2);
    }
}

sealed class NavButton:Button {
    internal int Glyph;
    internal bool Active;
    bool hot;
    public NavButton(){
        DoubleBuffered=true;Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(FlowUI.Panel);
        int P(int v)=>v*DeviceDpi/96;
        var color=Active?FlowUI.Mint:hot?FlowUI.Ink:FlowUI.Muted;
        if(Active||hot)FlowUI.Round(g,ClientRectangle,P(10),Active?Color.FromArgb(31,67,67):FlowUI.High);
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(P(14),Height/2f-P(11));g.ScaleTransform(DeviceDpi/96f,DeviceDpi/96f);
        using var pen=new Pen(color,1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        if(Glyph==0){g.DrawArc(pen,3,3,16,16,-56,292);g.DrawLine(pen,11,1,11,10);}
        if(Glyph==1){
            g.DrawRectangle(pen,2,6,18,13);g.DrawEllipse(pen,8,9,6,6);
            g.DrawLines(pen,new Point[]{new(6,6),new(8,3),new(14,3),new(16,6)});
        }
        if(Glyph==2){
            g.DrawRectangle(pen,1,5,20,13);g.DrawLine(pen,7,15,15,15);
            for(int y=8;y<=11;y+=3)for(int x=5;x<20;x+=4)g.DrawLine(pen,x,y,x+.5f,y);
        }
        g.Restore(state);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(P(46),0,Width-P(48),Height),color,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4));
    }
}
sealed class KeyRow:Control {
    internal string Chord;
    public KeyRow(){DoubleBuffered=true;ResizeRedraw=true;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;var right=Width;
        int P(int n)=>n*DeviceDpi/96;
        foreach(string part in Chord.Split(' ').Reverse()){
            int w=Math.Max(P(34),TextRenderer.MeasureText(part,Font).Width+P(15));
            var r=new Rectangle(right-w,(Height-P(30))/2,w,P(30));
            FlowUI.Round(g,r,P(6),FlowUI.High);
            TextRenderer.DrawText(g,part,Font,r,FlowUI.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            right-=w+P(6);
        }
        TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,right,Height),FlowUI.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
    }
}

sealed class ModeButton:Button {
    internal int Mode;
    internal bool Active;
    bool hot;
    public ModeButton(){
        DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;Margin=new Padding(2);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(FlowUI.Panel);
        int P(int v)=>v*DeviceDpi/96;
        var accent=Mode==4?FlowUI.Red:FlowUI.Mint;
        Color fg=Active?accent:Mode==4?FlowUI.Red:FlowUI.Ink;
        if(Active||hot)FlowUI.Round(g,ClientRectangle,P(9),Active?(Mode==4?Color.FromArgb(80,43,54):Color.FromArgb(30,68,66)):FlowUI.High);
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(P(8),Height/2f-P(10));g.ScaleTransform(DeviceDpi/96f,DeviceDpi/96f);
        using var pen=new Pen(fg,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        switch(Mode){
            case 0:pen.DashStyle=DashStyle.Dash;g.DrawRectangle(pen,2,3,16,14);break;
            case 1:g.DrawRectangle(pen,1,3,18,14);g.DrawLine(pen,1,7,19,7);break;
            case 2:g.DrawRectangle(pen,1,3,18,12);g.DrawLine(pen,10,15,10,18);g.DrawLine(pen,6,18,14,18);break;
            case 3:g.DrawBezier(pen,3,16,12,20,23,8,15,4);g.DrawBezier(pen,15,4,6,0,-4,15,9,15);break;
            case 4:using(var b=new SolidBrush(FlowUI.Red))g.FillEllipse(b,4,4,12,12);break;
            case 5:
                g.DrawRectangle(pen,2,4,14,13);
                g.DrawLines(pen,new Point[]{new(5,1),new(19,1),new(19,14)});
                g.DrawPolygon(pen,new Point[]{new(7,8),new(11,10),new(7,13)});break;
            case 6:g.DrawLine(pen,4,4,16,16);g.DrawLine(pen,16,4,4,16);break;
        }
        g.Restore(state);
        bool compact=Width<P(96);
        bool chord=Width>=P(126);
        string key=Mode==6?"Esc":(chord?"Alt+":"")+(Mode+1);
        int k=Mode==6?P(34):chord?P(48):P(22);
        var label=new Rectangle(P(29),0,Math.Max(1,Width-P(32)-(compact?0:k+P(5))),Height);
        TextRenderer.DrawText(g,Text,Font,label,fg,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        if(!compact){
            var r=new Rectangle(Width-k-P(6),(Height-P(24))/2,k,P(24));
            FlowUI.Round(g,r,P(5),FlowUI.Base);
            TextRenderer.DrawText(g,key,Font,r,Active?fg:FlowUI.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        }
    }
}
