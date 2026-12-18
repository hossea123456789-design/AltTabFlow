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
class App:ApplicationContext {
    public static Options Opt;
    public static App Current;
    public static readonly Color Accent=Color.FromArgb(25,93,190);
    public static string Version=>typeof(App).Assembly.GetName().Version.ToString(3);
    public static void Warn(string text)=>MessageBox.Show(text,"CaptureFlow",MessageBoxButtons.OK,MessageBoxIcon.Information);
    public static void Safe(Action act){try{act();}catch(Exception ex){Warn(ex.Message);}}
    public static bool Copy(Bitmap b){
        try{Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap,b),true,8,60);return true;}
        catch(Exception e){Warn("복사 실패 · "+e.Message);return false;}
    }
    public static void SaveImage(Bitmap b,string file)=>SafeFiles.Image(b,file,true);
    [STAThread] static int Main(string[] args){
        if(args.FirstOrDefault()=="--apply-update")return Updates.Apply(args);
        bool upgraded=args.Length==2&&args[0]=="--updated";
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetDefaultFont(new Font("Malgun Gothic",10));
        if(args.Contains("--test"))return Tests.Run();
        using var mutex=new Mutex(true,@"Local\CaptureFlow.Desktop",out bool first);
        if(!first){Warn("이미 실행 중입니다. 작업 표시줄의 숨겨진 아이콘에서 CaptureFlow를 열 수 있습니다.");return 0;}
        Opt=Options.Load();Drafts.Cleanup();
        SafeFiles.RefreshLegacyUninstaller();
        if(!upgraded)Updates.Cleanup();
        Application.ThreadException+=(_,e)=>Warn(e.Exception.Message);
        using var app=new App();
        if(upgraded&&app.hook==0){app.Quit(true);return 5;}
        Current=app;
        app.dispatch.BeginInvoke((Action)(async ()=>{
            if(upgraded)Updates.SignalReady(args[1]);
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
                if(!owner.quitting)try{owner.dispatch.BeginInvoke((Action)(()=>{if(!owner.quitting)owner.Trigger(now);}));}
                catch(InvalidOperationException){}
                return;
            }
            base.WndProc(ref m);
        }
    }
    bool alternate,primary;
    void RefreshShortcut(){
        keyPump.BeginInvoke((Action)(()=>{
            var fresh=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
            if(fresh!=0){var old=hook;hook=fresh;if(old!=0)UnhookWindowsHookEx(old);}
        }));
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
            if(vk!=83)return CallNextHookEx(hook,n,w,l);
            if(held){if(up)held=false;return 1;}
            if(!up && (RecentDown(91)||RecentDown(92)) && (RecentDown(16)||RecentDown(160)||RecentDown(161)) && !Down(17)&&!Down(18)){
                held=true;
                long now=Environment.TickCount64;
                try{dispatch.BeginInvoke((Action)(()=>{if(!quitting)Trigger(now);}));}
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
        var menu=new ContextMenuStrip();
        void Item(string t,Action a)=>menu.Items.Add(t,null,(_,_)=>Safe(a));
        Item("새 캡처    Win + Shift + S",()=>Start(false));
        Item("단축키 다시 연결",RefreshShortcut);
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
        tray.Icon=SystemIcons.Application;tray.Text="CaptureFlow  "+Version;
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Settings();tray.Visible=true;
        StartShortcut();
        if(alternate)Item("게임 캡처    Ctrl + Shift + F11",()=>Start(false));
        check.Tick+=async (_,_)=>{if(Opt.Update)await Updates.Check(false);};check.Start();
    }
    public bool Busy=>starting||delayed>0||toast!=null||picker!=null||recorder!=null||Application.OpenForms.Cast<Form>().Any(f=>f is Editor||f==settings);
    public void Quit(bool update){
        if(recorder!=null){recorder.Stop();Warn("녹화 저장 후 다시 시도해 주세요.");return;}
        if(!update&&Busy&&MessageBox.Show("열린 창과 저장하지 않은 편집을 닫을까요?","CaptureFlow",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        check.Dispose();StopShortcut();tray.Visible=false;tray.Dispose();last?.Dispose();ExitThread();
    }
    public static void Launch(string path)=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    public void Open(){
        using var d=new OpenFileDialog{Filter="이미지|*.png;*.jpg;*.jpeg;*.bmp"};
        if(d.ShowDialog()==DialogResult.OK){using var img=Image.FromFile(d.FileName);new Editor(new Bitmap(img)).Show();}
    }
    void Recent(){
        if(last==null){Warn("아직 캡처가 없습니다.");return;}
        new Editor((Bitmap)last.Clone()).Show();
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
            sel.Show();sel.Activate();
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
            tray.Text="CaptureFlow  "+Version;tray.Icon=SystemIcons.Application;
            if(!recorder.Discard)Drafts.Review(file);
        }catch(OperationCanceledException) when(recorder.Stopped){}
        catch(Exception e){Warn("녹화 실패 · "+e.Message);}
        finally{
            if(file!=null)Drafts.Delete(file);
            recorder=null;tray.Text="CaptureFlow  "+Version;tray.Icon=SystemIcons.Application;
        }
    }
    void Receive(Bitmap b){
        toast?.Close();
        last?.Dispose();last=b;
        if(Opt.Direct)Recent();
        else if(Opt.Notify)Notice("편집하려면 클릭   ·   아직 저장되지 않음",b,Recent);
    }
    void Notice(string text,Bitmap preview,Action click){
        toast?.Close();
        var box=new Popup{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,BackColor=Color.FromArgb(25,36,54),ForeColor=Color.White,StartPosition=FormStartPosition.Manual,Size=new Size(340,preview==null?64:190),Padding=new Padding(8),Cursor=Cursors.Hand};
        toast=box;
        var r=Screen.FromPoint(Cursor.Position).WorkingArea;
        box.Location=new Point(r.Right-box.Width-16,r.Bottom-box.Height-16);
        var label=new Label{Text=text,Dock=DockStyle.Bottom,Height=44,TextAlign=ContentAlignment.MiddleCenter};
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
        var f=settings=new Form{Text="CaptureFlow   /   설정     "+Version,StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(510,515),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(245,248,252),ForeColor=Color.FromArgb(28,40,64),AutoScaleMode=AutoScaleMode.Dpi};
        f.FormClosed+=(_,_)=>settings=null;
        T Add<T>(T c,int x,int y,int w,int h=32) where T:Control{if(c is Button btn){btn.FlatStyle=FlatStyle.Flat;btn.FlatAppearance.BorderSize=0;btn.Cursor=Cursors.Hand;if(btn.BackColor!=Accent)btn.BackColor=Color.FromArgb(225,233,246);}
            c.SetBounds(x,y,w,h);f.Controls.Add(c);return c;}
        CheckBox Flag(string s,int y,bool on)=>Add(new CheckBox{Text=s,Checked=on},24,y,465);
        Add(new Label{Text="Win + Shift + S    한 번 캡처  /  두 번 녹화",ForeColor=Accent,Font=new Font(f.Font,FontStyle.Bold)},24,20,465);
        var direct=Flag("캡처 직후 편집기 열기",61,Opt.Direct);
        var notify=Flag("바로 편집이 꺼져 있을 때 미리보기 표시",97,Opt.Notify);
        var close=Flag("편집기에서 Ctrl+C로 복사에 성공하면 창 닫기",133,Opt.CloseCopy);
        var save=Flag("이미지 복사에 성공하면 편집본도 파일로 저장",169,Opt.AutoSave);
        var folder=Add(new TextBox{Text=Opt.Folder},24,211,360);
        Add(new Button{Text="경로 선택"},390,208,96).Click+=(_,_)=>{using var d=new FolderBrowserDialog{SelectedPath=folder.Text};if(d.ShowDialog()==DialogResult.OK)folder.Text=d.SelectedPath;};
        var fmt=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},24,256,98);fmt.Items.AddRange(["PNG","JPG"]);fmt.SelectedIndex=Opt.Jpg?1:0;
        Add(new Label{Text="두 번 입력 간격 (ms)"},154,259,180);
        var delay=Add(new NumericUpDown{Minimum=200,Maximum=1200,Increment=50,Value=Math.Clamp(Opt.Interval,200,1200)},348,256,138);
        const string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key=Registry.CurrentUser.OpenSubKey(run);
        var startup=Flag("Windows 로그인 시 실행",300,key?.GetValue("CaptureFlow")!=null);
        var update=Flag("GitHub 자동 업데이트  (편집·녹화 중에는 보류)",336,Opt.Update);
        Add(new Label{Text=(alternate?"게임 캡처   Ctrl + Shift + F11":"Ctrl + Shift + F11 등록 실패 · 다른 앱과 충돌 가능")+"\n녹화 중에는 같은 단축키를 한 번 누르면 종료됩니다.",ForeColor=Color.DimGray},24,384,465,62);
        var cancel=Add(new Button{Text="취소",DialogResult=DialogResult.Cancel},250,453,100,40);
        cancel.Click+=(_,_)=>f.Close();f.CancelButton=cancel;
        var apply=Add(new Button{Text="저장",BackColor=Accent,ForeColor=Color.White,FlatStyle=FlatStyle.Flat},360,453,126,40);
        apply.Click+=(_,_)=>Safe(()=>{
            if(!Path.IsPathFullyQualified(folder.Text))throw new Exception("저장할 전체 경로를 입력하세요.");
            Directory.CreateDirectory(folder.Text);
            var next=new Options{Direct=direct.Checked,Notify=notify.Checked,AutoSave=save.Checked,CloseCopy=close.Checked,Update=update.Checked,Folder=folder.Text,Jpg=fmt.SelectedIndex==1,Interval=(int)delay.Value};
            using var k=Registry.CurrentUser.CreateSubKey(run);
            var prior=k.GetValue("CaptureFlow",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind=prior==null?RegistryValueKind.String:k.GetValueKind("CaptureFlow");
            if(startup.Checked)k.SetValue("CaptureFlow","\""+Environment.ProcessPath+"\"");else k.DeleteValue("CaptureFlow",false);
            try{next.Save();}
            catch{
                if(prior==null)k.DeleteValue("CaptureFlow",false);else k.SetValue("CaptureFlow",prior,kind);
                throw;
            }
            Opt=next;f.Close();
        });
        f.Show();
    }
}
