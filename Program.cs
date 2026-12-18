using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
using System.Text.Json;
using Microsoft.Win32;
using Timer=System.Windows.Forms.Timer;

class Options {
    public bool Direct {get;set;}=true;
    public bool Notify {get;set;}=true;
    public bool AutoSave {get;set;}=true;
    public bool CloseCopy {get;set;}=true;
    public bool Update {get;set;}=true;
    public string Folder {get;set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"CaptureFlow");
    public bool Jpg {get;set;}
    public int Interval {get;set;}=450;
    public static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CaptureFlow");
    static string FileName=>Path.Combine(Home,"settings.json");
    public static string RecoveryNote;
    public static Options Load(){
        RecoveryNote=null;
        if(!File.Exists(FileName)&&!File.Exists(FileName+".bak"))return new();
        foreach(var path in new[]{FileName,FileName+".bak"}){
            try{
                var o=JsonSerializer.Deserialize<Options>(File.ReadAllText(path));
                if(o==null||string.IsNullOrWhiteSpace(o.Folder)||!Path.IsPathFullyQualified(o.Folder))continue;
                o.Interval=Math.Clamp(o.Interval,200,1200);
                if(path!=FileName)RecoveryNote="설정 파일을 읽을 수 없어 백업으로 복구했습니다. 설정에서 저장을 눌러 주세요.";
                return o;
            }catch(Exception e) when(e is JsonException or IOException or UnauthorizedAccessException){}
        }
        RecoveryNote="설정을 복구할 수 없어 자동 저장과 업데이트를 껐습니다. 저장 경로와 설정을 확인해 주세요.";
        return new Options{AutoSave=false,Update=false,Notify=false};
    }
    public void Save(){
        Directory.CreateDirectory(Home);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(this);
        SafeFiles.Write(FileName,s=>s.Write(bytes));
        // The backup mirrors the last confirmed settings, including privacy opt-outs.
        try{SafeFiles.Write(FileName+".bak",s=>s.Write(bytes));}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){
            try{File.Delete(FileName+".bak");}catch{}
        }
    }
    public string Next(string ext){
        Directory.CreateDirectory(Folder);
        return Path.Combine(Folder,"Capture_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N")[..4]+ext);
    }
}
partial class App:ApplicationContext {
    public static Options Opt;
    public static App Current;
    public static readonly Color Accent=Color.FromArgb(25,93,190);
    public static string Version=>typeof(App).Assembly.GetName().Version.ToString(3);
    public static void Warn(string text)=>MessageBox.Show(text,"CaptureFlow",MessageBoxButtons.OK,MessageBoxIcon.Information);
    public static void Safe(Action act){try{act();}catch(Exception ex){Warn(ex.Message);}}
    public static bool Copy(Bitmap b){
        try{
            var data=new DataObject(DataFormats.Bitmap,b);
            // Standard clipboard bitmaps can lose their alpha channel.
            using var png=b.Tag==FreehandMask.TransparentCapture?new MemoryStream():null;
            if(png!=null){
                b.Save(png,ImageFormat.Png);png.Position=0;
                data.SetData("PNG",false,png);
            }
            Clipboard.SetDataObject(data,true,8,60);return true;
        }
        catch(Exception e){Warn("복사 실패 · "+e.Message);return false;}
    }
    public static void SaveImage(Bitmap b,string file)=>SafeFiles.Image(b,file,true);
    [STAThread] static int Main(string[] args){
        if(args.FirstOrDefault()=="--startup-task")return ElevatedStartup.RunHelper(args);
        if(args.FirstOrDefault()=="--remove-startup"){
            try{
                if((ElevatedStartup.IsInstalled||File.Exists(ElevatedStartup.ProtectedInstallPath))&&!ElevatedStartup.Configure(null,false,true))return 1;
                ScreenClip.Remove();return 0;
            }
            catch(Exception e){Warn(e.Message);return 1;}
        }
        if(args.FirstOrDefault()=="--apply-update")return Updates.Apply(args);
        bool upgraded=args.Length==2&&args[0]=="--updated";
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetDefaultFont(new Font("Malgun Gothic",10));
        bool clip=ScreenClip.Valid(args);
        if(args.FirstOrDefault()=="--screenclip"&&!clip)return 2;
        if(args.Contains("--test"))return Tests.Run();
        using var mutex=new Mutex(true,@"Local\CaptureFlow.Desktop",out bool first);
        if(!first&&clip)return ScreenClip.Forward()?0:StandaloneClip();
        if(!first&&args.Contains("--takeover")){
            if(!AcceptTakeover(args,mutex)){Warn("관리자 모드로 전환하지 못했습니다. 기존 실행 상태를 확인하세요.");return 2;}
        }else if(!first){Warn("이미 실행 중입니다. 작업 표시줄의 숨겨진 아이콘에서 CaptureFlow를 열 수 있습니다.");return 0;}
        Opt=Options.Load();Drafts.Cleanup();
        SafeFiles.RefreshLegacyUninstaller();
        if(!upgraded)Updates.Cleanup();
        Application.ThreadException+=(_,e)=>Warn(e.Exception.Message);
        using var app=new App();
        if(upgraded&&app.hook==0){app.Quit(true);return 5;}
        Current=app;
        app.dispatch.BeginInvoke((Action)(async ()=>{
            if(upgraded)Updates.SignalReady(args[1]);
            if(clip)app.OpenScreenClip();
            if(Options.RecoveryNote!=null)Warn(Options.RecoveryNote);
            if(args.Contains("--welcome")||Options.RecoveryNote!=null)app.Settings();
            if(Opt.Update&&!upgraded&&!args.Contains("--recovered"))await Updates.Check(false);
        }));
        Application.Run(app);
        return 0;
    }
    delegate IntPtr Callback(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookEx(int id,Callback cb,IntPtr instance,uint thread);
    [DllImport("kernel32.dll")]static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    static bool Down(int key)=>GetAsyncKeyState(key)<0;
    Callback callback;
    Thread keysThread;
    Control keyPump;
    volatile bool quitting;
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    sealed class ShortcutPump(App owner):Control {
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312 && (m.WParam==1||m.WParam==2)){
                long now=Environment.TickCount64;
                bool backup=m.WParam==2;
                if(!owner.quitting)try{owner.dispatch.BeginInvoke((Action)(()=>{if(owner.quitting)return;
                    if(backup)owner.backupStatus=Stamp("보조 키 수신");
                    else owner.primaryStatus=Stamp("Windows 단축키 수신");
                    owner.Trigger(now);}));}
                catch(InvalidOperationException){}
                return;
            }
            base.WndProc(ref m);
        }
    }
    bool alternate,primary;
    void RefreshShortcut(){
        if(quitting||keyPump==null||keyPump.IsDisposed)return;
        try{keyPump.BeginInvoke((Action)(()=>{
            if(quitting)return;
            var fresh=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
            if(fresh==0){focusStatus=Stamp("재연결 실패 "+Marshal.GetLastWin32Error());return;}
            var old=hook;hook=fresh;
            if(old!=0)UnhookWindowsHookEx(old);
            // A release outside this desktop may have been missed.
            if(!Down(83))held=false;
            Array.Clear(modifiers);
            focusStatus=Stamp("단축키 재연결 완료");
        }));}catch(InvalidOperationException){}
    }
    void StartShortcut(){
        // A slow save or a modal dialog must not block low-level input dispatch.
        using var ready=new ManualResetEventSlim();
        string failure=null;
        callback=Keyboard;
        keysThread=new Thread(()=>{
            try{
                using var pump=new ShortcutPump(this);
                _=pump.Handle;
                keyPump=pump;
                hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
                if(hook==0){failure=Marshal.GetLastWin32Error().ToString();return;}
                primary=RegisterHotKey(pump.Handle,1,0x400C,83);
                primaryError=primary?0:Marshal.GetLastWin32Error();
                alternate=RegisterHotKey(pump.Handle,2,0x4006,0x7A);
                ready.Set();
                try{Application.Run();}
                finally{
                    if(primary)UnregisterHotKey(pump.Handle,1);
                    if(alternate)UnregisterHotKey(pump.Handle,2);
                }
            }catch(Exception ex){failure=ex.Message;}
            finally{
                if(hook!=0)UnhookWindowsHookEx(hook);
                else ready.Set();
            }
        }){Name="CaptureFlow shortcut",IsBackground=true};
        keysThread.SetApartmentState(ApartmentState.STA);
        keysThread.Start();ready.Wait();
        if(failure!=null&&!Environment.GetCommandLineArgs().Contains("--updated"))Warn("단축키 연결 실패 · "+failure+"\n트레이 메뉴에서 캡처할 수 있습니다.");
    }
    void StopShortcut(){
        quitting=true;
        if(keysThread?.IsAlive!=true)return;
        try{keyPump?.BeginInvoke((Action)Application.ExitThread);}
        catch(InvalidOperationException){}
        keysThread.Join(1500);
    }
    IntPtr hook;
    bool held;
    readonly long[] modifiers=new long[256];
    bool RecentDown(int k)=>Down(k)||(modifiers[k]!=0&&Environment.TickCount64-modifiers[k]<250);
    Control dispatch=new();
    NotifyIcon tray=new();
    Selector picker;
    Bitmap last;
    Form toast,settings;
    Recorder recorder;
    long pressed;
    int delayed;
    bool starting;
    [DllImport("dwmapi.dll")]static extern int DwmFlush();
    Timer check=new(){Interval=6*3600000};
    // Only consume the requested chord, including its repeats and matching key-up.
    IntPtr Keyboard(int n,IntPtr w,IntPtr l){
        if(!quitting && n>=0){
            int vk=Marshal.ReadInt32(l);
            bool up=w==0x101||w==0x105;
            if(vk is 91 or 92 or 160 or 161 or 16)modifiers[vk]=up?0:Environment.TickCount64;
            if(!IsCaptureKey(vk,vk==0xE5?Marshal.ReadInt32(l,4):0))return CallNextHookEx(hook,n,w,l);
            if(held){if(up)held=false;return 1;}
            if(!up && (RecentDown(91)||RecentDown(92)) && (RecentDown(16)||RecentDown(160)||RecentDown(161))){
                if(Down(17)||Down(18)){
                    primaryStatus=Stamp("Ctrl 또는 Alt 동시 입력");
                    return CallNextHookEx(hook,n,w,l);
                }
                held=true;
                long now=Environment.TickCount64;
                bool ime=vk==0xE5;
                try{dispatch.BeginInvoke((Action)(()=>{if(!quitting){
                    primaryStatus=Stamp(ime?"한글 입력기 경유":"키보드 훅 수신");Trigger(now);
                }}));}
                catch(InvalidOperationException){held=false;return CallNextHookEx(hook,n,w,l);}
                return 1;
            }
        }
        return CallNextHookEx(hook,n,w,l);
    }
    void Trigger(long now){
        if(recorder!=null){recorder.Stop();return;}
        if(starting)return;
        if(picker!=null){if(now-pressed<=Opt.Interval)picker.Video();return;}
        pressed=now;
        Start(false);
    }
    App(){
        _=dispatch.Handle;
        var menu=FlowUI.Menu();
        void Item(string t,Action a)=>menu.Items.Add(t,null,(_,_)=>Safe(a));
        Item("새 캡처    Win + Shift + S",()=>Start(false));
        Item(GameCompatibility.IsElevated?"게임 호환 관리자 모드 켜짐":"게임 호환 · 관리자 권한으로 다시 시작",GameRestart);
        Item("단축키 다시 연결",RefreshShortcut);
        Item("단축키 진단",KeyReport);
        Item("Windows 기본 캡처 앱 설정",ScreenClip.Offer);
        Item("영역 녹화    두 번 누르기",()=>Start(true));
        Item("녹화 종료",()=>recorder?.Stop());
        foreach(int seconds in new[]{3,5,10})Item(seconds+"초 후 캡처",async ()=>{
            delayed++;
            try{await Task.Delay(seconds*1000);Start(false);}
            finally{delayed--;}
        });
        menu.Items.Add(new ToolStripSeparator());
        Item("최근 캡처 편집",Recent);
        Item("이미지 열기",Open);
        Item("저장 폴더",()=>{Directory.CreateDirectory(Opt.Folder);Launch(Opt.Folder);});
        Item("설정",Settings);
        Item("업데이트 확인",async ()=>await Updates.Check(true));
        Item("종료",()=>Quit(false));
        tray.Icon=FlowUI.Small;tray.Text="CaptureFlow  "+Version;
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Settings();tray.Visible=true;
        StartShortcut();WatchFocus();ListenScreenClip();
        if(alternate)Item("게임 캡처    Ctrl + Shift + F11",()=>Start(false));
        check.Tick+=async (_,_)=>{if(Opt.Update)await Updates.Check(false);};check.Start();
    }
    public bool Busy=>starting||delayed>0||toast!=null||picker!=null||recorder!=null||Application.OpenForms.Cast<Form>().Any(f=>f is Editor||f==settings);
    public void Quit(bool update){
        if(recorder!=null){recorder.Stop();Warn("녹화 저장 후 다시 시도해 주세요.");return;}
        if(!update&&Busy&&MessageBox.Show("열린 창과 저장하지 않은 편집을 닫을까요?","CaptureFlow",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        check.Dispose();EndWatch();StopScreenClip();StopShortcut();tray.Visible=false;tray.Dispose();last?.Dispose();ExitThread();
    }
    public static void Launch(string path)=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    public void Open(){
        using var d=new OpenFileDialog{Filter="이미지|*.png;*.jpg;*.jpeg;*.bmp"};
        if(d.ShowDialog()==DialogResult.OK){using var img=Image.FromFile(d.FileName);new Editor(new Bitmap(img)).Show();}
    }
    void Recent(){
        if(last==null){Warn("아직 캡처가 없습니다.");return;}
        var copy=(Bitmap)last.Clone();copy.Tag=last.Tag;new Editor(copy).Show();
    }
    public void Start(bool video,Editor origin=null){
        if(starting||picker!=null||recorder!=null)return;
        starting=true;
        var state=origin?.WindowState??FormWindowState.Normal;
        void Restore(){
            if(origin==null||origin.IsDisposed||quitting)return;
            if(!origin.Visible)origin.Show();
            if(origin.WindowState!=state)origin.WindowState=state;
            origin.Activate();
            origin=null;
        }
        try{
            // Wait until the desktop compositor has removed the old preview/editor.
            if(origin!=null||toast!=null){
                toast?.Close();origin?.Hide();DwmFlush();
            }
            var sel=new Selector(video);picker=sel;
            // Post to the permanent UI handle, independent of the closing window.
            sel.FormClosed+=(_,_)=>dispatch.BeginInvoke((Action)(async ()=>{
                picker=null;
                if(quitting){sel.Result?.Dispose();return;}
                try{
                    if(sel.Area.Width>0)await Record(sel.Area);
                    else{
                        Restore();
                        if(sel.Result!=null)Receive(sel.Result);
                    }
                }finally{Restore();}
            }));
            sel.Show();sel.Activate();RaisePicker(sel);
        }catch(Exception ex){picker?.Dispose();picker=null;Restore();Warn(ex.Message);}
        finally{starting=false;}
    }
    async Task Record(Rectangle region){
        recorder=new Recorder();
        string file=null;
        try{
            using(var frame=new RecordFrame(region)){
                if(!RecordFrame.Confirm(region,recorder)||recorder.Stopped)return;
                tray.Text="● 녹화 중 · Win + Shift + S 종료";tray.Icon=SystemIcons.Warning;
                DwmFlush();
                using var indicator=new RecordingBar(region,recorder);indicator.Show();
                file=Drafts.New(".mp4");
                await recorder.Run(region,file);
            }
            tray.Text="CaptureFlow  "+Version;tray.Icon=FlowUI.Small;
            if(!recorder.Discard)Drafts.Review(file);
        }catch(OperationCanceledException) when(recorder.Stopped){}
        catch(Exception e){Warn("녹화 실패 · "+e.Message);}
        finally{
            if(file!=null)Drafts.Delete(file);
            recorder=null;tray.Text="CaptureFlow  "+Version;tray.Icon=FlowUI.Small;
        }
    }
    void Receive(Bitmap b){
        toast?.Close();
        last?.Dispose();last=b;
        // Automatic clipboard copy never enters the editor's explicit save-on-copy path.
        bool copied=Copy(b);
        if(Opt.Direct||!copied)Recent();
        else if(Opt.Notify)Notice("원본 복사 완료   ·   클릭하여 편집",b,Recent);
    }
    void Notice(string text,Bitmap preview,Action click){
        toast?.Close();
        var box=new Popup{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,BackColor=FlowUI.Panel,ForeColor=Color.White,StartPosition=FormStartPosition.Manual,Size=new Size(340,preview==null?64:190),Padding=new Padding(8),Cursor=Cursors.Hand};
        toast=box;
        var r=Screen.FromPoint(Cursor.Position).WorkingArea;
        box.Location=new Point(r.Right-box.Width-16,r.Bottom-box.Height-16);
        var label=new Label{Text=text,ForeColor=FlowUI.Mint,Dock=DockStyle.Bottom,Height=44,TextAlign=ContentAlignment.MiddleCenter};
        var image=new PictureBox{Dock=DockStyle.Fill,Image=preview,SizeMode=PictureBoxSizeMode.Zoom};
        box.Controls.Add(image);box.Controls.Add(label);
        foreach(Control c in box.Controls)c.Click+=(_,_)=>{box.Close();Safe(click);};
        var t=new Timer{Interval=6500};t.Tick+=(_,_)=>box.Close();box.FormClosed+=(_,_)=>{t.Dispose();toast=null;};box.Show();t.Start();
    }
    class Popup:Form{
        protected override bool ShowWithoutActivation=>true;
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape){Close();return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
    }
    public void Settings(){
        if(settings!=null){settings.Activate();return;}
        var f=settings=new Form{Text="CaptureFlow   ·   설정",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(734,588),FormBorderStyle=FormBorderStyle.Sizable,MaximizeBox=true,AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96)};
        FlowUI.Style(f);
        f.FormClosed+=(_,_)=>settings=null;
        var foot=new Panel{Dock=DockStyle.Bottom,Width=f.ClientSize.Width,Height=68,BackColor=FlowUI.Panel};
        var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
        f.Controls.Add(body);f.Controls.Add(foot);
        T Put<T>(Control parent,T c,int x,int y,int w,int h) where T:Control{
            c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
        }
        Label Note(Control parent,string text,int x,int y,int w,int h,Color color,int size=10,bool bold=false)=>
            Put(parent,new Label{Text=text,ForeColor=color,Font=new Font("Malgun Gothic",size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft},x,y,w,h);
        FlowCard Card(int x,int y,int w,int h,string title){
            var card=Put(body,new FlowCard(),x,y,w,h);
            Note(card,title,18,9,w-36,29,FlowUI.Mint,10,true);return card;
        }
        FlowToggle Flag(Control parent,string title,int y,bool on)=>Put(parent,new FlowToggle{Text=title,Checked=on},18,y,parent.Width-36,34);
        var brand=Put(body,new PictureBox{Image=FlowUI.Large.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},22,21,48,48);
        brand.Disposed+=(_,_)=>brand.Image?.Dispose();
        Note(body,"CaptureFlow",80,20,218,32,FlowUI.Ink,16,true);
        Note(body,"버전 "+Version,82,52,170,20,FlowUI.Muted,9);
        var quick=Card(20,88,226,208,"단축키");
        Note(quick,"Win + Shift + S",18,46,190,24,FlowUI.Ink,12,true);
        Note(quick,"한 번은 캡처, 두 번은 녹화",18,73,200,24,FlowUI.Muted,9);
        Note(quick,"Ctrl + Shift + F11",18,115,198,26,FlowUI.Ink,12,true);
        Note(quick,alternate?"게임용 보조 단축키":"등록 실패 · 다른 앱과 충돌",18,143,200,23,alternate?FlowUI.Muted:FlowUI.Red,9);
        Note(quick,"녹화 중 한 번 누르면 종료",18,171,200,24,FlowUI.Muted,9);
        var sys=Card(20,310,226,188,"시스템");
        const string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key=Registry.CurrentUser.OpenSubKey(run);
        bool hadTask=ElevatedStartup.IsInstalled;
        var startup=Flag(sys,"로그인 시 실행",41,hadTask||key?.GetValue("CaptureFlow")!=null);
        var elevated=Flag(sys,"관리자 권한으로 실행",84,hadTask);
        elevated.Enabled=startup.Checked;
        startup.CheckedChanged+=(_,_)=>{elevated.Enabled=startup.Checked;if(!startup.Checked)elevated.Checked=false;};
        var update=Flag(sys,"자동 업데이트",127,Opt.Update);
        var edit=Card(260,88,450,191,"캡처 및 편집");
        var direct=Flag(edit,"캡처 직후 편집기 열기",41,Opt.Direct);
        var notify=Flag(edit,"편집기를 열지 않을 때 미리보기 표시",76,Opt.Notify);
        notify.Enabled=!direct.Checked;direct.CheckedChanged+=(_,_)=>notify.Enabled=!direct.Checked;
        var close=Flag(edit,"Ctrl+C로 복사하면 편집기 닫기",111,Opt.CloseCopy);
        var save=Flag(edit,"직접 복사할 때 편집본도 파일로 저장",146,Opt.AutoSave);
        var files=Card(260,293,450,151,"저장 위치와 녹화");
        var folder=Put(files,new TextBox{Text=Opt.Folder,BackColor=FlowUI.High,ForeColor=FlowUI.Ink,BorderStyle=BorderStyle.FixedSingle,AccessibleName="저장 폴더"},18,50,320,30);
        Put(files,new FlowAction{Text="찾아보기"},348,45,84,36).Click+=(_,_)=>{using var d=new FolderBrowserDialog{SelectedPath=folder.Text};if(d.ShowDialog(f)==DialogResult.OK)folder.Text=d.SelectedPath;};
        var fmt=Put(files,new ComboBox{AccessibleName="이미지 형식",BackColor=FlowUI.High,ForeColor=FlowUI.Ink,FlatStyle=FlatStyle.Flat,DropDownStyle=ComboBoxStyle.DropDownList},18,101,92,30);fmt.Items.AddRange(["PNG","JPG"]);fmt.SelectedIndex=Opt.Jpg?1:0;
        Note(files,"두 번 누르는 간격 (ms)",145,97,185,32,FlowUI.Muted);
        var delay=Put(files,new NumericUpDown{AccessibleName="녹화 단축키 간격",BackColor=FlowUI.High,ForeColor=FlowUI.Ink,Minimum=200,Maximum=1200,Increment=50,Value=Math.Clamp(Opt.Interval,200,1200)},338,101,94,30);
        Note(body,"캡처한 원본은 클립보드에만 자동 복사됩니다.",270,28,440,34,FlowUI.Muted);
        var compat=Put(body,new FlowAction{Text=GameCompatibility.IsElevated?"관리자 모드 실행 중":"관리자 권한으로 다시 시작",Enabled=!GameCompatibility.IsElevated,BackColor=FlowUI.High},260,457,218,41);
        compat.Click+=(_,_)=>Safe(GameRestart);
        Note(body,"최근 캡처   "+lastCapture,488,458,232,40,FlowUI.Muted,9);
        var cancel=Put(foot,new FlowAction{Text="취소",DialogResult=DialogResult.Cancel},foot.Width-244,14,94,40);
        cancel.Click+=(_,_)=>f.Close();f.CancelButton=cancel;
        var apply=Put(foot,new FlowAction{Text="설정 저장",BackColor=FlowUI.Mint},foot.Width-138,14,116,40);
        apply.Anchor=cancel.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        f.MinimumSize=new Size(480,350);
        apply.Click+=(_,_)=>Safe(()=>{
            if(!Path.IsPathFullyQualified(folder.Text))throw new Exception("저장할 전체 경로를 입력하세요.");
            Directory.CreateDirectory(folder.Text);
            var next=new Options{Direct=direct.Checked,Notify=notify.Checked,AutoSave=save.Checked,CloseCopy=close.Checked,Update=update.Checked,Folder=folder.Text,Jpg=fmt.SelectedIndex==1,Interval=(int)delay.Value};
            using var k=Registry.CurrentUser.CreateSubKey(run);
            var prior=k.GetValue("CaptureFlow",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind=prior==null?RegistryValueKind.String:k.GetValueKind("CaptureFlow");
            bool wantTask=ElevatedStartup.UseElevatedTask(startup.Checked,elevated.Checked);
            if(wantTask!=hadTask&&!ElevatedStartup.Configure(f,wantTask))return;
            try{
                if(ElevatedStartup.UseRegistryRun(startup.Checked,elevated.Checked)){
                    var normal=Path.Combine(Options.Home,"CaptureFlow.exe");
                    var path=Environment.ProcessPath;
                    if(string.Equals(path,ElevatedStartup.ProtectedInstallPath,StringComparison.OrdinalIgnoreCase)&&File.Exists(normal))path=normal;
                    k.SetValue("CaptureFlow","\""+path+"\"");
                }else k.DeleteValue("CaptureFlow",false);
                next.Save();
            }catch{
                if(prior==null)k.DeleteValue("CaptureFlow",false);else k.SetValue("CaptureFlow",prior,kind);
                if(wantTask!=hadTask)ElevatedStartup.Configure(f,hadTask);
                throw;
            }
            Opt=next;f.Close();
        });
        f.Show();
    }
}
