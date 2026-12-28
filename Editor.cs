using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;

partial class Editor:Form {
    bool scanning;
    Scene savedCopy;
    void WindowsText(){
        FinishStroke();
        using var image=Flatten();
        Snipping.Open(image);
        status.Text="  Windows 캡처 도구에서 ‘텍스트 작업’을 선택하세요.";
    }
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
    int thickness=>App.Opt?.StrokeWidth??Options.DefaultStroke;
    Dictionary<Keys,ToolStripButton> buttons=new();
    Panel scroll=new(){Dock=DockStyle.Fill,AutoScroll=true,BackColor=CanvasColor};
    PictureBox canvas=new(){Cursor=Cursors.Default,BackColor=Color.White};
    double zoom=1;
    bool fit=true;
    Mark live;
    public Editor(Bitmap b){
        original=b;scene=new(new(Point.Empty,b.Size),[]);
        Text="CaptureFlow";Icon=FlowUI.Logo;BackColor=Surface;StartPosition=FormStartPosition.CenterScreen;
        var work=Screen.FromPoint(Cursor.Position).WorkingArea;
        Size=new(Math.Min(work.Width,Math.Clamp(b.Width+90,1020,1500)),Math.Min(work.Height,Math.Clamp(b.Height+185,570,960)));
        MinimumSize=new Size(540,350);KeyPreview=true;
        BuildChrome();
        scroll.Controls.Add(canvas);Controls.Add(scroll);Controls.Add(bottom);Controls.Add(bar);
        scroll.Paint+=(_,e)=>{
            Rectangle r=canvas.Bounds;
            for(int i=8;i>=1;i--){
                using var edge=new Pen(Color.FromArgb(3+(8-i)*3,0,0,0));
                e.Graphics.DrawRectangle(edge,Rectangle.Inflate(r,i,i));
            }
        };
        canvas.Paint+=(_,e)=>{
            if(original.Tag==FreehandMask.TransparentCapture){
                using var checks=new HatchBrush(HatchStyle.LargeCheckerBoard,Color.FromArgb(43,49,59),Color.FromArgb(54,61,73));
                e.Graphics.FillRectangle(checks,e.ClipRectangle);
            }
            var g=e.Graphics;
            g.ScaleTransform((float)zoom,(float)zoom);g.TranslateTransform(-scene.Crop.X,-scene.Crop.Y);
            Render(g);live?.Paint(g);
        };
        canvas.MouseDown+=Begin;canvas.MouseMove+=MovePen;canvas.MouseUp+=End;
        canvas.MouseCaptureChanged+=(_,_)=>{if(!canvas.Capture){live=null;canvas.Invalidate();}};
        scroll.Resize+=(_,_)=>LayoutCanvas();
        Shown+=(_,_)=>{
            LayoutCanvas();
            // A stationary pointer may not receive WM_SETCURSOR after the selector closes.
            if(ContainsFocus&&canvas.ClientRectangle.Contains(canvas.PointToClient(Cursor.Position)))
                Cursor.Current=canvas.Cursor;
        };
        Choose(Keys.P);
    }
    void LayoutCanvas(){
        var r=scene.Crop;
        if(fit)zoom=Math.Min(1,Math.Max(.01,Math.Min((scroll.ClientSize.Width-32d)/r.Width,(scroll.ClientSize.Height-32d)/r.Height)));
        canvas.Size=new Size(Math.Max(1,(int)Math.Round(r.Width*zoom)),Math.Max(1,(int)Math.Round(r.Height*zoom)));
        var offset=scroll.AutoScrollPosition;
        canvas.Location=new Point(Math.Max(0,(scroll.ClientSize.Width-canvas.Width)/2)+offset.X,Math.Max(0,(scroll.ClientSize.Height-canvas.Height)/2)+offset.Y);
        scroll.Invalidate();canvas.Invalidate();
        undoButton.Enabled=undo.Count>0;redoButton.Enabled=redo.Count>0;
        status.Text=$"{r.Width} × {r.Height} px     ·     {zoom:P0}     ·     {buttons[tool].Text}";
    }
    void ScaleBy(double factor){fit=false;zoom=Math.Clamp(zoom*factor,.05,8);LayoutCanvas();}
    void Choose(Keys k){
        live=null;tool=k;
        foreach(var pair in buttons){pair.Value.Checked=pair.Key==tool;pair.Value.Invalidate();}
        LayoutCanvas();
    }
    void Render(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.DrawImage(original,new Rectangle(Point.Empty,original.Size),0,0,original.Width,original.Height,GraphicsUnit.Pixel);
        foreach(var mark in scene.Marks)mark.Paint(g);
    }
    Bitmap Flatten(){
        var b=new Bitmap(scene.Crop.Width,scene.Crop.Height){Tag=original.Tag};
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
        bool save=App.Opt.AutoSave&&savedCopy!=scene;
        if(save){
            try{SafeFiles.Image(b,App.Opt.Next(App.Opt.Jpg?".jpg":".png"),false);savedCopy=scene;}
            catch(Exception e){App.Warn("복사 완료 · 파일 저장 실패  "+e.Message);return;}
        }
        if(close)Close();else status.Text=save?"  편집본을 복사하고 저장했습니다.":"  편집한 이미지를 복사했습니다.";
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
        if(scanning)return;
        scanning=true;
        try{
            FinishStroke();
            using var b=Flatten();status.Text="  텍스트 인식 중…";
            var snapshot=scene;var (text,boxes,language)=await Task.Run(()=>Recorder.Scan(b));
            if(IsDisposed)return;
            LayoutCanvas();if(string.IsNullOrWhiteSpace(text)){App.Warn("인식된 글자가 없습니다.");return;}
            using var f=new Form{Text="텍스트 인식    ·    "+language+(language.StartsWith("ko")?"":"    ·    한국어 OCR 팩 미설치"),BackColor=Color.White,Padding=new Padding(18),Size=new Size(650,480),StartPosition=FormStartPosition.CenterParent};
            FlowUI.Style(f);f.MinimumSize=new Size(560,320);
            var footer=new Panel{Dock=DockStyle.Bottom,Height=62};
            var panel=new FlowCard{Dock=DockStyle.Fill,Padding=new Padding(16)};
            var field=new TextBox{Font=new Font("Malgun Gothic",12),BorderStyle=BorderStyle.None,BackColor=FlowUI.Panel,ForeColor=FlowUI.Ink,Multiline=true,ScrollBars=ScrollBars.Vertical,Text=text,Dock=DockStyle.Fill};
            panel.Controls.Add(field);
            var btn=new FlowAction{Text="전체 복사",BackColor=FlowUI.Mint,Dock=DockStyle.Right,Width=126};
            btn.Click+=(_,_)=>App.Safe(()=>{Clipboard.SetText(field.Text);f.Close();});
            var redact=new FlowAction{Text=$"개인정보 추정 행 가리기  ·  {boxes.Count}줄",Dock=DockStyle.Left,Width=242,Enabled=boxes.Count>0&&snapshot==scene};
            redact.Click+=(_,_)=>{
                var marks=new List<Mark>(snapshot.Marks);
                foreach(var region in boxes){
                    var r=region;r.Offset(snapshot.Crop.Location);
                    marks.Add(new Mark(Keys.B,Color.Black,1,[r.Location,new Point(r.Right,r.Bottom)]));
                }
                Commit(snapshot with{Marks=marks});f.Close();
            };
            var close=new FlowAction{Text="닫기",BackColor=FlowUI.Base,Dock=DockStyle.Right,Width=90,DialogResult=DialogResult.Cancel};
            f.CancelButton=close;
            footer.Padding=new Padding(0,16,0,0);
            footer.Controls.Add(redact);footer.Controls.Add(close);footer.Controls.Add(btn);
            var hint=new Label{Text="원하는 부분을 선택해 Ctrl+C로 복사하세요. 가림 처리 후에는 누락을 확인하세요.",ForeColor=FlowUI.Muted,Dock=DockStyle.Top,Height=38};
            f.Controls.Add(panel);f.Controls.Add(hint);f.Controls.Add(footer);f.ShowDialog(this);
        }catch(Exception e){if(!IsDisposed){LayoutCanvas();App.Warn(e.Message);}}finally{scanning=false;}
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
            Keys.Control|Keys.R=>ResetAll,Keys.F=>Scan,Keys.Shift|Keys.F=>WindowsText,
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
    protected override void Dispose(bool disposing){if(disposing){more.Dispose();widths.Dispose();colors.Dispose();sharing?.Dispose();original?.Dispose();}base.Dispose(disposing);}
}
