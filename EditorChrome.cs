using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

partial class Editor {
    static readonly Color Surface=Color.FromArgb(32,36,44),CanvasColor=Color.FromArgb(20,23,29),
        LightInk=Color.FromArgb(226,231,239),Mint=Color.FromArgb(113,230,202);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        int dark=1,color=ColorTranslator.ToWin32(Surface);
        DwmSetWindowAttribute(Handle,20,ref dark,4);
        DwmSetWindowAttribute(Handle,35,ref color,4);
    }
    sealed class ChromeRenderer:ToolStripProfessionalRenderer {
        public ChromeRenderer(){RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
            if(e.ToolStrip is ToolStripDropDown){base.OnRenderToolStripBackground(e);return;}
            e.Graphics.Clear(Surface);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            if(e.ToolStrip is ToolStripDropDown)base.OnRenderToolStripBorder(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            int mid=e.Item.Width/2;
            using var p=new Pen(Color.FromArgb(65,71,83));
            e.Graphics.DrawLine(p,mid,e.Item.Height/4,mid,e.Item.Height*3/4);
        }
        protected override void OnRenderOverflowButtonBackground(ToolStripItemRenderEventArgs e){
            TextRenderer.DrawText(e.Graphics,"»",e.Item.Font,new Rectangle(Point.Empty,e.Item.Size),Mint,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }
    // Draw at the actual button size so icons stay sharp on mixed-DPI desktops.
    sealed class GlyphButton:ToolStripButton {
        public Color Swatch;
        public string Caption="";
        public GlyphButton(string name,string hint):base(name){
            AutoSize=false;DisplayStyle=ToolStripItemDisplayStyle.None;
            AccessibleName=name;ToolTipText=hint==""?name:name+"    "+hint;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var state=g.Save();
            try{
                bool primary=Text=="복사";
                var fill=primary?(Selected?Color.FromArgb(157,246,222):Mint):
                    Checked?Color.FromArgb(37,78,76):Pressed?Color.FromArgb(72,80,96):
                    Selected?Color.FromArgb(55,62,76):Surface;
                var fg=primary?CanvasColor:Checked?Mint:Enabled?LightInk:Color.FromArgb(109,118,132);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float r=Math.Min(Height/2f,Width/2f),w=Width-1,h=Height-1;
                if(r<2)return;
                using var shape=new GraphicsPath();
                shape.AddArc(0,0,r,r,180,90);shape.AddArc(w-r,0,r,r,270,90);
                shape.AddArc(w-r,h-r,r,r,0,90);shape.AddArc(0,h-r,r,r,90,90);shape.CloseFigure();
                using var bg=new SolidBrush(fill);g.FillPath(bg,shape);
                float scale=Height/38f;
                float x=Caption==""?Width/2f-12*scale:9*scale;
                if(Text=="굵기")x=-100;
                if(Caption!=""){
                    int left=Text=="굵기"?0:(int)(x+27*scale);
                    TextRenderer.DrawText(g,Caption,Font,new Rectangle(left,0,Width-left-(Text=="굵기"?0:4),Height),fg,
                        TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
                }
                if(Text=="굵기")return;
                g.TranslateTransform(x,Height/2f-12*scale);g.ScaleTransform(scale,scale);
                using var p=new Pen(fg,1.75f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                using var brush=new SolidBrush(fg);
                void Lines(params Point[] pts)=>g.DrawLines(p,pts);
                void Line(int a,int b,int c,int d)=>g.DrawLine(p,a,b,c,d);
                switch(Text){
                    case "새 캡처":
                    case "글자 인식":
                        Lines(new(3,8),new(3,4),new(8,4));Lines(new(16,4),new(21,4),new(21,8));
                        Lines(new(3,16),new(3,20),new(8,20));Lines(new(16,20),new(21,20),new(21,16));
                        if(Text=="새 캡처"){Line(8,12,16,12);Line(12,8,12,16);}
                        else{Line(8,8,16,8);Line(12,8,12,16);Line(10,16,14,16);}break;
                    case "펜":
                        Lines(new(4,20),new(5,15),new(17,3),new(21,7),new(9,19),new(4,20));Line(14,6,18,10);break;
                    case "사각형":g.DrawRectangle(p,3,5,18,14);break;
                    case "타원":g.DrawEllipse(p,3,4,18,16);break;
                    case "선":Line(4,20,20,4);break;
                    case "화살표":Lines(new(4,20),new(20,4),new(11,4));Line(20,4,20,13);break;
                    case "가림":g.FillRectangle(brush,3,6,18,12);break;
                    case "글자":Lines(new(4,8),new(4,5),new(20,5),new(20,8));Line(12,5,12,20);Line(9,20,15,20);break;
                    case "지우개":Lines(new(8,20),new(3,15),new(14,4),new(21,11),new(12,20),new(8,20));Line(8,10,15,17);Line(12,20,21,20);break;
                    case "자르기":Lines(new(6,2),new(6,18),new(22,18));Lines(new(2,6),new(18,6),new(18,22));break;
                    case "색상":
                        using(var sw=new SolidBrush(Swatch))g.FillEllipse(sw,4,4,16,16);
                        p.Width=1;g.DrawEllipse(p,3,3,18,18);break;
                    case "실행 취소":
                    case "다시 실행":
                        if(Text=="다시 실행"){g.TranslateTransform(24,0);g.ScaleTransform(-1,1);}
                        Lines(new(9,4),new(4,9),new(9,14));Line(4,9,14,9);g.DrawArc(p,9,9,10,10,-90,180);Line(14,19,10,19);break;
                    case "저장":Lines(new(4,15),new(4,20),new(20,20),new(20,15));Line(12,3,12,15);Lines(new(7,10),new(12,15),new(17,10));break;
                    case "복사":g.DrawRectangle(p,9,9,12,12);Lines(new(5,15),new(3,15),new(3,3),new(15,3),new(15,5));break;
                    case "더 보기":foreach(int i in new[]{5,12,19})g.FillEllipse(brush,i-1.6f,10.4f,3.2f,3.2f);break;
                    case "확대":Line(12,5,12,19);goto case "축소";
                    case "축소":Line(5,12,19,12);break;
                    case "화면 맞춤":g.DrawRectangle(p,3,5,18,14);Line(8,12,16,12);break;
                }
            }finally{g.Restore(state);}
        }
    }
    readonly ContextMenuStrip more=FlowUI.Menu(),widths=FlowUI.Menu(),colors=FlowUI.Menu();
    readonly ToolStrip bar=new(),bottom=new(){Dock=DockStyle.Bottom};
    readonly ToolStripLabel status=new(){ForeColor=Color.FromArgb(172,184,204)};
    GlyphButton undoButton,redoButton,widthButton;
    void RefreshWidth(){
        widthButton.Caption=thickness+" px";
        widthButton.Invalidate();
    }
    void SetWidth(int value){
        App.Opt.StrokeWidth=value;
        foreach(var editor in Application.OpenForms.OfType<Editor>())
            if(!editor.IsDisposed)editor.RefreshWidth();
        try{App.Opt.Save();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            App.Warn("굵기는 적용했지만 설정을 저장하지 못했습니다. "+ex.Message);
        }
    }
    void BuildChrome(){
        foreach(var row in new[]{bar,bottom}){
            row.GripStyle=ToolStripGripStyle.Hidden;row.Renderer=new ChromeRenderer();
            row.BackColor=Surface;row.ForeColor=LightInk;row.Font=Font;
            row.ShowItemToolTips=true;
        }
        GlyphButton Add(string name,string hint,Action action,int width=38,bool right=false,bool foot=false){
            var b=new GlyphButton(name,hint){Tag=width,Alignment=right?ToolStripItemAlignment.Right:ToolStripItemAlignment.Left};
            b.Click+=(_,_)=>App.Safe(action);
            (foot?bottom:bar).Items.Add(b);return b;
        }
        void ShowMenu(ContextMenuStrip menu,ToolStripItem item){
            var row=item.GetCurrentParent()??bar;
            var at=row.PointToScreen(new Point(item.Bounds.Left,item.Bounds.Bottom+4));
            menu.Show(at);
        }
        void Gap()=>bar.Items.Add(new ToolStripSeparator{Margin=new Padding(5,0,5,0)});
        GlyphButton menuButton=null;
        menuButton=Add("더 보기","열기 · Windows 텍스트 · 설정",()=>ShowMenu(more,menuButton),34,true);
        var copy=Add("복사","Ctrl+C",()=>Copy(false),82,true);copy.Caption="복사";
        var save=Add("저장","Ctrl+S",Save,38,true);
        foreach(var b in new[]{copy,save,menuButton})b.Overflow=ToolStripItemOverflow.Never;
        var scan=Add("글자 인식","F  ·  한국어 우선",Scan,38,true);
        var capture=Add("새 캡처","Ctrl+N",()=>App.Current.Start(false,this));
        Gap();
        void Tool(Keys k,string name)=>buttons[k]=Add(name,k.ToString(),()=>Choose(k));
        Tool(Keys.P,"펜");Tool(Keys.A,"화살표");Tool(Keys.S,"사각형");Tool(Keys.O,"타원");Tool(Keys.L,"선");
        Tool(Keys.T,"글자");Tool(Keys.B,"가림");Tool(Keys.E,"지우개");Tool(Keys.X,"자르기");
        Gap();
        GlyphButton swatch=null;
        swatch=Add("색상","펜과 도형 색상",()=>ShowMenu(colors,swatch));swatch.Swatch=ink;
        void SetInk(Color c){swatch.Swatch=ink=c;swatch.Invalidate();}
        colors.ShowImageMargin=widths.ShowImageMargin=true;
        void Sample(ContextMenuStrip menu,string label,Color color,int size,Action apply){
            var img=new Bitmap(24,24);
            using(var g=Graphics.FromImage(img)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using var brush=new SolidBrush(color);
                g.FillEllipse(brush,(24-size)/2f,(24-size)/2f,size,size);
            }
            var item=menu.Items.Add(label,img,(_,_)=>apply());
            item.Disposed+=(_,_)=>img.Dispose();
        }
        foreach(var (label,c) in new[]{("빨강",ink),("주황",Color.Coral),("노랑",Color.Gold),("민트",Mint),("파랑",Color.DodgerBlue),("보라",Color.MediumPurple),("흰색",Color.White),("검정",Color.Black)})
            Sample(colors,label,c,20,()=>SetInk(c));
        colors.Items.Add(new ToolStripSeparator());
        colors.Items.Add("직접 선택…",null,(_,_)=>{using var d=new ColorDialog{Color=ink,FullOpen=true};if(d.ShowDialog(this)==DialogResult.OK)SetInk(d.Color);});
        widthButton=Add("굵기","선 두께",()=>ShowMenu(widths,widthButton),58);
        RefreshWidth();
        foreach(int w in Options.StrokeSizes)
            Sample(widths,w+" px",LightInk,Math.Min(23,w+2),()=>SetWidth(w));
        void Extra(string title,Action act)=>more.Items.Add(title,null,(_,_)=>App.Safe(act));
        Extra("이미지 열기     Ctrl+O",()=>App.Current.Open());
        Extra("Windows 텍스트     Shift+F",WindowsText);
        Extra("복사 후 닫기",()=>Copy(true));Extra("원본으로 복원     Ctrl+R",ResetAll);
        more.Items.Add(new ToolStripSeparator());
        Extra("공유",()=>{using var snap=Flatten();sharing.Show(Handle,snap);});Extra("인쇄",Print);Extra("설정",()=>App.Current.Settings());
        undoButton=Add("실행 취소","Ctrl+Z",()=>Travel(undo,redo),32,false,true);
        redoButton=Add("다시 실행","Ctrl+Y",()=>Travel(redo,undo),32,false,true);
        Add("확대","",()=>ScaleBy(1.25),32,true,true);
        Add("화면 맞춤","",()=>{fit=true;LayoutCanvas();},32,true,true);
        Add("축소","",()=>ScaleBy(.8),32,true,true);
        status.Margin=new Padding(12,0,0,0);bottom.Items.Add(status);
        bool sizing=false;
        void SizeChrome(){
            if(sizing||IsDisposed||Disposing)return;
            sizing=true;
            int Px(int value)=>Math.Max(1,(int)Math.Round(value*DeviceDpi/96d));
            bool wide=ClientSize.Width>=Px(1000);
            capture.Caption=wide?"새 캡처":"";capture.Tag=wide?100:38;
            scan.Caption=wide?"글자 인식":"";scan.Tag=wide?114:38;
            save.Caption=wide?"저장":"";save.Tag=wide?80:38;
            foreach(var row in new[]{bar,bottom}){
                row.SuspendLayout();
                row.Padding=new Padding(Px(10),Px(row==bar?7:3),Px(10),Px(row==bar?7:3));
                foreach(var b in row.Items.OfType<GlyphButton>()){
                    b.Margin=new Padding(Px(2),0,Px(2),0);
                    b.Size=new Size(Px((int)b.Tag),Px(row==bar?38:30));
                }
                row.ResumeLayout(true);
            }
            sizing=false;
        }
        SizeChrome();DpiChanged+=(_,_)=>BeginInvoke((Action)SizeChrome);
        Shown+=(_,_)=>SizeChrome();Resize+=(_,_)=>SizeChrome();
    }
}
