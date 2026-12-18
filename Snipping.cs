using System.Runtime.InteropServices;
using System.Drawing.Imaging;

static class Snipping {
    [ComImport,Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivation {
        void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,IntPtr args,uint options,out uint pid);
        void ActivateForFile([MarshalAs(UnmanagedType.LPWStr)]string id,IntPtr items,[MarshalAs(UnmanagedType.LPWStr)]string verb,out uint pid);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHCreateShellItemArrayFromShellItem(IntPtr item,ref Guid iid,out IntPtr array);
    public static void Open(Bitmap b){
        string file=Drafts.New(".png");
        IntPtr item=0,items=0;
        IActivation app=null;
        try{
            b.Save(file,ImageFormat.Png);
            Guid one=new("43826d1e-e718-42ee-bc55-a1e261c37bfe"),many=new("b63ea76d-1f85-456f-a19c-48159efa858b");
            SHCreateItemFromParsingName(file,0,ref one,out item);
            SHCreateShellItemArrayFromShellItem(item,ref many,out items);
            app=(IActivation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")));
            app.ActivateForFile("Microsoft.ScreenSketch_8wekyb3d8bbwe!App",items,"open",out _);
            _=Task.Delay(TimeSpan.FromMinutes(2)).ContinueWith(_=>Drafts.Delete(file));
        }catch{
            Drafts.Delete(file);
            throw new Exception("Windows 캡처 도구로 이미지를 열지 못했습니다. 편집기의 ‘글자 인식’을 이용하세요.");
        }finally{
            if(items!=0)Marshal.Release(items);
            if(item!=0)Marshal.Release(item);
            if(app!=null)Marshal.ReleaseComObject(app);
        }
    }
}
