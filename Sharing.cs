using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;

sealed class Sharing:IDisposable {
    [ComImport,Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShareInterop{
        IntPtr GetForWindow(IntPtr window,ref Guid iid);
        void ShowShareUIForWindow(IntPtr window);
    }
    DataTransferManager manager;
    byte[] png;
    public void Show(IntPtr handle,Bitmap b){
        using var stream=new MemoryStream();b.Save(stream,ImageFormat.Png);png=stream.ToArray();
        var api=DataTransferManager.As<IShareInterop>();
        if(manager==null){
            Guid id=new("a5caee9b-8708-49d1-8d36-67d25a8da00c");
            var ptr=api.GetForWindow(handle,ref id);
            try{manager=WinRT.MarshalInterface<DataTransferManager>.FromAbi(ptr);}
            finally{Marshal.Release(ptr);}
            manager.DataRequested+=Request;
        }
        api.ShowShareUIForWindow(handle);
    }
    async void Request(DataTransferManager sender,DataRequestedEventArgs args){
        var req=args.Request;
        var defer=req.GetDeferral();
        try{
            var data=new InMemoryRandomAccessStream();
            await data.WriteAsync(png.AsBuffer());data.Seek(0);
            req.Data.Properties.Title="CaptureFlow";
            req.Data.SetBitmap(RandomAccessStreamReference.CreateFromStream(data));
        }catch(Exception ex){req.FailWithDisplayText(ex.Message);}
        finally{defer.Complete();}
    }
    public void Dispose(){if(manager!=null){manager.DataRequested-=Request;manager=null;}}
}
