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
sealed class FlowAction:Button {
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
        TextRenderer.DrawText(g,Text,Font,ClientRectangle,!Enabled?FlowUI.Muted:bold?FlowUI.Base:FlowUI.Ink,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),ForeColor,fill);
    }
}
sealed class FlowToggle:CheckBox {
    public FlowToggle(){Cursor=Cursors.Hand;DoubleBuffered=true;AutoSize=false;SetStyle(ControlStyles.UserPaint,true);}
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);
        int h=Math.Min(Height-4,20*DeviceDpi/96),w=h*2,x=Width-w-2,y=(Height-h)/2;
        FlowUI.Round(g,new Rectangle(x,y,w,h),h,Checked&&Enabled?FlowUI.Mint:Color.FromArgb(73,84,104));
        g.FillEllipse(Checked&&Enabled?Brushes.Black:Brushes.White,x+3+(Checked?w-h:0),y+3,h-6,h-6);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-6,Height),Enabled?FlowUI.Ink:FlowUI.Muted,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,FlowUI.Ink,BackColor);
    }
}
sealed class FlowCard:Panel {
    public FlowCard(){DoubleBuffered=true;BackColor=FlowUI.Panel;ForeColor=FlowUI.Ink;ResizeRedraw=true;}
    protected override void OnPaintBackground(PaintEventArgs e){
        e.Graphics.Clear(Parent?.BackColor??FlowUI.Base);
        FlowUI.Round(e.Graphics,ClientRectangle,DeviceDpi/7,BackColor);
    }
}
