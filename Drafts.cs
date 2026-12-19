static class Drafts {
    static string Root=>Path.Combine(Options.Home,"Temporary");
    public static string New(string extension){
        Directory.CreateDirectory(Root);
        return Path.Combine(Root,"draft-"+Guid.NewGuid().ToString("N")+extension);
    }
    public static void Delete(string path){
        try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static void Cleanup(){
        try{
            if(!Directory.Exists(Root))return;
            foreach(var pattern in new[]{"draft-*.mp4","draft-*.gif","draft-*.frames","draft-*.png",".captureflow-*.mp4"})
                foreach(var f in Directory.EnumerateFiles(Root,pattern))Delete(f);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static void Review(string path){
        using var f=new Form{Text="녹화 완료",FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(480,94),AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,TopMost=true,BackColor=Color.White,MaximizeBox=false,MinimizeBox=false};
        FlowUI.Style(f);
        f.SuspendLayout();
        f.Controls.Add(new FlowNote{Name="summary",Text=$"MP4   ·   {new FileInfo(path).Length/1048576d:N1} MB   ·   복사 시 파일도 저장됩니다.",
            ForeColor=FlowUI.Muted,Bounds=new Rectangle(14,8,452,24)});
        Button Add(string label,int x,Color bg){
            var b=new FlowAction{Text=label,Location=new Point(x,42),Size=new Size(label=="다른 이름으로 저장"?176:130,38),FlatStyle=FlatStyle.Flat,BackColor=bg,ForeColor=bg==FlowUI.Mint?Color.White:Color.Black};
            b.FlatAppearance.BorderSize=0;f.Controls.Add(b);return b;
        }
        var cancel=Add("폐기  Esc",14,FlowUI.Base);
        f.CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
        var save=Add("다른 이름으로 저장",152,FlowUI.High);
        save.Click+=(_,_)=>App.Safe(()=>{
            using var d=new SaveFileDialog{Filter="MP4|*.mp4",InitialDirectory=App.Opt.Folder,FileName="Capture_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".mp4"};
            if(d.ShowDialog(f)!=DialogResult.OK)return;
            SafeFiles.Write(d.FileName,s=>{using var input=File.OpenRead(path);input.CopyTo(s);});
            f.Close();
        });
        Add("저장 후 복사",336,FlowUI.Mint).Click+=(_,_)=>App.Safe(()=>{
            string dest=App.Opt.Next(".mp4");
            File.Copy(path,dest);
            try{Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection{dest});}
            catch{Delete(dest);throw;}
            f.Close();
        });
        f.ResumeLayout(true);f.ShowDialog();
    }
}
