using Microsoft.Win32;
using System.Drawing.Drawing2D;

partial class App {
    public void Settings(int page=0){
        if(settings!=null){settings.Activate();return;}
        var f=settings=new Form{Text="CaptureFlow  ·  설정",StartPosition=FormStartPosition.CenterScreen,
            ClientSize=new Size(862,632),MinimumSize=new Size(580,400),AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi};
        FlowUI.Style(f);f.SuspendLayout();
        f.FormClosed+=(_,_)=>settings=null;
        var regular=new Font("Malgun Gothic",9f);
        var strong=new Font("Malgun Gothic",10f,FontStyle.Bold);
        var heading=new Font("Malgun Gothic",17f,FontStyle.Bold);
        var wordmark=new Font("Segoe UI",13f,FontStyle.Bold);
        f.Disposed+=(_,_)=>{regular.Dispose();strong.Dispose();heading.Dispose();wordmark.Dispose();};
        T At<T>(Control host,T c,int x,int y,int w,int h,bool stretch=false) where T:Control{
            c.SetBounds(x,y,w,h);host.Controls.Add(c);
            if(stretch)c.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
            return c;
        }
        Label TextAt(Control host,string text,int x,int y,int w,int h,Font face,Color color,bool wide=false)=>
            At(host,new Label{Text=text,Font=face,ForeColor=color,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h,wide);
        var foot=new Panel{Dock=DockStyle.Bottom,Size=new Size(862,72),BackColor=FlowUI.Panel};
        var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Size=new Size(862,560)};
        f.Controls.Add(body);f.Controls.Add(foot);
        var rail=At(body,new Panel{BackColor=FlowUI.Panel},0,0,202,560);
        rail.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom;
        rail.MinimumSize=new Size(202,470);
        var brand=At(rail,new PictureBox{Image=FlowUI.Large.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},17,28,39,39);
        brand.Disposed+=(_,_)=>brand.Image?.Dispose();
        TextAt(rail,"CaptureFlow",62,21,137,32,wordmark,FlowUI.Ink);
        TextAt(rail,"v"+Version,64,49,118,21,regular,FlowUI.Muted);
        string[] names=["시작 및 권한","캡처와 저장","단축키"];
        string[] descriptions=["Windows에 로그인할 때 실행할 방식을 선택하세요.",
            "영역을 선택하면 원본은 바로 클립보드에 복사됩니다.","선택 화면에서 Alt+1~6으로 전환합니다. Alt+5는 MP4, Alt+6은 GIF입니다."];
        var pages=new Panel[3];var tabs=new NavButton[3];
        void ShowPage(int index){
            body.AutoScrollPosition=Point.Empty;
            for(int j=0;j<3;j++){pages[j].Visible=index==j;tabs[j].Active=index==j;tabs[j].Invalidate();}
        }
        for(int i=0;i<3;i++){
            int id=i;
            var tab=tabs[i]=At(rail,new NavButton{Text=names[i],Glyph=i,AccessibleName=names[i]},14,108+i*55,174,46);
            tab.Click+=(_,_)=>ShowPage(id);
            var panel=pages[i]=At(body,new Panel{Visible=false},202,0,660,554,true);
            panel.MinimumSize=new Size(660,554);
            TextAt(panel,names[i],30,22,520,44,heading,FlowUI.Ink);
            TextAt(panel,descriptions[i],32,68,586,26,regular,FlowUI.Muted,true);
        }
        var badge=TextAt(rail,GameCompatibility.IsElevated?"●  관리자 모드":"●  일반 모드",23,495,170,28,strong,FlowUI.Mint);
        badge.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
        var runtime=TextAt(rail,"현재 실행 권한",24,469,156,24,regular,FlowUI.Muted);
        runtime.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
        FlowCard Card(int p,int y,int h,string title){
            var c=At(pages[p],new FlowCard(),30,y,600,h,true);
            TextAt(c,title,20,12,557,28,strong,FlowUI.Ink,true);return c;
        }
        FlowToggle Toggle(Panel host,string title,string detail,int y,bool on)=>
            At(host,new FlowToggle{Text=title,Detail=detail,Checked=on,AccessibleDescription=detail},20,y,560,56,true);
        FlowAction ButtonAt(Control parent,string title,int x,int y,int w,Action action){
            var b=At(parent,new FlowAction{Text=title},x,y,w,38);
            if(action!=null)b.Click+=(_,_)=>Safe(action);return b;
        }
        var state=ElevatedStartup.Inspect();
        using var key=Registry.CurrentUser.OpenSubKey(ElevatedStartup.RunKey);
        bool hadRun=key?.GetValue("CaptureFlow")!=null;
        var boot=Card(0,112,196,"Windows 로그인");
        var startup=Toggle(boot,"로그인 시 자동 시작","바탕 화면이 열리면 트레이에서 실행합니다.",43,state.Exists||hadRun);
        var admin=Toggle(boot,"관리자 권한으로 시작","게임이 활성화돼 있을 때도 캡처 단축키를 사용할 수 있도록 합니다.",108,state.Exists);
        startup.Enabled=!state.Unknown;admin.Enabled=startup.Checked&&!state.Unknown;
        var system=Card(0,322,212,"시스템");
        var update=Toggle(system,"자동 업데이트","편집이나 녹화가 끝난 뒤 새 버전을 적용합니다.",44,Opt.Update);
        var compat=ButtonAt(system,GameCompatibility.IsElevated?"관리자 모드 실행 중":"관리자 권한으로 다시 시작",20,122,232,GameRestart);
        compat.Enabled=!GameCompatibility.IsElevated;compat.Name="restartAdmin";
        TextAt(system,"최근 캡처    "+lastCapture,20,170,560,26,regular,FlowUI.Muted,true);
        var nextLogin=TextAt(foot,"",24,12,533,46,regular,FlowUI.Muted,true);
        var quick=ButtonAt(system,"관리자 자동 시작 설정",264,122,218,null);
        quick.Name="prepareAdmin";
        void Describe(){
            bool target=startup.Checked&&admin.Checked;
            bool pending=state.Exists!=target||(!target&&hadRun!=startup.Checked)||target&&(!state.Ready||hadRun);
            nextLogin.Text=state.Unknown?state.Problem:pending?
                "저장 후 다음 로그인    ·    "+(target?"관리자 권한으로 시작":startup.Checked?"일반 권한으로 시작":"자동 시작 안 함"):
                "다음 로그인    ·    "+(target?"관리자 권한으로 시작":startup.Checked?"일반 권한으로 시작":"자동 시작 안 함");
            nextLogin.ForeColor=state.Unknown?FlowUI.Red:pending?Color.FromArgb(255,202,125):target?FlowUI.Mint:FlowUI.Muted;
            quick.Enabled=!state.Unknown&&!target;
            if(state.Exists&&!state.Ready&&target)nextLogin.Text=state.Problem+"   ·   설정을 저장해 복구하세요.";
            quick.Text=state.Unknown?"등록 상태 확인 불가":target&&state.Ready?"관리자 자동 시작 정상":
                target?"저장하면 "+(state.Exists?"복구됩니다":"등록됩니다"):"관리자 자동 시작 설정";
        }
        quick.Click+=(_,_)=>{startup.Checked=true;admin.Checked=true;};
        startup.CheckedChanged+=(_,_)=>{admin.Enabled=startup.Checked;if(!startup.Checked)admin.Checked=false;Describe();};
        admin.CheckedChanged+=(_,_)=>Describe();
        Describe();

        var edit=Card(1,112,286,"캡처 후 동작");
        var direct=Toggle(edit,"바로 편집","캡처와 동시에 편집기를 엽니다.",42,Opt.Direct);
        var notify=Toggle(edit,"미리보기 표시","바로 편집이 꺼져 있을 때 화면 하단에 표시합니다.",101,Opt.Notify);
        notify.Enabled=!direct.Checked;direct.CheckedChanged+=(_,_)=>notify.Enabled=!direct.Checked;
        var close=Toggle(edit,"복사한 뒤 편집기 닫기","Ctrl+C로 편집본을 복사하면 창을 닫습니다.",160,Opt.CloseCopy);
        var save=Toggle(edit,"직접 복사할 때 파일도 저장","원본 자동 복사와 Esc로 닫을 때는 저장하지 않습니다.",219,Opt.AutoSave);
        var files=Card(1,412,122,"저장 폴더와 형식");
        var folder=At(files,new TextBox{Text=Opt.Folder,BackColor=FlowUI.High,ForeColor=FlowUI.Ink,BorderStyle=BorderStyle.FixedSingle,AccessibleName="저장 폴더"},20,61,342,30,true);
        var pick=ButtonAt(files,"찾아보기",375,56,97,()=>{using var d=new FolderBrowserDialog{SelectedPath=folder.Text};if(d.ShowDialog(f)==DialogResult.OK)folder.Text=d.SelectedPath;});
        var fmt=At(files,new ComboBox{AccessibleName="이미지 형식",BackColor=FlowUI.High,ForeColor=FlowUI.Ink,FlatStyle=FlatStyle.Flat,DropDownStyle=ComboBoxStyle.DropDownList},485,61,94,30);
        fmt.Items.AddRange(["PNG","JPG"]);fmt.SelectedIndex=Opt.Jpg?1:0;
        pick.Anchor=fmt.Anchor=AnchorStyles.Right|AnchorStyles.Top;

        var keys=Card(2,112,245,"화면 캡처와 녹화");
        void Shortcut(string label,string chord,int y)=>At(keys,new KeyRow{Text=label,Chord=chord,AccessibleName=label+" "+chord},20,y,560,44,true);
        Shortcut("캡처  /  녹화 종료","Win Shift S",46);
        Shortcut("MP4 녹화  ·  두 번 누르기","Win Shift S",92);
        Shortcut(alternate?"게임용 보조 단축키":"보조 키 등록 실패","Ctrl Shift F11",138);
        TextAt(keys,"두 번 누르는 간격 (ms)",20,194,290,34,regular,FlowUI.Muted);
        var delay=At(keys,new NumericUpDown{AccessibleName="녹화 단축키 간격",BackColor=FlowUI.High,ForeColor=FlowUI.Ink,Minimum=200,Maximum=1200,Increment=50,Value=Math.Clamp(Opt.Interval,200,1200)},449,196,130,32);
        delay.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        var help=Card(2,371,163,"단축키 문제 해결");
        TextAt(help,"게임에서 기본 캡처가 열리면 수신 기록과 기본 앱 연결을 확인하세요.",20,45,558,28,regular,FlowUI.Muted,true);
        ButtonAt(help,"단축키 진단",20,94,135,KeyReport);
        ButtonAt(help,"다시 연결",167,94,121,RefreshShortcut);
        ButtonAt(help,"Windows 기본 캡처 앱",300,94,225,ScreenClip.Offer);
        var cancel=At(foot,new FlowAction{Text="취소",DialogResult=DialogResult.Cancel},594,15,96,42);
        var apply=At(foot,new FlowAction{Text="설정 저장",BackColor=FlowUI.Mint},702,15,132,42);
        cancel.Click+=(_,_)=>f.Close();f.CancelButton=cancel;
        apply.Anchor=cancel.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        apply.Click+=(_,_)=>Safe(()=>{
            if(!Path.IsPathFullyQualified(folder.Text)){ShowPage(1);throw new Exception("저장할 전체 경로를 입력하세요.");}
            // A disconnected network folder must not block unrelated startup preferences.
            if(folder.Text!=Opt.Folder)Directory.CreateDirectory(folder.Text);
            var next=new Options{StrokeWidth=Opt.StrokeWidth,Direct=direct.Checked,Notify=notify.Checked,AutoSave=save.Checked,CloseCopy=close.Checked,Update=update.Checked,Folder=folder.Text,Jpg=fmt.SelectedIndex==1,Interval=(int)delay.Value};
            if(state.Unknown){next.Save();Opt=next;f.Close();return;}
            var actual=ElevatedStartup.Inspect();
            if(actual.Unknown)throw new InvalidOperationException(actual.Problem);
            bool want=ElevatedStartup.UseElevatedTask(startup.Checked,admin.Checked);
            using var k=Registry.CurrentUser.CreateSubKey(ElevatedStartup.RunKey);
            var prior=k.GetValue("CaptureFlow",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind=prior==null?RegistryValueKind.String:k.GetValueKind("CaptureFlow");
            bool change=want?!actual.Ready:actual.Exists;
            if(change&&!ElevatedStartup.Configure(f,want))return;
            try{
                if(ElevatedStartup.UseRegistryRun(startup.Checked,admin.Checked)){
                    var normal=Path.Combine(Options.Home,"CaptureFlow.exe");
                    var path=Environment.ProcessPath;
                    if(string.Equals(path,ElevatedStartup.ProtectedInstallPath,StringComparison.OrdinalIgnoreCase)&&File.Exists(normal))path=normal;
                    k.SetValue("CaptureFlow","\""+path+"\"");
                }else k.DeleteValue("CaptureFlow",false);
                next.Save();
            }catch{
                if(prior==null)k.DeleteValue("CaptureFlow",false);else k.SetValue("CaptureFlow",prior,kind);
                if(want!=actual.Exists&&!ElevatedStartup.Configure(f,actual.Exists))throw new InvalidOperationException("자동 시작 상태를 다시 확인하세요.");
                throw;
            }
            Opt=next;f.Close();
        });
        ShowPage(page);f.ResumeLayout(true);f.Show();
    }
}
