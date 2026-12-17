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
    public static Options Load(){
        try{return JsonSerializer.Deserialize<Options>(File.ReadAllText(FileName))??new();}
        catch{return new();}
    }
    public void Save(){
        Directory.CreateDirectory(Home);
        File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(this));
        File.Move(FileName+".tmp",FileName,true);
    }
    public string Next(string ext){
        Directory.CreateDirectory(Folder);
        return Path.Combine(Folder,"Capture_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N")[..4]+ext);
    }
}
class App:ApplicationContext {
    public static Options Opt=Options.Load();
    public static App Current;
    public static readonly Color Accent=Color.FromArgb(21,104,207);
    public static string Version=>"0.1.0";
    public static void Warn(string text)=>MessageBox.Show(text,"CaptureFlow",MessageBoxButtons.OK,MessageBoxIcon.Information);
    public static void Safe(Action act){try{act();}catch(Exception ex){Warn(ex.Message);}}
    public static bool Copy(Bitmap b){
        try{Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap,b),true,8,60);return true;}
        catch(Exception e){Warn("복사 실패 · "+e.Message);return false;}
    }
    public static void SaveImage(Bitmap b,string file){
        using var stream=File.Create(file);
        b.Save(stream,Path.GetExtension(file).Equals(".png",StringComparison.OrdinalIgnoreCase)?ImageFormat.Png:ImageFormat.Jpeg);
    }
    [STAThread] static int Main(string[] args){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetDefaultFont(new Font("Malgun Gothic",10));
        if(args.Contains("--test"))return Tests.Run();
        using var mutex=new Mutex(true,@"Local\CaptureFlow.Desktop",out bool first);
        if(!first){Warn("이미 실행 중입니다. 작업 표시줄의 숨겨진 아이콘에서 CaptureFlow를 열 수 있습니다.");return 0;}
        Application.ThreadException+=(_,e)=>Warn(e.Exception.Message);
        using var app=new App();
        Current=app;
        app.dispatch.BeginInvoke((Action)(async ()=>{
            if(args.Contains("--welcome"))app.Settings();
            if(Opt.Update&&!args.Contains("--recovered"))await Updates.Check(false);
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
    IntPtr hook;
    bool held;
    Control dispatch=new();
    NotifyIcon tray=new();
    Selector picker;
    Bitmap last;
    Form toast,settings;
    Recorder recorder;
    long pressed;
    Timer check=new(){Interval=6*3600000};
    // Only consume the requested chord, including its repeats and matching key-up.
    IntPtr Keyboard(int n,IntPtr w,IntPtr l){
        if(n>=0 && Marshal.ReadInt32(l)==83){
            bool up=w==0x101||w==0x105;
            if(held){if(up)held=false;return 1;}
            if(!up && (Down(91)||Down(92)) && Down(16) && !Down(17)&&!Down(18)){
                held=true;
                long now=Environment.TickCount64;
                dispatch.BeginInvoke((Action)(()=>Trigger(now)));
                return 1;
            }
        }
        return CallNextHookEx(hook,n,w,l);
    }
    void Trigger(long now){
        if(recorder!=null){recorder.Stop();return;}
        if(picker!=null){if(now-pressed<=Opt.Interval)picker.Video();return;}
        pressed=now;
        Start(false);
    }
    App(){
        _=dispatch.Handle;
        var menu=new ContextMenuStrip();
        void Item(string t,Action a)=>menu.Items.Add(t,null,(_,_)=>Safe(a));
        Item("새 캡처    Win + Shift + S",()=>Start(false));
        Item("영역 녹화    두 번 누르기",()=>Start(true));
        Item("녹화 종료",()=>recorder?.Stop());
        Item("3초 후 캡처",async ()=>{await Task.Delay(3000);Start(false);});
        Item("5초 후 캡처",async ()=>{await Task.Delay(5000);Start(false);});
        Item("10초 후 캡처",async ()=>{await Task.Delay(10000);Start(false);});
        menu.Items.Add(new ToolStripSeparator());
        Item("최근 캡처 편집",Recent);
        Item("이미지 열기",Open);
        Item("저장 폴더",()=>{Directory.CreateDirectory(Opt.Folder);Launch(Opt.Folder);});
        Item("설정",Settings);
        Item("업데이트 확인",async ()=>await Updates.Check(true));
        Item("종료",()=>Quit(false));
        tray.Icon=SystemIcons.Application;tray.Text="CaptureFlow  "+Version;
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Settings();tray.Visible=true;
        callback=Keyboard;hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
        if(hook==0)Warn("단축키 연결 실패 · "+Marshal.GetLastWin32Error()+"\n트레이 메뉴에서 캡처할 수 있습니다.");
        check.Tick+=async (_,_)=>{if(Opt.Update)await Updates.Check(false);};check.Start();
    }
    public bool Busy=>picker!=null||recorder!=null||Application.OpenForms.Cast<Form>().Any(f=>f is Editor||f==settings);
    public void Quit(bool update){
        if(recorder!=null){recorder.Stop();Warn("녹화 저장 후 다시 시도해 주세요.");return;}
        if(!update&&Busy&&MessageBox.Show("열린 창과 저장하지 않은 편집을 닫을까요?","CaptureFlow",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        check.Dispose();UnhookWindowsHookEx(hook);tray.Visible=false;tray.Dispose();last?.Dispose();ExitThread();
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
    public void Start(bool video){
        if(picker!=null||recorder!=null)return;
        toast?.Close();
        try{
            var sel=new Selector(video);picker=sel;
            sel.FormClosed+=async (_,_)=>{
                picker=null;
                if(sel.Result!=null)Receive(sel.Result);
                else if(sel.Area.Width>0)await Record(sel.Area);
            };
            sel.Show();sel.Activate();
        }catch(Exception ex){picker=null;Warn(ex.Message);}
    }
    async Task Record(Rectangle region){
        recorder=new Recorder();tray.Text="● 녹화 중 · Win + Shift + S 종료";tray.Icon=SystemIcons.Warning;
        try{
            await Task.Delay(220);
            using var indicator=new RecordingBar(region,recorder);indicator.Show();
            var file=Opt.Next(".mp4");
            await recorder.Run(region,file);
            if(Opt.Notify)Notice("녹화 완료   ·   재생",null,()=>Launch(file));
        }catch(Exception e){Warn("녹화 실패 · "+e.Message);}
        finally{recorder=null;tray.Text="CaptureFlow  "+Version;tray.Icon=SystemIcons.Application;}
    }
    void Receive(Bitmap b){
        last?.Dispose();last=b;
        var ok=Copy(b);
        if(Opt.AutoSave)Safe(()=>SaveImage(b,Opt.Next(Opt.Jpg?".jpg":".png")));
        if(Opt.Direct||!ok)Recent();
        else if(Opt.Notify)Notice("클립보드에 복사됨   ·   편집",b,Recent);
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
    class Popup:Form{protected override bool ShowWithoutActivation=>true;}
    public void Settings(){
        if(settings!=null){settings.Activate();return;}
        var f=settings=new Form{Text="CaptureFlow   /   설정     "+Version,StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(510,515),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.White,AutoScaleMode=AutoScaleMode.Dpi};
        f.FormClosed+=(_,_)=>settings=null;
        T Add<T>(T c,int x,int y,int w,int h=32) where T:Control{c.SetBounds(x,y,w,h);f.Controls.Add(c);return c;}
        CheckBox Flag(string s,int y,bool on)=>Add(new CheckBox{Text=s,Checked=on},24,y,465);
        Add(new Label{Text="Win + Shift + S    한 번 캡처  /  두 번 녹화",ForeColor=Accent,Font=new Font(f.Font,FontStyle.Bold)},24,20,465);
        var direct=Flag("캡처 직후 편집기 열기",61,Opt.Direct);
        var notify=Flag("우측 하단 알림 표시  (바로 편집 시 사진 알림 생략)",97,Opt.Notify);
        var close=Flag("편집기에서 Ctrl+C로 복사에 성공하면 창 닫기",133,Opt.CloseCopy);
        var save=Flag("캡처 원본 자동 저장",169,Opt.AutoSave);
        var folder=Add(new TextBox{Text=Opt.Folder},24,211,360);
        Add(new Button{Text="경로 선택"},390,208,96).Click+=(_,_)=>{using var d=new FolderBrowserDialog{SelectedPath=folder.Text};if(d.ShowDialog()==DialogResult.OK)folder.Text=d.SelectedPath;};
        var fmt=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},24,256,98);fmt.Items.AddRange(["PNG","JPG"]);fmt.SelectedIndex=Opt.Jpg?1:0;
        Add(new Label{Text="두 번 입력 간격 (ms)"},154,259,180);
        var delay=Add(new NumericUpDown{Minimum=200,Maximum=1200,Increment=50,Value=Math.Clamp(Opt.Interval,200,1200)},348,256,138);
        const string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key=Registry.CurrentUser.OpenSubKey(run);
        var startup=Flag("Windows 로그인 시 실행",300,key?.GetValue("CaptureFlow")!=null);
        var update=Flag("GitHub 자동 업데이트  (편집·녹화 중에는 보류)",336,Opt.Update);
        Add(new Label{Text="녹화 종료는 Win + Shift + S를 다시 누르세요.\n설정은 트레이 아이콘을 두 번 클릭해 열 수 있습니다.",ForeColor=Color.DimGray},24,384,465,62);
        Add(new Button{Text="취소"},250,453,100,40).Click+=(_,_)=>f.Close();
        var apply=Add(new Button{Text="저장",BackColor=Accent,ForeColor=Color.White,FlatStyle=FlatStyle.Flat},360,453,126,40);
        apply.Click+=(_,_)=>Safe(()=>{
            if(!Path.IsPathFullyQualified(folder.Text))throw new Exception("저장할 전체 경로를 입력하세요.");
            Directory.CreateDirectory(folder.Text);
            var next=new Options{Direct=direct.Checked,Notify=notify.Checked,AutoSave=save.Checked,CloseCopy=close.Checked,Update=update.Checked,Folder=folder.Text,Jpg=fmt.SelectedIndex==1,Interval=(int)delay.Value};
            using var k=Registry.CurrentUser.CreateSubKey(run);
            if(startup.Checked)k.SetValue("CaptureFlow","\""+Environment.ProcessPath+"\"");else k.DeleteValue("CaptureFlow",false);
            next.Save();Opt=next;f.Close();
        });
        f.Show();
    }
}
