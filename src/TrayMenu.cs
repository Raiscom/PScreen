using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PScreen
{
    internal enum MenuCommand { Capture, Settings, Help, About, Exit }

    internal sealed class TrayMenu : ContextMenuStrip
    {
        readonly Font menuFont = new Font("Segoe UI", 10f);
        readonly Font keyFont = new Font("Segoe UI", 9f);
        internal string CaptureShortcut { get; set; }
        float scale = 1;

        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint x,out uint y);

        public TrayMenu()
        {
            AccessibleName = L.T("Меню PScreen");
            AutoSize = false; ShowImageMargin = false; ShowCheckMargin = false;
            ShowItemToolTips = false; BackColor = Ui.Panel; ForeColor = Ui.LightText;
            Font = menuFont; Renderer = new MenuRenderer(this);
        }

        public void AddCommand(MenuCommand command, string label, Action action)
        {
            var item = Items.Add(label, null, delegate { action(); });
            item.Tag = command;
        }

        public void AddInformation(Action<MenuCommand> open)
        {
            AddCommand(MenuCommand.Help, L.T("Помощь"), delegate { open(MenuCommand.Help); });
            AddCommand(MenuCommand.About, L.T("О программе"), delegate { open(MenuCommand.About); });
        }

        int Px(int units) { return (int)Math.Round(units * scale); }
        protected override void OnOpening(CancelEventArgs e)
        {
            uint dpi, ignored;
            try { if (GetDpiForMonitor(MonitorFromPoint(Cursor.Position,2),0,out dpi,out ignored)==0) scale=Math.Max(1f,dpi/96f); }
            catch (DllNotFoundException) { scale=1; }
            catch (EntryPointNotFoundException) { scale=1; }
            int width = string.IsNullOrEmpty(CaptureShortcut) ? Px(186) :
                Px(183) + Math.Max(Px(65),TextRenderer.MeasureText(CaptureShortcut,keyFont).Width);
            int pad = Px(6), height = 2*pad;
            Padding = new Padding(pad);
            foreach(ToolStripItem item in Items)
            {
                item.AutoSize = false; item.Padding=Padding.Empty; item.Margin=Padding.Empty;
                item.Size = new Size(width-2*pad, Px(item is ToolStripSeparator ? 9 : 38));
                height += item.Height;
            }
            Size=new Size(width,height);
            using(var path=Ui.Round(ClientRectangle,Px(11)))
            { var old=Region; Region=new Region(path); if(old!=null) old.Dispose(); }
            base.OnOpening(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing) { menuFont.Dispose(); keyFont.Dispose(); }
        }

        sealed class MenuRenderer : ToolStripRenderer
        {
            readonly TrayMenu menu;
            public MenuRenderer(TrayMenu owner) { menu=owner; }
            int Px(int units) { return menu.Px(units); }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Ui.Panel); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var path=Ui.Round(new RectangleF(.6f,.6f,menu.Width-1.3f,menu.Height-1.3f),Px(11)))
                using(var pen=new Pen(Color.FromArgb(86,83,101))) e.Graphics.DrawPath(pen,path);
            }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if(!e.Item.Selected) return;
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var path=Ui.Round(new Rectangle(Px(4),1,e.Item.Width-Px(5),e.Item.Height-2),Px(7)))
                using(var fill=new SolidBrush(Ui.Accent)) e.Graphics.FillPath(fill,path);
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                using(var pen=new Pen(Color.FromArgb(72,70,85)))
                    e.Graphics.DrawLine(pen,Px(9),e.Item.Height/2,e.Item.Width-Px(9),e.Item.Height/2);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var command=(MenuCommand)e.Item.Tag;
                var color=e.Item.Selected ? Ui.DarkText : Ui.LightText;
                int h=e.Item.Height,w=e.Item.Width;
                DrawIcon(e.Graphics,command,new Rectangle(Px(10),(h-Px(19))/2,Px(19),Px(19)),color);
                var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
                TextRenderer.DrawText(e.Graphics,e.Item.Text,menu.menuFont,new Rectangle(Px(41),0,w-Px(45),h),color,flags);
                if(command==MenuCommand.Capture)
                    TextRenderer.DrawText(e.Graphics,menu.CaptureShortcut,menu.keyFont,new Rectangle(Px(154),0,w-Px(167),h),
                        e.Item.Selected ? Color.FromArgb(83,65,108) : Color.FromArgb(194,186,210),flags|TextFormatFlags.Right);
            }

            static void DrawIcon(Graphics g,MenuCommand command,Rectangle rect,Color color)
            {
                var state=g.Save();
                g.TranslateTransform(rect.X,rect.Y); g.ScaleTransform(rect.Width/24f,rect.Height/24f);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var p=new Pen(color,1.65f))
                {
                    p.StartCap=p.EndCap=LineCap.Round; p.LineJoin=LineJoin.Round;
                    if(command==MenuCommand.Capture)
                    {
                        g.DrawLines(p,new[]{new Point(3,9),new Point(3,4),new Point(9,4)});
                        g.DrawLines(p,new[]{new Point(15,4),new Point(21,4),new Point(21,9)});
                        g.DrawLines(p,new[]{new Point(21,15),new Point(21,20),new Point(15,20)});
                        g.DrawLines(p,new[]{new Point(9,20),new Point(3,20),new Point(3,15)});
                    }
                    else if(command==MenuCommand.Settings)
                    {
                        g.DrawLine(p,3,7,8,7); g.DrawEllipse(p,8,4.5f,5,5); g.DrawLine(p,13,7,21,7);
                        g.DrawLine(p,3,17,13,17); g.DrawEllipse(p,13,14.5f,5,5); g.DrawLine(p,18,17,21,17);
                    }
                    else if(command==MenuCommand.Exit)
                    {
                        g.DrawLines(p,new[]{new Point(11,4),new Point(4,4),new Point(4,20),new Point(11,20)});
                        g.DrawLine(p,9,12,21,12); g.DrawLines(p,new[]{new Point(16,7),new Point(21,12),new Point(16,17)});
                    }
                    else
                    {
                        g.DrawEllipse(p,3,3,18,18);
                        if(command==MenuCommand.Help)
                        {
                            g.DrawBezier(p,9,9,9,5,16,6,15,10);
                            g.DrawBezier(p,15,10,15,12,12,12,12,14);
                            g.DrawLine(p,12,16.5f,12,17);
                        }
                        else { g.DrawLine(p,12,7,12,7.5f); g.DrawLine(p,12,11,12,17); }
                    }
                }
                g.Restore(state);
            }
        }
    }
}

