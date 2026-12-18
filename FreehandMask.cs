using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// A single lasso selects the stroke and every pocket it encloses.  Parity
// and winding both lose pixels when a user doubles back over the same area.
sealed class FreehandMask {
    internal static readonly object TransparentCapture=new();
    readonly List<int>[] rows;
    readonly Rectangle bounds;
    readonly List<Gap> gaps=new();
    readonly List<int> parent=new(){0}; // 0 is the exterior
    readonly record struct Gap(int Left,int Right,int Y);
    public bool HasInterior {get;private set;}
    public FreehandMask(IReadOnlyList<Point> points,Rectangle box){
        bounds=box;
        rows=new List<int>[box.Height];
        if(points.Count<3||box.Width<2||box.Height<2)return;
        for(int i=1;i<points.Count;i++)Trace(points[i-1],points[i]);
        Trace(points[^1],points[0]);
        LabelGaps();
    }
    // Rasterize a connected barrier, including jumps between coalesced mouse
    // events. Canonical direction makes retraced edges use identical pixels.
    void Trace(Point a,Point b){
        if(a.Y>b.Y||a.Y==b.Y&&a.X>b.X)(a,b)=(b,a);
        int x=a.X,y=a.Y,dx=Math.Abs(b.X-x),dy=y-b.Y,sx=x<b.X?1:-1;
        int error=dx+dy;
        while(true){
            (rows[y-bounds.Top]??=new List<int>()).Add(x);
            if(x==b.X&&y==b.Y)return;
            int twice=2*error;
            if(twice>=dy){error+=dy;x+=sx;}
            if(twice<=dx){error+=dx;y++;}
        }
    }
    int Root(int n){
        while(parent[n]!=n){parent[n]=parent[parent[n]];n=parent[n];}
        return n;
    }
    void Join(int a,int b){
        int ra=Root(a),rb=Root(b);
        if(ra!=rb)parent[Math.Max(ra,rb)]=Math.Min(ra,rb);
    }
    // Connect spans of empty space vertically. Storage scales with the
    // outline and its scanline crossings, not the area of the whole screen.
    void LabelGaps(){
        int prev=0;
        for(int y=bounds.Top;y<bounds.Bottom;y++){
            int start=gaps.Count,left=bounds.Left;
            var row=rows[y-bounds.Top];
            row.Sort();
            foreach(int x in row){
                if(x<left)continue;
                if(x>left)gaps.Add(new(left,x,y));
                left=x+1;
            }
            if(left<bounds.Right)gaps.Add(new(left,bounds.Right,y));
            int j=prev;
            for(int i=start;i<gaps.Count;i++){
                var gap=gaps[i];
                bool outside=gap.Left==bounds.Left||gap.Right==bounds.Right||y==bounds.Top||y==bounds.Bottom-1;
                parent.Add(outside?0:i+1);
                while(j<start&&gaps[j].Right<=gap.Left)j++;
                for(int k=j;k<start&&gaps[k].Left<gap.Right;k++)Join(i+1,k+1);
            }
            prev=start;
        }
        for(int i=1;i<parent.Count;i++)if(Root(i)!=0){HasInterior=true;break;}
    }
    public GraphicsPath Shape(){
        var path=new GraphicsPath(FillMode.Winding);
        if(!HasInterior)return path;
        var bands=new List<Rectangle>();
        void Span(int x,int y,int end){
            if(end<=x)return;
            if(bands.Count!=0){
                var last=bands[^1];
                if(last.Left==x&&last.Right==end&&last.Bottom==y){
                    last.Height++;bands[^1]=last;return;
                }
            }
            bands.Add(new Rectangle(x,y,end-x,1));
        }
        int i=0;
        for(int y=bounds.Top;y<bounds.Bottom;y++){
            int x=bounds.Left;
            while(i<gaps.Count&&gaps[i].Y==y){
                var gap=gaps[i++];
                if(Root(i)!=0)continue;
                Span(x,y,gap.Left);x=gap.Right;
            }
            Span(x,y,bounds.Right);
        }
        path.AddRectangles(bands.ToArray());
        return path;
    }
    public Bitmap Extract(Bitmap source){
        if(!HasInterior)return null;
        using var shape=Shape();
        using var shift=new Matrix();
        shift.Translate(-bounds.Left,-bounds.Top);shape.Transform(shift);
        var result=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppArgb){Tag=TransparentCapture};
        try{
            using var g=Graphics.FromImage(result);
            g.Clear(Color.Transparent);
            g.SetClip(shape);
            g.DrawImage(source,new Rectangle(Point.Empty,result.Size),bounds,GraphicsUnit.Pixel);
            return result;
        }catch{result.Dispose();throw;}
    }
}
