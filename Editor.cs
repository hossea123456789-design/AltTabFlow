using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;

class Editor:Form {
    record Mark(Keys Key,Color Color,float Width,List<Point> Points,string Text=""){
        public void Paint(Graphics g){
            var a=Points[0];var b=Points[^1];var rect=Geo.Box(a,b);
            using var p=new Pen(Color,Width){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            using var brush=new SolidBrush(Color);
            switch(Key){
                case Keys.P:
                    if(Points.Count>1)g.DrawLines(p,Points.ToArray());
                    else g.FillEllipse(brush,a.X-Width/2,a.Y-Width/2,Width,Width);break;
                case Keys.S:g.DrawRectangle(p,rect);break;
                case Keys.O:if(rect.Width>0&&rect.Height>0)g.DrawEllipse(p,rect);break;
                case Keys.L:g.DrawLine(p,a,b);break;
                case Keys.A:
                    using(var arrow=new AdjustableArrowCap(4,5)){p.CustomEndCap=arrow;g.DrawLine(p,a,b);}break;
                case Keys.B:g.FillRectangle(brush,rect);break;
                case Keys.T:
                    using(var f=new Font("Malgun Gothic",12+Width*2,FontStyle.Bold,GraphicsUnit.Pixel))g.DrawString(Text,f,brush,a);break;
                case Keys.X:p.DashStyle=DashStyle.Dash;g.DrawRectangle(p,rect);break;
            }
        }
        public bool Hit(Point at){
            using var test=new Bitmap(11,11);
            using var g=Graphics.FromImage(test);g.TranslateTransform(5-at.X,5-at.Y);Paint(g);
            for(int i=0;i<11;i++)for(int j=0;j<11;j++)if(test.GetPixel(i,j).A!=0)return true;
            return false;
        }
    }
    record Scene(Rectangle Crop,List<Mark> Marks);
    Bitmap original;
    Sharing sharing=new();
    Scene scene;
    Stack<Scene> undo=new(),redo=new();
    Keys tool=Keys.P;
    Color ink=Color.FromArgb(234,48,59);
    int thickness=4;
    Dictionary<Keys,ToolStripButton> buttons=new();
    ToolStrip bar=new(),commands=new();
    ToolStripStatusLabel status=new(){Spring=true,TextAlign=ContentAlignment.MiddleLeft};
    Panel scroll=new(){Dock=DockStyle.Fill,AutoScroll=true,BackColor=Color.FromArgb(225,230,238)};
    PictureBox canvas=new(){Cursor=Cursors.Cross,BackColor=Color.White};
    double zoom=1;
    bool fit=true;
    Mark live;
    public Editor(Bitmap b){
        original=b;scene=new(new(Point.Empty,b.Size),[]);
        Text="CaptureFlow    /    캡처 편집";StartPosition=FormStartPosition.CenterScreen;
        var work=Screen.FromPoint(Cursor.Position).WorkingArea;
        Size=new(Math.Min(work.Width,Math.Clamp(b.Width+90,1020,1500)),Math.Min(work.Height,Math.Clamp(b.Height+185,570,960)));
        MinimumSize=new Size(540,350);KeyPreview=true;
        var bottom=new StatusStrip();bottom.Items.Add(status);
        scroll.Controls.Add(canvas);Controls.Add(scroll);Controls.Add(bottom);Controls.Add(bar);Controls.Add(commands);
        foreach(var strip in new[]{bar,commands}){
            strip.GripStyle=ToolStripGripStyle.Hidden;strip.Padding=new Padding(7,5,7,5);
            strip.BackColor=Color.White;strip.RenderMode=ToolStripRenderMode.System;strip.Font=Font;
        }
        ToolStripButton Btn(ToolStrip row,string name,Action act){
            var item=new ToolStripButton(name){Padding=new Padding(5,4,5,4),DisplayStyle=ToolStripItemDisplayStyle.Text};
            item.Click+=(_,_)=>App.Safe(act);row.Items.Add(item);return item;
        }
        void Tool(Keys k,string name)=>buttons[k]=Btn(bar,name+" "+k,()=>Choose(k));
        Tool(Keys.P,"펜");Tool(Keys.S,"사각형");Tool(Keys.O,"타원");Tool(Keys.L,"선");Tool(Keys.A,"화살표");
        Tool(Keys.B,"가림");Tool(Keys.T,"글자");Tool(Keys.E,"지우개");Tool(Keys.X,"자르기");
        bar.Items.Add(new ToolStripSeparator());
        ToolStripButton swatch=null;swatch=Btn(bar,"● 색",()=>PickColor());swatch.ForeColor=ink;
        void PickColor(){using var d=new ColorDialog{Color=ink,FullOpen=true};if(d.ShowDialog()==DialogResult.OK)swatch.ForeColor=ink=d.Color;}
        var widths=new ToolStripDropDownButton("4 px");
        foreach(int w in new[]{1,2,3,4,6,8,12,16,24,36})widths.DropDownItems.Add(w+" px",null,(_,_)=>{thickness=w;widths.Text=w+" px";});
        bar.Items.Add(widths);
        Btn(commands,"새 캡처",()=>App.Current.Start(false,this));Btn(commands,"열기",()=>App.Current.Open());
        Btn(commands,"저장",Save);Btn(commands,"복사",()=>Copy(false));Btn(commands,"복사 후 닫기",()=>Copy(true));
        Btn(commands,"텍스트 인식 F",Scan);
        commands.Items.Add(new ToolStripSeparator());
        Btn(commands,"↶ 실행 취소",()=>Travel(undo,redo));Btn(commands,"↷ 다시 실행",()=>Travel(redo,undo));Btn(commands,"원본",ResetAll);
        Btn(commands,"−",()=>ScaleBy(.8));Btn(commands,"맞춤",()=>{fit=true;LayoutCanvas();});Btn(commands,"+",()=>ScaleBy(1.25));
        Btn(commands,"공유",()=>{using var snap=Flatten();sharing.Show(Handle,snap);});Btn(commands,"인쇄",Print);Btn(commands,"설정",()=>App.Current.Settings());
        canvas.Paint+=(_,e)=>{
            var g=e.Graphics;
            g.ScaleTransform((float)zoom,(float)zoom);g.TranslateTransform(-scene.Crop.X,-scene.Crop.Y);
            Render(g);live?.Paint(g);
        };
        canvas.MouseDown+=Begin;canvas.MouseMove+=MovePen;canvas.MouseUp+=End;
        canvas.MouseCaptureChanged+=(_,_)=>{if(!canvas.Capture){live=null;canvas.Invalidate();}};
        scroll.Resize+=(_,_)=>LayoutCanvas();Shown+=(_,_)=>LayoutCanvas();
        Choose(Keys.P);
    }
    void LayoutCanvas(){
        var r=scene.Crop;
        if(fit)zoom=Math.Min(1,Math.Max(.01,Math.Min((scroll.ClientSize.Width-32d)/r.Width,(scroll.ClientSize.Height-32d)/r.Height)));
        canvas.Size=new Size(Math.Max(1,(int)Math.Round(r.Width*zoom)),Math.Max(1,(int)Math.Round(r.Height*zoom)));
        var offset=scroll.AutoScrollPosition;
        canvas.Location=new Point(Math.Max(0,(scroll.ClientSize.Width-canvas.Width)/2)+offset.X,Math.Max(0,(scroll.ClientSize.Height-canvas.Height)/2)+offset.Y);
        canvas.Invalidate();
        status.Text=$"  {r.Width} × {r.Height} px      {zoom:P0}      {buttons[tool].Text}     |     Ctrl+C 복사    Ctrl+S 저장    Ctrl+Z / Y    Ctrl+R 원본    Esc 닫기";
    }
    void ScaleBy(double factor){fit=false;zoom=Math.Clamp(zoom*factor,.05,8);LayoutCanvas();}
    void Choose(Keys k){
        live=null;tool=k;
        foreach(var pair in buttons){pair.Value.Checked=pair.Key==tool;pair.Value.ForeColor=pair.Key==tool?App.Accent:Color.FromArgb(30,38,53);}
        LayoutCanvas();
    }
    void Render(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.DrawImage(original,new Rectangle(Point.Empty,original.Size),0,0,original.Width,original.Height,GraphicsUnit.Pixel);
        foreach(var mark in scene.Marks)mark.Paint(g);
    }
    Bitmap Flatten(){
        var b=new Bitmap(scene.Crop.Width,scene.Crop.Height);
        using var g=Graphics.FromImage(b);g.TranslateTransform(-scene.Crop.X,-scene.Crop.Y);Render(g);return b;
    }
    Point Locate(MouseEventArgs e)=>new(scene.Crop.X+Math.Clamp((int)(e.X/zoom),0,scene.Crop.Width),scene.Crop.Y+Math.Clamp((int)(e.Y/zoom),0,scene.Crop.Height));
    void Commit(Scene s){undo.Push(scene);redo.Clear();scene=s;LayoutCanvas();}
    void Travel(Stack<Scene> from,Stack<Scene> to){if(from.Count==0)return;live=null;to.Push(scene);scene=from.Pop();LayoutCanvas();}
    void ResetAll(){live=null;Commit(new(new(Point.Empty,original.Size),[]));fit=true;Choose(Keys.P);}
    void Begin(object sender,MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        var p=Locate(e);
        if(tool==Keys.E){
            var found=scene.Marks.LastOrDefault(x=>x.Hit(p));
            if(found!=null)Commit(scene with {Marks=scene.Marks.Where(x=>x!=found).ToList()});
            return;
        }
        if(tool==Keys.T){
            var value=Microsoft.VisualBasic.Interaction.InputBox("삽입할 글자를 입력하세요.","텍스트");
            if(value.Length>0)Commit(scene with{Marks=[..scene.Marks,new Mark(tool,ink,thickness,[p],value)]});
            return;
        }
        canvas.Capture=true;
        live=new(tool,tool==Keys.X?App.Accent:ink,tool==Keys.X?2:thickness,[p]);
    }
    void MovePen(object sender,MouseEventArgs e){
        if(live==null)return;
        var p=Locate(e);var pts=live.Points;
        if(pts[^1]==p)return;
        if(tool==Keys.P||pts.Count==1)pts.Add(p);else pts[^1]=p;
        canvas.Invalidate();
    }
    void End(object sender,MouseEventArgs e){
        if(live==null)return;
        MovePen(sender,e);
        FinishStroke();
    }
    void FinishStroke(){
        var item=live;
        if(item==null)return;
        live=null;canvas.Capture=false;
        if(item.Key==Keys.X){
            var box=Geo.Box(item.Points[0],item.Points[^1]);
            if(box.Width>0&&box.Height>0){Commit(scene with{Crop=box});Choose(Keys.P);}
        }else Commit(scene with{Marks=[..scene.Marks,item]});
    }
    void Copy(bool close){
        // The preview is visible before MouseUp. Include it in the committed image.
        FinishStroke();
        using var b=Flatten();if(!App.Copy(b))return;
        if(close)Close();else status.Text="  편집한 이미지를 복사했습니다.";
    }
    void Save(){
        FinishStroke();
        using var d=new SaveFileDialog{Filter="PNG|*.png|JPG|*.jpg",FilterIndex=App.Opt.Jpg?2:1,InitialDirectory=App.Opt.Folder,FileName="Edit_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")};
        if(d.ShowDialog()!=DialogResult.OK)return;
        using var b=Flatten();App.SaveImage(b,d.FileName);status.Text="  저장 완료   "+d.FileName;
    }
    void Print(){
        using var b=Flatten();using var doc=new PrintDocument();using var dlg=new PrintDialog{Document=doc};
        doc.PrintPage+=(_,e)=>{var r=e.MarginBounds;float scale=Math.Min((float)r.Width/b.Width,(float)r.Height/b.Height);e.Graphics.DrawImage(b,r.X,r.Y,b.Width*scale,b.Height*scale);};
        if(dlg.ShowDialog()==DialogResult.OK)doc.Print();
    }
    async void Scan(){
        try{
            FinishStroke();
            using var b=Flatten();status.Text="  텍스트 인식 중…";
            var snapshot=scene;var (text,boxes)=await Recorder.Scan(b);
            if(IsDisposed)return;
            LayoutCanvas();if(string.IsNullOrWhiteSpace(text)){App.Warn("인식된 글자가 없습니다.");return;}
            using var f=new Form{Text="텍스트 인식   /   드래그하여 일부 복사",Size=new Size(600,410),StartPosition=FormStartPosition.CenterParent};
            var field=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Text=text,Dock=DockStyle.Fill};
            var btn=new Button{Text="전체 복사",Dock=DockStyle.Bottom,Height=45};
            btn.Click+=(_,_)=>App.Safe(()=>{Clipboard.SetText(field.Text);f.Close();});
            var redact=new Button{Text=$"이메일·전화번호 추정 행 가리기 ({boxes.Count}줄) · 적용 후 확인 필요",Dock=DockStyle.Bottom,Height=42,Enabled=boxes.Count>0&&snapshot==scene};
            redact.Click+=(_,_)=>{
                var marks=new List<Mark>(snapshot.Marks);
                foreach(var region in boxes){
                    var r=region;r.Offset(snapshot.Crop.Location);
                    marks.Add(new Mark(Keys.B,Color.Black,1,[r.Location,new Point(r.Right,r.Bottom)]));
                }
                Commit(snapshot with{Marks=marks});f.Close();
            };
            var close=new Button{Text="닫기 (Esc)",Dock=DockStyle.Bottom,Height=36,DialogResult=DialogResult.Cancel};
            f.CancelButton=close;
            f.Controls.Add(field);f.Controls.Add(redact);f.Controls.Add(btn);f.Controls.Add(close);f.ShowDialog(this);
        }catch(Exception e){if(!IsDisposed){LayoutCanvas();App.Warn(e.Message);}}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){
            // Do not close a second editor on a key auto-repeat.
            if((msg.LParam.ToInt64()&0x40000000L)==0)Close();
            return true;
        }
        if(buttons.ContainsKey(key)){Choose(key);return true;}
        Action act=key switch{
            Keys.Control|Keys.C=>()=>Copy(App.Opt.CloseCopy),Keys.Control|Keys.S=>Save,
            Keys.Control|Keys.Z=>()=>Travel(undo,redo),Keys.Control|Keys.Y=>()=>Travel(redo,undo),
            Keys.Control|Keys.R=>ResetAll,Keys.F=>Scan,
            Keys.Control|Keys.O=>()=>App.Current.Open(),Keys.Control|Keys.N=>()=>App.Current.Start(false,this),
            _=>null
        };
        if(act==null)return base.ProcessCmdKey(ref msg,key);
        App.Safe(act);return true;
    }
    internal void CheckEdits(){
        if(tool!=Keys.P)throw new Exception("default");
        Choose(Keys.S);
        Begin(canvas,new MouseEventArgs(MouseButtons.Left,1,5,5,0));
        End(canvas,new MouseEventArgs(MouseButtons.Left,1,80,40,0));
        if(scene.Marks.Count!=1)throw new Exception("draw");
        using(var image=Flatten())if(image.GetPixel(5,20).R<120)throw new Exception("stroke");
        Commit(scene with{Crop=new Rectangle(2,4,100,50)});
        using(var image=Flatten())if(image.Size!=new Size(100,50)||image.GetPixel(3,16).R<120)throw new Exception("crop");
        Travel(undo,redo);
        if(scene.Crop.Width!=200)throw new Exception("undo");
        Travel(redo,undo);
        if(scene.Crop.Width!=100)throw new Exception("redo");
        ResetAll();
        if(scene.Marks.Count!=0||scene.Crop.Width!=200||tool!=Keys.P)throw new Exception("reset");
    }
    protected override void Dispose(bool disposing){if(disposing){sharing?.Dispose();original?.Dispose();}base.Dispose(disposing);}
}
