using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
internal static class IconMaker {
    static byte[] Frame(int n) {
        using(var image=new Bitmap(n,n,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(image))
        using(var panel=new GraphicsPath())
        using(var fill=new LinearGradientBrush(new PointF(26,0),new PointF(66,101),Color.FromArgb(39,177,255),Color.FromArgb(0,79,219)))
        using(var pen=new Pen(Color.White,7.0f))
        using(var stream=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.ScaleTransform(n/100f,n/100f);
            panel.AddArc(2,2,44,44,180,90);panel.AddArc(54,2,44,44,270,90);
            panel.AddArc(54,54,44,44,0,90);panel.AddArc(2,54,44,44,90,90);panel.CloseFigure();
            g.FillPath(fill,panel);
            using(var glaze=new Pen(Color.FromArgb(86,255,255,255),1.25f))g.DrawPath(glaze,panel);
            pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
            g.DrawLine(pen,50,20,50,56);g.DrawLines(pen,new[]{new Point(34,42),new Point(50,58),new Point(66,42)});
            using(var tray=new GraphicsPath()){
                tray.AddLine(22,59,22,68);tray.AddArc(22,60,16,16,180,-90);
                tray.AddLine(30,76,70,76);tray.AddArc(62,60,16,16,90,-90);tray.AddLine(78,68,78,59);
                g.DrawPath(pen,tray);
            }
            image.Save(stream,ImageFormat.Png);return stream.ToArray();
        }
    }
    public static void Main(string[] a) {
        var sizes=new[]{16,20,24,32,40,48,64,128,256};
        var frames=new List<byte[]>();
        using(var f=File.Create(a[0]))
        using(var w=new BinaryWriter(f)) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int pos=6+16*sizes.Length;
            foreach(int n in sizes) {
                var b=Frame(n);frames.Add(b);
                w.Write((byte)(n%256));w.Write((byte)(n%256));w.Write((short)0);
                w.Write((short)1);w.Write((short)32);w.Write(b.Length);
                w.Write(pos);pos+=b.Length;
            }
            foreach(var b in frames)w.Write(b);
        }
    }
}
