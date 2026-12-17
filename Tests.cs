class Tests {
    public static int Run(){
        try{
            if(!Geo.Test())throw new Exception("Geometry");
            using var b=new Bitmap(200,100);
            using(var g=Graphics.FromImage(b))g.Clear(Color.Blue);
            if(Recorder.Pixels(b,System.Drawing.Imaging.PixelFormat.Format32bppArgb)[0]!=255)throw new Exception("BGRA");
            using var picker=new Selector(false);
            picker.Video();
            using var editor=new Editor((Bitmap)b.Clone());
            return 0;
        } catch(Exception ex){File.WriteAllText("error.log",ex.ToString());return 1;}
    }
}
