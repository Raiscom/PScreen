using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace PScreen
{
    internal enum Tool { Arrow, Line, Box, Oval, Text, Number, Highlight, Pixelate, Cover, Color, Size, Undo, Redo, Menu, Copy, Save, Close }

    internal sealed class Mark
    {
        public Tool Tool;
        public Point A, B;
        public Color Ink;
        public float Size;
        public string Caption;
        public Bitmap Source;  // The frozen frame, needed by the pixelate tool.

        public void Draw(Graphics g)
        {
            using (var pen = new Pen(Ink, Size))
            using (var fill = new SolidBrush(Ink))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                Rectangle rect = Bounds(A, B);
                switch (Tool)
                {
                    case Tool.Arrow:
                        double dx = B.X - A.X, dy = B.Y - A.Y;
                        double length = Math.Sqrt(dx * dx + dy * dy);
                        if (length < 1) return;
                        g.DrawLine(pen, A, B);
                        float head = (float)Math.Min(length * .55, Size * 4.7);
                        float ux = (float)(dx / length), uy = (float)(dy / length);
                        PointF end = B;
                        g.DrawLines(pen, new[] {
                            new PointF(B.X-head*ux-head*.5f*uy, B.Y-head*uy+head*.5f*ux), end,
                            new PointF(B.X-head*ux+head*.5f*uy, B.Y-head*uy-head*.5f*ux) });
                        break;
                    case Tool.Line: g.DrawLine(pen, A, B); break;
                    case Tool.Box: if (rect.Width > 0 && rect.Height > 0) g.DrawRectangle(pen, rect); break;
                    case Tool.Oval: if (rect.Width > 0 && rect.Height > 0) g.DrawEllipse(pen, rect); break;
                    case Tool.Highlight:
                        using (var marker = new SolidBrush(Color.FromArgb(110, Ink)))
                            g.FillRectangle(marker, rect.X, rect.Y, rect.Width+1, rect.Height+1);
                        break;
                    case Tool.Pixelate: Pixelate(g, rect); break;
                    case Tool.Cover:
                        // Drag endpoints are pixel coordinates, including the last pixel of a crop.
                        g.FillRectangle(Brushes.Black, rect.X, rect.Y, rect.Width+1, rect.Height+1);
                        break;
                    case Tool.Text:
                        using (var font = TextFont(Size))
                            g.DrawString(Caption, font, fill, A, StringFormat.GenericTypographic);
                        break;
                    case Tool.Number:
                        float radius = Math.Max(12, Size * (Caption.Length > 2 ? 5 : 4));
                        g.FillEllipse(fill, A.X-radius, A.Y-radius, 2*radius, 2*radius);
                        using (var font = new Font("Segoe UI", radius*1.18f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var text = new SolidBrush(Ink.GetBrightness() > .68f ? Color.Black : Color.White))
                            g.DrawString(Caption, font, text, new RectangleF(A.X-radius, A.Y-radius, 2*radius, 2*radius), fmt);
                        break;
                }
            }
        }

        /// <summary>The font of a text mark; size is the mark size, the text is six times as tall.</summary>
        public static Font TextFont(float size) { return new Font("Segoe UI", 6 * size, FontStyle.Regular, GraphicsUnit.Pixel); }

        // The averaged cells of a pixelate mark: recomputed only when its area or size changes,
        // so repainting the editor does not scale the frame again for every mark.
        Bitmap cells;
        Rectangle cellsArea;
        int cellsSize;

        void Pixelate(Graphics g, Rectangle rect)
        {
            if (Source == null) return;
            var area = Rectangle.Intersect(new Rectangle(rect.X, rect.Y, rect.Width+1, rect.Height+1), new Rectangle(Point.Empty, Source.Size));
            if (area.Width < 1 || area.Height < 1) return;
            int cell = Math.Max(6, (int)Math.Round(Size * 3.4f));
            int w = Math.Max(1, (area.Width + cell/2) / cell), h = Math.Max(1, (area.Height + cell/2) / cell);
            if (cells == null || cellsArea != area || cellsSize != cell)
            {
                if (cells != null) cells.Dispose();
                cells = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                cellsArea = area; cellsSize = cell;
                using (var sg = Graphics.FromImage(cells))
                using (var wrap = new ImageAttributes())
                {
                    // Average each cell of the original frame, then enlarge it without smoothing.
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    sg.DrawImage(Source, new Rectangle(0, 0, w, h), area.X, area.Y, area.Width, area.Height, GraphicsUnit.Pixel, wrap);
                }
            }
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.DrawImage(cells, area, 0, 0, w, h, GraphicsUnit.Pixel);
            g.Restore(state);
        }

        public static Rectangle Bounds(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X,b.X), Math.Min(a.Y,b.Y), Math.Max(a.X,b.X), Math.Max(a.Y,b.Y));
        }
    }

    internal static class Output
    {
        public static Bitmap Render(Bitmap frame, Rectangle selection, IEnumerable<Mark> marks)
        {
            var result = new Bitmap(selection.Width, selection.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(result))
                {
                    g.DrawImageUnscaled(frame, -selection.X, -selection.Y);
                    g.TranslateTransform(-selection.X, -selection.Y);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    foreach (var mark in marks) mark.Draw(g);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        static void AddLosslessFormats(DataObject data, Bitmap result, MemoryStream png, int compression)
        {
            PngOutput.Write(result, png, compression);
            png.Position = 0;
            data.SetData("PNG", false, png);
            data.SetImage(result);
        }

        public static void Copy(Bitmap result, int pngCompression = 65, int? jpegCompression = null)
        {
            using (var png = new MemoryStream())
            using (var jpeg = new MemoryStream())
            {
                var data = new DataObject();
                if (jpegCompression.HasValue)
                {
                    WriteJpeg(result, jpeg, jpegCompression.Value);
                    jpeg.Position = 0;
                    data.SetData("JFIF", false, jpeg);
                    data.SetData("image/jpeg", false, jpeg);
                }
                AddLosslessFormats(data, result, png, pngCompression);
                Clipboard.SetDataObject(data, true, 6, 65);
            }
        }

        public static void Save(Bitmap result, string path, bool jpeg, int? compression = null)
        {
            AtomicFile.Write(path, delegate(Stream output)
            {
                if (jpeg) WriteJpeg(result, output, compression ?? 25);
                else PngOutput.Write(result, output, compression ?? 65);
            });
        }

        static void WriteJpeg(Bitmap result, Stream output, int compression)
        {
            var codec = Array.Find(ImageCodecInfo.GetImageEncoders(), item => item.FormatID == ImageFormat.Jpeg.Guid);
            using (var parameters = new EncoderParameters(1))
            {
                // 0% compression is JPEG quality 100, 100% is quality 5: quality 0 is unreadable.
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, 100L - Math.Max(0, Math.Min(100, compression)) * 95L / 100);
                result.Save(output, codec, parameters);
            }
        }
    }

    internal static class Ui
    {
        public static readonly Color Panel = Color.FromArgb(38,39,50), Accent = Color.FromArgb(215,198,255),
            DarkText = Color.FromArgb(41,32,55), LightText = Color.FromArgb(245,244,251);
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Max(1, Math.Min(radius*2, Math.Min(r.Width,r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.Left,r.Top,d,d,180,90); p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            p.CloseFigure();
            return p;
        }

        public static void Glyph(Graphics g, Tool tool, Rectangle box, Color color, Color ink, int level = 1)
        {
            var state = g.Save();
            g.TranslateTransform(box.Left,box.Top);
            g.ScaleTransform(box.Width/24f,box.Height/24f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(color,1.65f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (tool)
                {
                    case Tool.Arrow: g.DrawLine(p,4,20,19,5); g.DrawLines(p,new[] {new Point(8,5),new Point(19,5),new Point(19,16)}); break;
                    case Tool.Line: g.DrawLine(p,5,19,19,5); break;
                    case Tool.Box: g.DrawRectangle(p,3,5,18,14); break;
                    case Tool.Oval: g.DrawEllipse(p,3,5,18,14); break;
                    case Tool.Text: g.DrawLine(p,5,5,19,5); g.DrawLine(p,12,5,12,19); g.DrawLine(p,9,19,15,19); break;
                    case Tool.Number: g.DrawEllipse(p,3,3,18,18); g.DrawLines(p,new[]{new Point(10,10),new Point(13,8),new Point(13,16)}); break;
                    case Tool.Highlight:
                        g.DrawPolygon(p,new[]{new Point(5,14),new Point(14,5),new Point(19,10),new Point(10,19)});
                        g.DrawLine(p,4,20,7,17); g.DrawLine(p,13,20,20,20); break;
                    case Tool.Pixelate:
                        g.DrawRectangle(p,4,4,16,16);
                        using(var b=new SolidBrush(color))
                        {
                            g.FillRectangle(b,4,4,5.4f,5.4f); g.FillRectangle(b,14.6f,4,5.4f,5.4f); g.FillRectangle(b,9.3f,9.3f,5.4f,5.4f);
                            g.FillRectangle(b,4,14.6f,5.4f,5.4f); g.FillRectangle(b,14.6f,14.6f,5.4f,5.4f);
                        }
                        break;
                    case Tool.Cover:
                        g.DrawRectangle(p,3,6,18,12);
                        using(var b=new SolidBrush(color)) g.FillRectangle(b,6,10,12,4); break;
                    case Tool.Color:
                        using (var fill = new SolidBrush(ink)) g.FillEllipse(fill,4,4,16,16);
                        g.DrawEllipse(p,4,4,16,16); break;
                    case Tool.Size:
                        // A dot as large as the chosen mark size, with the smallest and largest steps as rings.
                        float d = 4 + level * 3.2f;
                        g.DrawEllipse(p, 2.5f, 2.5f, 19, 19);
                        using (var b = new SolidBrush(color)) g.FillEllipse(b, 12 - d/2, 12 - d/2, d, d);
                        break;
                    case Tool.Undo: g.DrawLines(p,new[]{new Point(9,5),new Point(4,10),new Point(9,15)}); g.DrawBezier(p,4,10,14,9,20,9,20,18); break;
                    case Tool.Redo: g.DrawLines(p,new[]{new Point(15,5),new Point(20,10),new Point(15,15)}); g.DrawBezier(p,20,10,10,9,4,9,4,18); break;
                    case Tool.Copy: g.DrawRectangle(p,8,8,12,13); g.DrawLines(p,new[]{new Point(5,16),new Point(3,16),new Point(3,3),new Point(15,3),new Point(15,5)}); break;
                    case Tool.Save: g.DrawPolygon(p,new[]{new Point(4,4),new Point(16,4),new Point(20,8),new Point(20,20),new Point(4,20)}); g.DrawLine(p,8,8,14,8); g.DrawRectangle(p,8,14,8,6); break;
                    case Tool.Close: g.DrawLine(p,6,6,18,18); g.DrawLine(p,18,6,6,18); break;
                    case Tool.Menu:
                        g.DrawLine(p,4,6,20,6); g.DrawLine(p,4,12,20,12); g.DrawLine(p,4,18,20,18); break;
                }
            }
            g.Restore(state);
        }
    }

    internal sealed class ToolButton : Button
    {
        internal readonly Tool Kind;
        internal bool Chosen;
        internal Color Ink;
        internal int Level;
        internal string Shortcut;
        bool hover;
        internal ToolButton(Tool kind, string name)
        {
            Kind=kind; AccessibleName=name; TabStop=true; Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; BackColor=Ui.Panel;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        internal static string Caption(Tool kind) { return kind==Tool.Copy ? L.T("Копировать") : L.T("Сохранить"); }
        protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover=false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics; g.Clear(Ui.Panel); g.SmoothingMode=SmoothingMode.AntiAlias;
            bool primary=Chosen || Kind==Tool.Copy;
            Color fg=primary ? Ui.DarkText : Ui.LightText;
            if (!Enabled) fg=Color.FromArgb(145,144,157);
            Rectangle inner=new Rectangle(1,1,Width-2,Height-2);
            using (var path=Ui.Round(inner,Height*.2f))
            {
                if (primary || hover)
                    using (var b=new SolidBrush(primary ? (hover ? Color.FromArgb(230,216,255) : Ui.Accent) : Color.FromArgb(62,62,77))) g.FillPath(b,path);
                if (primary) using (var border=new Pen(Color.FromArgb(228,215,251))) g.DrawPath(border,path);
                if (Focused && ShowFocusCues) using (var pen=new Pen(primary ? Ui.DarkText : Ui.Accent,2)) g.DrawPath(pen,path);
            }
            bool label = Kind==Tool.Copy || Kind==Tool.Save;
            int icon=(int)Math.Round(Height*(label ? .47 : .59));
            int iconX=label ? (int)(Height*.31) : (Width-icon)/2;
            Ui.Glyph(g,Kind,new Rectangle(iconX,(Height-icon)/2,icon,icon),fg,Ink,Level);
            if (!label) return;
            int x=iconX+icon+(int)(Height*.18);
            var tf=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
            using(var f=new Font("Segoe UI Semibold",Height*.385f,FontStyle.Regular,GraphicsUnit.Pixel))
            {
                string caption=Caption(Kind);
                TextRenderer.DrawText(g,caption,f,new Rectangle(x,0,Width-x,Height),fg,tf);
                if (Kind==Tool.Copy && !string.IsNullOrEmpty(Shortcut))
                {
                    x+=TextRenderer.MeasureText(g,caption,f,Size.Empty,TextFormatFlags.NoPadding).Width+(int)(Height*.2);
                    var tag=new Rectangle(x,(int)(Height*.21),Width-x-(int)(Height*.24),(int)(Height*.58));
                    if(tag.Width>6)
                    using(var small=new Font("Segoe UI",Height*.29f,FontStyle.Regular,GraphicsUnit.Pixel))
                    using(var pen=new Pen(Color.FromArgb(163,143,190)))
                    using(var path=Ui.Round(tag,3))
                    {
                        g.DrawPath(pen,path);
                        TextRenderer.DrawText(g,Shortcut,small,tag,Ui.DarkText,tf|TextFormatFlags.HorizontalCenter);
                    }
                }
            }
        }
    }

    internal sealed class ToolBar : Panel
    {
        public int SeparatorAt { get; set; }
        public ToolBar() { BackColor=Ui.Panel; DoubleBuffered=true; }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width<2 || Height<2) return;
            using(var p=Ui.Round(ClientRectangle,Math.Min(Width,Height)*.25f))
            { var old=Region; Region=new Region(p); if(old!=null) old.Dispose(); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=Ui.Round(new RectangleF(.7f,.7f,Width-1.6f,Height-1.6f),Math.Min(Width,Height)*.24f))
            using(var pen=new Pen(Color.FromArgb(92,91,106))) e.Graphics.DrawPath(pen,p);
            if(SeparatorAt>0)
                using(var pen=new Pen(Color.FromArgb(76,76,90)))
                {
                    if(Width>Height) e.Graphics.DrawLine(pen,SeparatorAt,Height/4,SeparatorAt,3*Height/4);
                    else e.Graphics.DrawLine(pen,Width/4,SeparatorAt,3*Width/4,SeparatorAt);
                }
        }
    }
}

