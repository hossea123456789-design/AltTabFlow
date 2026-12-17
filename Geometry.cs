using System;
using System.Drawing;
static class Geo {
    public static Rectangle Box(Point a, Point b) {
        return Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    }
    public static bool Test() {
        return Box(new Point(30,20),new Point(-10,3))==new Rectangle(-10,3,40,17);
    }
    static int Main(){return Test()?0:1;}
}
