using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PScreen
{
    internal sealed class CaptureWindow : Form
    {
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        static readonly Dictionary<Keys,Tool> ToolKeys = new Dictionary<Keys,Tool> {
            {Keys.A,Tool.Arrow}, {Keys.L,Tool.Line}, {Keys.R,Tool.Box}, {Keys.O,Tool.Oval}, {Keys.T,Tool.Text},
            {Keys.N,Tool.Number}, {Keys.H,Tool.Highlight}, {Keys.P,Tool.Pixelate}, {Keys.B,Tool.Cover} };
        readonly Bitmap frame;
        readonly Rectangle displayBounds;
        Preferences prefs;
        internal Action<CaptureWindow> EditSettings { get; set; }
        internal Action<string> Saved { get; set; }
        readonly Action<CaptureWindow> chooseMonitor;
        readonly Action finish;
        readonly List<Mark> marks = new List<Mark>(), undone = new List<Mark>();
        readonly ToolBar tools = new ToolBar(), actions = new ToolBar();
        readonly TrayMenu startMenu = new TrayMenu();
        readonly ToolTip tips = new ToolTip { InitialDelay=350, ReshowDelay=100 };
        readonly Dictionary<Tool,ToolButton> buttons = new Dictionary<Tool,ToolButton>();
        Rectangle selection, startRect;
        Point anchor, textClick;
        Tool tool = Tool.Arrow;
        Color ink, markerInk;
        int sizeLevel;
        // Mark size steps: line width in pixels at 100 % scale. Text is six times as tall.
        static readonly float[] SizeSteps = { 2f, 3f, 4.5f, 6f, 8f };
        internal Action MarkStyleChanged { get; set; }
        readonly Bitmap shaded;   // The frozen frame under the dark veil, shown outside the selection.
        Rectangle painted;        // The frame, handles and size badge as the last paint showed them.
        Font badgeFont;
        Mark drawing;
        TextBox input;
        int edges;
        bool selecting, moving, picked, sized, inDialog;
        float scale=1;
        const int LeftEdge=1, RightEdge=2, TopEdge=4, BottomEdge=8;

        internal CaptureWindow(Rectangle bounds, Bitmap image, Preferences options, Action<CaptureWindow> choose, Action complete)
        {
            frame=image; displayBounds=bounds; prefs=options; chooseMonitor=choose; finish=complete;
            ink=Preferences.ParseColor(prefs.MarkColor,Preferences.DefaultMark);
            markerInk=Preferences.ParseColor(prefs.MarkerColor,Preferences.DefaultMarker);
            sizeLevel=Math.Max(0,Math.Min(SizeSteps.Length-1,prefs.MarkSize));
            // Dim the frame once. Repainting then only copies pixels instead of blending the whole screen.
            shaded=new Bitmap(frame.Width,frame.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(shaded))
            using(var veil=new SolidBrush(Color.FromArgb(116,17,20,34)))
            {
                var all=new Rectangle(Point.Empty,frame.Size);
                g.DrawImage(frame,all,all,GraphicsUnit.Pixel);
                g.FillRectangle(veil,all);
            }
            AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual; Bounds=bounds; ShowInTaskbar=false; TopMost=true;
            DoubleBuffered=true; KeyPreview=true; Cursor=Cursors.Cross; Text=L.T("PScreen — Захват области");
            tools.Visible=actions.Visible=false; Controls.Add(tools); Controls.Add(actions);
            Add(tools,Tool.Arrow,"Стрелка"); Add(tools,Tool.Line,"Линия"); Add(tools,Tool.Box,"Прямоугольник");
            Add(tools,Tool.Oval,"Овал"); Add(tools,Tool.Text,"Текст"); Add(tools,Tool.Number,"Нумерованная метка");
            Add(tools,Tool.Highlight,"Маркер"); Add(tools,Tool.Pixelate,"Пикселизация");
            Add(tools,Tool.Cover,"Скрыть область сплошной заливкой");
            Add(tools,Tool.Color,"Цвет пометок"); Add(tools,Tool.Size,"Размер пометок и текста"); Add(tools,Tool.Undo,"Отменить пометку");
            Add(tools,Tool.Redo,"Вернуть пометку");
            Add(actions,Tool.Menu,"Меню PScreen"); Add(actions,Tool.Copy,"Копировать"); Add(actions,Tool.Save,"Сохранить");
            Add(actions,Tool.Close,"Закрыть снимок");
            startMenu.AccessibleName=L.T("Меню PScreen");
            startMenu.AddCommand(MenuCommand.Settings,L.T("Настройки…"),delegate { OpenPanelPage(MenuCommand.Settings); });
            startMenu.AddInformation(OpenPanelPage);
            ShowShortcuts();
            UpdateButtons();
        }

        void Add(Control parent, Tool kind, string label)
        {
            var b=new ToolButton(kind,L.T(label));
            b.Click+=delegate { RunTool(kind); };
            parent.Controls.Add(b); buttons.Add(kind,b);
        }

        void ShowShortcuts()
        {
            foreach(var pair in ToolKeys) Tip(pair.Value,pair.Key.ToString());
            Tip(Tool.Undo,"Ctrl+Z"); Tip(Tool.Redo,"Ctrl+Y"); Tip(Tool.Close,"Esc");
            Tip(Tool.Copy,Preferences.KeyName(prefs.Copy)); Tip(Tool.Save,Preferences.KeyName(prefs.Save));
            Tip(Tool.Color,null); Tip(Tool.Menu,null); Tip(Tool.Size,L.T("[ и ], колесо мыши"));
            buttons[Tool.Copy].Shortcut=Preferences.KeyName(prefs.Copy);
        }

        void Tip(Tool kind,string key)
        {
            var b=buttons[kind];
            tips.SetToolTip(b,key==null ? b.AccessibleName : b.AccessibleName+" ("+key+")");
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds=displayBounds;
            try { scale=Math.Max(1f,GetDpiForWindow(Handle)/96f); }
            catch(EntryPointNotFoundException) { using(var g=CreateGraphics()) scale=Math.Max(1f,g.DpiX/96f); }
            // Keep every button on-screen even on compact displays at a large UI scale.
            scale=Math.Min(scale, Math.Min(ClientSize.Height/510f,ClientSize.Width/510f));
            scale=Math.Max(.6f,scale);
            if(badgeFont!=null) { badgeFont.Dispose(); badgeFont=null; }
            SizeBars(); sized=true;
        }

        int Px(float units) { return (int)Math.Round(units*scale); }

        void SizeBars()
        {
            int pad=Px(5), gap=Px(2), h=Px(34);
            int y=pad;
            foreach(Tool kind in new[]{Tool.Arrow,Tool.Line,Tool.Box,Tool.Oval,Tool.Text,Tool.Number,Tool.Highlight,Tool.Pixelate,Tool.Cover,Tool.Color,Tool.Size,Tool.Undo,Tool.Redo})
            {
                if(kind==Tool.Color) { tools.SeparatorAt=y+Px(1); y+=Px(5); }
                buttons[kind].SetBounds(pad,y,h,h);
                y+=h+gap;
            }
            tools.Size=new Size(2*pad+h,y-gap+pad);
            int keyWidth;
            using(var f=new Font("Segoe UI",h*.29f,FontStyle.Regular,GraphicsUnit.Pixel))
                keyWidth=TextRenderer.MeasureText(buttons[Tool.Copy].Shortcut,f).Width;
            int x=pad;
            foreach(Tool kind in new[]{Tool.Menu,Tool.Copy,Tool.Save,Tool.Close})
            {
                int w=h;
                if(kind==Tool.Copy || kind==Tool.Save)
                {
                    int caption;
                    using(var f=new Font("Segoe UI Semibold",h*.385f,FontStyle.Regular,GraphicsUnit.Pixel))
                        caption=TextRenderer.MeasureText(ToolButton.Caption(kind),f,Size.Empty,TextFormatFlags.NoPadding).Width;
                    // Same proportions as ToolButton.OnPaint: icon, caption and, for Copy, the shortcut tag.
                    w=(int)(h*.96)+caption+(kind==Tool.Copy ? (int)(h*.2)+keyWidth+Px(3)+(int)(h*.24) : (int)(h*.45));
                }
                if(kind==Tool.Close) { actions.SeparatorAt=x; x+=Px(3); }
                buttons[kind].SetBounds(x,pad,w,h); x+=w+gap;
            }
            actions.Size=new Size(x-gap+pad,h+2*pad);
        }

        static int Clamp(int value,int min,int max) { return Math.Min(Math.Max(value,min),Math.Max(min,max)); }
        Rectangle Fit(Point p,Size s)
        {
            return new Rectangle(Clamp(p.X,0,ClientSize.Width-s.Width),Clamp(p.Y,0,ClientSize.Height-s.Height),s.Width,s.Height);
        }
        static long Area(Rectangle r) { return (long)r.Width*r.Height; }
        Rectangle Place(Size size, Point[] locations, Rectangle avoid)
        {
            Rectangle best=Rectangle.Empty;
            long score=long.MaxValue;
            foreach(var location in locations)
            {
                Rectangle test=Fit(location,size);
                long cost=Area(Rectangle.Intersect(test,selection))+1000000L*Area(Rectangle.Intersect(test,avoid));
                if(cost<score) { score=cost; best=test; }
            }
            return best;
        }

        bool Busy { get { return selecting || moving || edges!=0 || drawing!=null; } }

        // The bars' shadows are painted by this window, so the areas around them need repainting.
        void InvalidateBars()
        {
            foreach(Control bar in new Control[]{tools,actions})
                if(bar.Visible) { var r=bar.Bounds; r.Inflate(Px(8),Px(10)); Invalidate(r); }
        }

        void PlaceBars()
        {
            InvalidateBars();
            if(!sized || selection.IsEmpty || Busy) { tools.Hide(); actions.Hide(); return; }
            int gap=Px(8);
            int x=selection.Right-actions.Width, y=selection.Bottom-tools.Height;
            var a=Place(actions.Size,new[]{new Point(x,selection.Bottom+gap),new Point(x,selection.Top-actions.Height-gap),
                new Point(x,selection.Bottom-actions.Height-gap)},Rectangle.Empty);
            var t=Place(tools.Size,new[]{new Point(selection.Right+gap,y),new Point(selection.Left-tools.Width-gap,y),
                new Point(selection.Right-tools.Width-gap,y),new Point(selection.Left+gap,selection.Top+gap),
                new Point(selection.Right-tools.Width-gap,selection.Top+gap),new Point(0,0),new Point(ClientSize.Width-tools.Width,0)},a);
            actions.Location=a.Location; tools.Location=t.Location;
            tools.Show(); actions.Show();
            InvalidateBars();
        }

        void UpdateButtons()
        {
            foreach(var pair in buttons)
            {
                pair.Value.Chosen=pair.Key==tool; pair.Value.Ink=CurrentInk; pair.Value.Level=sizeLevel; pair.Value.Invalidate();
            }
            buttons[Tool.Undo].Enabled=marks.Count>0;
            buttons[Tool.Redo].Enabled=undone.Count>0;
            buttons[Tool.Color].Enabled=tool!=Tool.Cover && tool!=Tool.Pixelate;
            buttons[Tool.Size].Enabled=tool!=Tool.Cover && tool!=Tool.Highlight;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            // Only the invalidated part is redrawn: the dimmed frame, then the bright selection over it.
            Rectangle clip=Rectangle.Intersect(e.ClipRectangle,new Rectangle(Point.Empty,frame.Size));
            var plain=g.Save();
            g.CompositingMode=CompositingMode.SourceCopy;
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            if(clip.Width>0 && clip.Height>0) g.DrawImage(shaded,clip,clip,GraphicsUnit.Pixel);
            Rectangle lit=Rectangle.Intersect(clip,selection);
            if(lit.Width>0 && lit.Height>0) g.DrawImage(frame,lit,lit,GraphicsUnit.Pixel);
            g.Restore(plain);
            painted=Visual();
            if(selection.Width<1 || selection.Height<1) return;
            var state=g.Save();
            g.SetClip(selection,CombineMode.Intersect); g.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var m in marks) m.Draw(g);
            if(drawing!=null) drawing.Draw(g);
            if(input!=null) DrawPendingText(g);
            g.Restore(state);
            DrawFrame(g);
            if(tools.Visible) DrawShadow(g,tools.Bounds);
            if(actions.Visible) DrawShadow(g,actions.Bounds);
        }

        void DrawShadow(Graphics g,Rectangle bounds)
        {
            var shadow=bounds; shadow.Offset(0,Px(2));
            for(int i=4;i>=1;i--)
            {
                var layer=shadow; layer.Inflate(Px(i),Px(i));
                using(var path=Ui.Round(layer,Px(11+i)))
                using(var tint=new SolidBrush(Color.FromArgb(5+(4-i)*4,19,17,28)))
                    g.FillPath(tint,path);
            }
        }

        void DrawFrame(Graphics g)
        {
            var line=new Rectangle(selection.X,selection.Y,selection.Width-1,selection.Height-1);
            using(var dark=new Pen(Color.FromArgb(105,85,130)))
            using(var light=new Pen(Color.FromArgb(238,232,255)) { DashStyle=DashStyle.Dash })
            {
                g.DrawRectangle(dark,line); g.DrawRectangle(light,line);
                if(!selecting && !moving)
                {
                    int[] xs={line.Left,line.Left+line.Width/2,line.Right};
                    int[] ys={line.Top,line.Top+line.Height/2,line.Bottom};
                    int n=Math.Max(4,Px(5));
                    for(int i=0;i<3;i++) for(int j=0;j<3;j++)
                    {
                        if(i==1 && j==1) continue;
                        var r=new Rectangle(xs[i]-n/2,ys[j]-n/2,n,n);
                        g.FillRectangle(Brushes.White,r); g.DrawRectangle(dark,r);
                    }
                }
            }
            var badge=BadgeBounds();
            using(var path=Ui.Round(badge,Px(5))) using(var fill=new SolidBrush(Ui.Panel)) g.FillPath(fill,path);
            TextRenderer.DrawText(g,BadgeText(),BadgeFont(),badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }

        string BadgeText() { return selection.Width+" × "+selection.Height+" px"; }
        Font BadgeFont()
        {
            if(badgeFont==null) badgeFont=new Font("Segoe UI",Px(12),FontStyle.Regular,GraphicsUnit.Pixel);
            return badgeFont;
        }
        Rectangle BadgeBounds()
        {
            Size s=TextRenderer.MeasureText(BadgeText(),BadgeFont());
            return Fit(new Point(selection.Left,selection.Top>=s.Height+Px(12) ? selection.Top-s.Height-Px(10) : selection.Top+Px(5)),
                new Size(s.Width+Px(10),s.Height+Px(5)));
        }

        // The part of the window the selection decorates: the frame with its handles and the size badge.
        Rectangle Visual()
        {
            if(selection.Width<1 || selection.Height<1) return Rectangle.Empty;
            var r=selection; r.Inflate(Px(8),Px(8));
            return Rectangle.Union(r,BadgeBounds());
        }

        // Repaint what the last paint showed and what the selection covers now, not the whole screen.
        void InvalidateFrame()
        {
            Rectangle now=Visual();
            if(painted.IsEmpty) { if(!now.IsEmpty) Invalidate(now); }
            else Invalidate(now.IsEmpty ? painted : Rectangle.Union(painted,now));
        }

        int HitEdges(Point p)
        {
            if(selection.Width<=0 || selection.Height<=0) return 0;
            int n=Px(4); var area=selection; area.Inflate(n,n); if(!area.Contains(p)) return 0;
            int hit=0;
            if(Math.Abs(p.X-selection.Left)<=n) hit|=LeftEdge;
            else if(Math.Abs(p.X-selection.Right)<=n) hit|=RightEdge;
            if(Math.Abs(p.Y-selection.Top)<=n) hit|=TopEdge;
            else if(Math.Abs(p.Y-selection.Bottom)<=n) hit|=BottomEdge;
            return hit;
        }

        Point Pixel(Point p)
        { return new Point(Clamp(p.X,selection.Left,selection.Right-1),Clamp(p.Y,selection.Top,selection.Bottom-1)); }
        Point Boundary(Point p)
        {
            return new Point(p.X>=ClientSize.Width-1 ? ClientSize.Width : Clamp(p.X,0,ClientSize.Width),
                p.Y>=ClientSize.Height-1 ? ClientSize.Height : Clamp(p.Y,0,ClientSize.Height));
        }

        static bool Held(Keys modifier) { return (Control.ModifierKeys & modifier)!=0; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left || inDialog) return;
            if(input!=null) { CommitText(true); Focus(); return; }
            Focus();
            if(!picked) { chooseMonitor(this); picked=true; }
            // A double click before a real frame exists takes the whole monitor. The first click
            // of the pair leaves at most a frame within the system double-click tolerance.
            Size jitter=SystemInformation.DoubleClickSize;
            if(e.Clicks==2 && marks.Count==0 && selection.Width<=jitter.Width && selection.Height<=jitter.Height)
            { SelectWholeScreen(); return; }
            anchor=e.Location; startRect=selection; edges=HitEdges(anchor);
            if(edges!=0) { Capture=true; PlaceBars(); return; }
            bool inside=selection.Width>0 && selection.Height>0 && selection.Contains(anchor);
            if(inside && Held(Keys.Control)) { moving=true; Capture=true; PlaceBars(); Invalidate(); return; }
            if(!inside)
            {
                // Starting over outside the selection is safe until annotations have been added.
                if(marks.Count!=0) return;
                selection=Rectangle.Empty; selecting=true; Capture=true; PlaceBars(); Invalidate(); return;
            }
            if(tool==Tool.Text) { BeginText(anchor); return; }
            if(tool==Tool.Number)
            {
                int next=1;
                foreach(var mark in marks) if(mark.Tool==Tool.Number) next++;
                var markNumber=NewMark(anchor); markNumber.Caption=next.ToString(); AddMark(markNumber);
                UpdateButtons(); Invalidate(); return;
            }
            drawing=NewMark(anchor); Capture=true; Invalidate();
        }

        Color CurrentInk { get { return tool==Tool.Cover ? Color.Black : tool==Tool.Highlight ? markerInk : ink; } }
        float MarkSize { get { return SizeSteps[sizeLevel]*scale; } }
        Mark NewMark(Point p) { return new Mark { Tool=tool,A=p,B=p,Ink=CurrentInk,Size=MarkSize,Source=frame }; }
        void AddMark(Mark mark) { marks.Add(mark); undone.Clear(); }

        void Drag(Point location)
        {
            Point p=Boundary(location);
            if(selecting) selection=Mark.Bounds(anchor,p);
            else if(moving)
            {
                selection=new Rectangle(Clamp(startRect.X+location.X-anchor.X,0,ClientSize.Width-startRect.Width),
                    Clamp(startRect.Y+location.Y-anchor.Y,0,ClientSize.Height-startRect.Height),startRect.Width,startRect.Height);
            }
            else if(edges!=0)
            {
                int l=startRect.Left,r=startRect.Right,t=startRect.Top,b=startRect.Bottom;
                if((edges&LeftEdge)!=0) l=Clamp(p.X,0,r-1);
                if((edges&RightEdge)!=0) r=Clamp(p.X,l+1,ClientSize.Width);
                if((edges&TopEdge)!=0) t=Clamp(p.Y,0,b-1);
                if((edges&BottomEdge)!=0) b=Clamp(p.Y,t+1,ClientSize.Height);
                selection=Rectangle.FromLTRB(l,t,r,b);
            }
            else if(drawing!=null)
            {
                drawing.B=Pixel(location);
                if(Held(Keys.Shift)) drawing.B=Pixel(Constrain(drawing.Tool,drawing.A,drawing.B));
            }
        }

        // Shift: lines snap to multiples of 45°, shapes become squares and circles.
        Point Constrain(Tool kind,Point a,Point b)
        {
            int dx=b.X-a.X, dy=b.Y-a.Y;
            if(kind==Tool.Arrow || kind==Tool.Line)
            {
                double length=Math.Sqrt((double)dx*dx+(double)dy*dy);
                if(length<1) return b;
                double step=Math.PI/4, angle=Math.Round(Math.Atan2(dy,dx)/step)*step;
                double ux=Math.Round(Math.Cos(angle),9), uy=Math.Round(Math.Sin(angle),9);
                length=Math.Min(length,Room(a.X,ux,selection.Left,selection.Right-1));
                length=Math.Min(length,Room(a.Y,uy,selection.Top,selection.Bottom-1));
                return new Point(a.X+(int)Math.Round(ux*length),a.Y+(int)Math.Round(uy*length));
            }
            int sx=dx<0 ? -1 : 1, sy=dy<0 ? -1 : 1;
            int side=Math.Max(Math.Abs(dx),Math.Abs(dy));
            side=Math.Min(side,sx>0 ? selection.Right-1-a.X : a.X-selection.Left);
            side=Math.Min(side,sy>0 ? selection.Bottom-1-a.Y : a.Y-selection.Top);
            return new Point(a.X+sx*side,a.Y+sy*side);
        }

        static double Room(int from,double direction,int min,int max)
        {
            if(direction>0) return (max-from)/direction;
            if(direction<0) return (min-from)/direction;
            return double.MaxValue;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(Busy) { Drag(e.Location); InvalidateFrame(); return; }
            UpdateCursor(e.Location);
        }

        void UpdateCursor(Point p)
        {
            int hit=HitEdges(p);
            if(hit==LeftEdge || hit==RightEdge) Cursor=Cursors.SizeWE;
            else if(hit==TopEdge || hit==BottomEdge) Cursor=Cursors.SizeNS;
            else if(hit!=0) Cursor=(hit==(LeftEdge|TopEdge) || hit==(RightEdge|BottomEdge)) ? Cursors.SizeNWSE : Cursors.SizeNESW;
            else if(selection.Contains(p) && Held(Keys.Control)) Cursor=Cursors.SizeAll;
            else Cursor=tool==Tool.Text && selection.Contains(p) ? Cursors.IBeam : Cursors.Cross;
        }

        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); ModifierChanged(e.KeyCode); }
        protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); ModifierChanged(e.KeyCode); }
        void ModifierChanged(Keys code)
        {
            if(code!=Keys.ControlKey && code!=Keys.ShiftKey) return;
            Point p=PointToClient(Cursor.Position);
            if(drawing!=null) { Drag(p); InvalidateFrame(); }
            else if(!Busy) UpdateCursor(p);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button!=MouseButtons.Left || !Busy) return;
            Drag(e.Location);
            if(drawing!=null && drawing.A!=drawing.B) AddMark(drawing);
            drawing=null; selecting=moving=false; edges=0; Capture=false;
            if(selection.Width<1 || selection.Height<1) selection=Rectangle.Empty;
            UpdateButtons(); PlaceBars(); Invalidate();
        }

        // The select-all key (Ctrl+A by default) and a double click select this monitor completely. Existing marks stay where they are.
        void SelectWholeScreen()
        {
            if(!picked) { chooseMonitor(this); picked=true; }
            selection=new Rectangle(Point.Empty,ClientSize);
            UpdateButtons(); PlaceBars(); Invalidate();
        }

        // Arrow keys move the frame, Ctrl+arrows resize it. Shift makes the step 10 pixels.
        void Nudge(Keys key)
        {
            Keys code=key&Keys.KeyCode;
            int step=(key&Keys.Shift)!=0 ? 10 : 1;
            int dx=code==Keys.Left ? -step : code==Keys.Right ? step : 0;
            int dy=code==Keys.Up ? -step : code==Keys.Down ? step : 0;
            var r=selection;
            if((key&Keys.Control)!=0)
            {
                r.Width=Clamp(r.Width+dx,1,ClientSize.Width-r.X);
                r.Height=Clamp(r.Height+dy,1,ClientSize.Height-r.Y);
            }
            else
            {
                r.X=Clamp(r.X+dx,0,ClientSize.Width-r.Width);
                r.Y=Clamp(r.Y+dy,0,ClientSize.Height-r.Height);
            }
            selection=r; PlaceBars(); Invalidate();
        }

        void BeginText(Point p)
        {
            // The text box only receives the typing and stays out of sight. The text itself is drawn
            // in place with the same font, colour and size it will have in the screenshot.
            textClick=p;
            input=new TextBox { BorderStyle=BorderStyle.None, AccessibleName=L.T("Текст пометки"),
                Location=new Point(-4000,-4000), Size=new Size(400,40) };
            input.TextChanged+=delegate { InvalidateFrame(); };
            input.KeyUp+=delegate { InvalidateFrame(); };
            input.MouseWheel+=delegate(object sender,MouseEventArgs e) { if(e.Delta!=0) SetSize(sizeLevel+(e.Delta>0 ? 1 : -1)); };
            Controls.Add(input); input.Focus();
            InvalidateFrame();
        }

        // The click marks the middle of the first line; the text never leaves the selection vertically.
        Point TextAnchor()
        {
            int height;
            using(var font=Mark.TextFont(MarkSize)) height=font.Height;
            return new Point(Clamp(textClick.X,selection.Left,selection.Right-1),
                Clamp(textClick.Y-height/2,selection.Top,selection.Bottom-height));
        }

        void DrawPendingText(Graphics g)
        {
            Point a=TextAnchor();
            string text=input.Text;
            new Mark{Tool=Tool.Text,A=a,B=a,Caption=text,Size=MarkSize,Ink=ink}.Draw(g);
            using(var font=Mark.TextFont(MarkSize))
            using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone())
            {
                fmt.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces;
                float height=font.GetHeight(g);
                int caretAt=Math.Max(0,Math.Min(text.Length,input.SelectionStart));
                float caretX=a.X+(caretAt==0 ? 0 : g.MeasureString(text.Substring(0,caretAt),font,PointF.Empty,fmt).Width);
                float width=Math.Max(height*.6f,text.Length==0 ? 0 : g.MeasureString(text,font,PointF.Empty,fmt).Width);
                var box=new RectangleF(a.X-Px(5),a.Y-Px(3),width+Px(10),height+Px(6));
                using(var dark=new Pen(Color.FromArgb(150,20,18,30)))
                using(var light=new Pen(Color.FromArgb(235,255,255,255)) { DashStyle=DashStyle.Dash })
                {
                    g.DrawRectangle(dark,box.X,box.Y,box.Width,box.Height);
                    g.DrawRectangle(light,box.X,box.Y,box.Width,box.Height);
                }
                using(var caret=new Pen(ink,Math.Max(1.5f,MarkSize*.45f)))
                    g.DrawLine(caret,caretX+1,a.Y+height*.08f,caretX+1,a.Y+height*.95f);
            }
        }

        void CommitText(bool keep)
        {
            if(input==null) return;
            string value=input.Text; Point a=TextAnchor(); var box=input; input=null;
            Controls.Remove(box); box.Dispose();
            if(keep && !string.IsNullOrWhiteSpace(value))
                AddMark(new Mark{Tool=Tool.Text,A=a,B=a,Caption=value,Size=MarkSize,Ink=ink});
            UpdateButtons(); Invalidate();
        }

        void SetSize(int level)
        {
            level=Math.Max(0,Math.Min(SizeSteps.Length-1,level));
            if(level==sizeLevel) return;
            sizeLevel=level;
            if(drawing!=null) drawing.Size=MarkSize;
            RememberStyle(); UpdateButtons(); Invalidate();
        }

        // Colours and size carry over to the next screenshot.
        void RememberStyle()
        {
            prefs.MarkColor=Preferences.ColorText(ink); prefs.MarkerColor=Preferences.ColorText(markerInk);
            prefs.MarkSize=sizeLevel;
            if(MarkStyleChanged!=null) MarkStyleChanged();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if(!inDialog && e.Delta!=0) SetSize(sizeLevel+(e.Delta>0 ? 1 : -1));
        }

        void RunTool(Tool kind)
        {
            if(inDialog || Busy) return;
            if(kind==Tool.Menu)
            {
                var button=buttons[Tool.Menu];
                startMenu.Show(button,new Point(0,button.Height));
                return;
            }
            // Colour and size also apply to the text being typed, so they keep it open.
            bool style=kind==Tool.Color || kind==Tool.Size;
            if(!style) CommitText(kind!=Tool.Close);
            if(kind==Tool.Close) { finish(); return; }
            if(selection.Width<1 || selection.Height<1) return;
            if(kind==Tool.Copy || kind==Tool.Save) { Export(kind==Tool.Save); return; }
            if(kind==Tool.Undo)
            {
                if(marks.Count>0) { undone.Add(marks[marks.Count-1]); marks.RemoveAt(marks.Count-1); }
            }
            else if(kind==Tool.Redo)
            {
                if(undone.Count>0) { marks.Add(undone[undone.Count-1]); undone.RemoveAt(undone.Count-1); }
            }
            else if(kind==Tool.Color)
            {
                inDialog=true;
                try
                {
                    using(var picker=new ColorDialog{Color=CurrentInk,FullOpen=true})
                    {
                        if(prefs.CustomColors!=null) picker.CustomColors=prefs.CustomColors;
                        if(picker.ShowDialog(this)==DialogResult.OK)
                        {
                            if(tool==Tool.Highlight) markerInk=picker.Color; else ink=picker.Color;
                            prefs.CustomColors=picker.CustomColors;
                            RememberStyle();
                        }
                    }
                }
                finally { inDialog=false; if(input!=null) input.Focus(); }
            }
            else if(kind==Tool.Size)
            {
                SetSize((sizeLevel+1)%SizeSteps.Length);
                if(input!=null) input.Focus();
            }
            else tool=kind;
            UpdateButtons(); Invalidate();
        }

        internal void UpdatePreferences(Preferences next)
        {
            prefs=next;
            ShowShortcuts();
            if(sized) { SizeBars(); PlaceBars(); Invalidate(); }
        }

        internal void OpenPanelPage(MenuCommand page)
        {
            if(inDialog || IsDisposed) return;
            if(startMenu.Visible) startMenu.Close();
            inDialog=true;
            try
            {
                if(page==MenuCommand.Settings)
                {
                    if(EditSettings!=null) EditSettings(this);
                    return;
                }
                using(var window=new SettingsWindow(prefs,null))
                {
                    window.ShowInTaskbar=false;
                    window.TopMost=TopMost;
                    window.Navigate(page);
                    window.ShowDialog(this);
                }
            }
            finally
            {
                inDialog=false;
                if(!IsDisposed) { Activate(); if(input!=null) input.Focus(); }
            }
        }

        string QuickSavePath(bool jpeg)
        {
            string folder=Path.GetFullPath(Environment.ExpandEnvironmentVariables(prefs.SaveFolder));
            Directory.CreateDirectory(folder);
            string stem=L.T("Снимок")+" "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"), ext=jpeg ? ".jpg" : ".png";
            string path=Path.Combine(folder,stem+ext);
            for(int n=2;File.Exists(path);n++) path=Path.Combine(folder,stem+" ("+n+")"+ext);
            return path;
        }

        void Export(bool save)
        {
            bool done=false; string quickSaved=null; inDialog=true;
            try
            {
                using(var result=Output.Render(frame,selection,marks))
                {
                    bool jpeg=prefs.Format=="JPEG";
                    int compression=jpeg ? prefs.JpegCompression : prefs.PngCompression;
                    if(!save)
                    {
                        Output.Copy(result,prefs.PngCompression,jpeg ? (int?)prefs.JpegCompression : null);
                        done=true;
                    }
                    else
                    {
                        if(prefs.QuickSave)
                        {
                            try
                            {
                                string path=QuickSavePath(jpeg);
                                Output.Save(result,path,jpeg,compression);
                                quickSaved=path; done=true;
                            }
                            catch(Exception ex)
                            {
                                if(ex is OutOfMemoryException) throw;
                                MessageBox.Show(this,L.T("Не удалось записать файл в папку быстрого сохранения. Выберите место для снимка вручную.")+
                                    Environment.NewLine+ex.Message,"PScreen",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                            }
                        }
                        if(!done) done=SaveWithDialog(result,jpeg,compression);
                    }
                }
            }
            catch(Exception ex)
            {
                MessageBox.Show(this,(save ? L.T("Не удалось записать файл. Выберите другую папку и повторите.") : L.T("Не удалось скопировать снимок. Попробуйте ещё раз."))+
                    Environment.NewLine+ex.Message,"PScreen",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally { inDialog=false; }
            if(!done) return;
            var notify=Saved;
            finish();
            if(quickSaved!=null && notify!=null) notify(quickSaved);
        }

        bool SaveWithDialog(Bitmap result,bool jpeg,int compression)
        {
            using(var dialog=new SaveFileDialog { Title=L.T("Сохранить снимок"), AddExtension=true, OverwritePrompt=true,
                Filter=jpeg ? "JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg" : "PNG (*.png)|*.png",
                DefaultExt=jpeg?"jpg":"png", FileName=L.T("Снимок")+" "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"),
                RestoreDirectory=true })
            {
                dialog.FileOk+=delegate(object sender,System.ComponentModel.CancelEventArgs args)
                {
                    string ext=Path.GetExtension(dialog.FileName).ToLowerInvariant();
                    if(jpeg ? ext==".jpg" || ext==".jpeg" : ext==".png") return;
                    args.Cancel=true;
                    MessageBox.Show(this,L.T(jpeg ? "Для выбранного формата укажите расширение .jpg или .jpeg." : "Для выбранного формата укажите расширение .png."),
                        "PScreen",MessageBoxButtons.OK,MessageBoxIcon.Information);
                };
                if(dialog.ShowDialog(this)!=DialogResult.OK) return false;
                Output.Save(result,dialog.FileName,jpeg,compression);
                return true;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(startMenu.Visible)
            {
                if(key==Keys.Escape)
                {
                    startMenu.Close();
                    if(input!=null) input.Focus();
                    return true;
                }
                return base.ProcessCmdKey(ref msg,key);
            }
            if(inDialog) return base.ProcessCmdKey(ref msg,key);
            if(input!=null)
            {
                if(key==Keys.Enter || key==Keys.Escape) { CommitText(key==Keys.Enter); Focus(); return true; }
                if(key==prefs.Save && key!=(Keys.Control|Keys.C)) { RunTool(Tool.Save); return true; }
                return base.ProcessCmdKey(ref msg,key);
            }
            if(key==Keys.Escape) { finish(); return true; }
            if(key==prefs.Copy) { RunTool(Tool.Copy); return true; }
            if(key==prefs.Save) { RunTool(Tool.Save); return true; }
            if(key==(Keys.Control|Keys.Z)) { RunTool(Tool.Undo); return true; }
            if(key==(Keys.Control|Keys.Y) || key==(Keys.Control|Keys.Shift|Keys.Z)) { RunTool(Tool.Redo); return true; }
            if(key==prefs.SelectAll) { if(!Busy) SelectWholeScreen(); return true; }
            Keys code=key&Keys.KeyCode;
            if((code==Keys.Left || code==Keys.Right || code==Keys.Up || code==Keys.Down) && (key&Keys.Alt)==0)
            {
                if(!Busy && selection.Width>0 && selection.Height>0) Nudge(key);
                return true;
            }
            Tool chosen;
            if(ToolKeys.TryGetValue(key,out chosen)) { RunTool(chosen); return true; }
            if(key==Keys.OemOpenBrackets) { SetSize(sizeLevel-1); return true; }
            if(key==Keys.OemCloseBrackets) { SetSize(sizeLevel+1); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(e.CloseReason==CloseReason.UserClosing)
            { e.Cancel=true; BeginInvoke((Action)delegate { if(!IsDisposed) finish(); }); }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) { startMenu.Dispose(); tips.Dispose(); if(badgeFont!=null) badgeFont.Dispose(); shaded.Dispose(); frame.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
