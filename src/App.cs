using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("PScreen")]
[assembly: System.Reflection.AssemblyProduct("PScreen")]
[assembly: System.Reflection.AssemblyVersion("1.0.1.0")]
[assembly: System.Reflection.AssemblyCompany("Raiscom")]

namespace PScreen
{
    internal static class Program
    {
        const string InstanceName = @"Local\PScreen.Desktop.99C4896C";
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        [STAThread]
        static void Main(string[] args)
        {
            bool autostart = Array.Exists(args, a => string.Equals(a, Startup.Argument, StringComparison.OrdinalIgnoreCase));
            bool first;
            using (var single = new Mutex(true, InstanceName, out first))
            {
                Log.Write((first ? "start " : "already running, ") + Application.ProductVersion + (autostart ? " at sign-in" : "") + " from " + Application.ExecutablePath);
                if (!first)
                {
                    // Started with Windows while a copy is already running: stay quiet.
                    if (autostart) return;
                    // PScreen is already running: ask that copy to show its settings window.
                    try
                    {
                        using (var signal = EventWaitHandle.OpenExisting(InstanceName + ".Show"))
                        {
                            AllowSetForegroundWindow(-1);
                            signal.Set();
                        }
                    }
                    catch (WaitHandleCannotBeOpenedException) { }
                    catch (UnauthorizedAccessException) { }
                    return;
                }
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Log.Write("crash: " + e.ExceptionObject); };
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    Log.Write("error: " + e.Exception);
                    MessageBox.Show(e.Exception.Message, "PScreen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show"))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var app = new TrayApp(signal)) Application.Run(app);
                }
                Log.Write("exit");
            }
        }
    }

    /// <summary>A short diagnostic log in %LOCALAPPDATA%\PScreen\pscreen.log: starts, exits and errors only.</summary>
    internal static class Log
    {
        public static string FilePath
        {
            get { return Path.Combine(Path.GetDirectoryName(Preferences.FilePath), "pscreen.log"); }
        }

        public static void Write(string line)
        {
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 256 * 1024)
                {
                    // Keep the newer half when the file grows too large.
                    string text = File.ReadAllText(path);
                    int cut = text.IndexOf('\n', text.Length / 2);
                    File.WriteAllText(path, cut > 0 ? text.Substring(cut + 1) : "");
                }
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + line + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        internal event Action Triggered;
        int activeId;
        public HotkeyWindow() { CreateHandle(new CreateParams { Caption = "PScreen hotkeys", Parent = new IntPtr(-3) }); }
        public int Reserve(Keys chord)
        {
            uint mods = 0x4000;
            if ((chord & Keys.Alt) != 0) mods |= 1;
            if ((chord & Keys.Control) != 0) mods |= 2;
            if ((chord & Keys.Shift) != 0) mods |= 4;
            int id = activeId == 1 ? 2 : 1;
            return RegisterHotKey(Handle, id, mods, (uint)(chord & Keys.KeyCode)) ? id : 0;
        }
        public bool Active { get { return activeId != 0; } }
        public void Release(int id) { if (id != 0) UnregisterHotKey(Handle, id); }
        public void Use(int id) { Release(activeId); activeId = id; }
        protected override void WndProc(ref Message msg)
        {
            if (msg.Msg == 0x0312 && msg.WParam.ToInt32() == activeId && Triggered != null) Triggered();
            base.WndProc(ref msg);
        }
        public void Dispose() { Release(activeId); DestroyHandle(); }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        readonly HotkeyWindow hotkey = new HotkeyWindow();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly TrayMenu menu = new TrayMenu();
        readonly Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        readonly System.Windows.Forms.Timer captureDelay = new System.Windows.Forms.Timer { Interval = 180 };
        readonly System.Windows.Forms.Timer trayClickDelay = new System.Windows.Forms.Timer { Interval = SystemInformation.DoubleClickTime };
        readonly List<CaptureWindow> editors = new List<CaptureWindow>();
        readonly SynchronizationContext ui;
        readonly RegisteredWaitHandle activation;
        Preferences prefs = Preferences.Load(Preferences.FilePath);
        SettingsWindow settings;
        IntPtr previous;
        Point trayAnchor;
        string lastSaved;
        bool finishing, signingOff;

        public TrayApp(EventWaitHandle showSignal)
        {
            bool firstRun = !File.Exists(Preferences.FilePath);
            L.English = prefs.UsesEnglish;
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            BuildMenu();
            tray.Icon = icon;
            tray.Text = "PScreen";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, MouseEventArgs click)
            {
                trayClickDelay.Stop();
                if (click.Button != MouseButtons.Left) return;
                trayAnchor = Cursor.Position;
                trayClickDelay.Start();
            };
            trayClickDelay.Tick += delegate
            {
                trayClickDelay.Stop();
                if (!menu.Visible) menu.Show(trayAnchor);
            };
            tray.DoubleClick += delegate { trayClickDelay.Stop(); ShowPage(MenuCommand.Settings); };
            tray.BalloonTipClicked += delegate { RevealLastSaved(); };
            tray.Visible = true;
            hotkey.Triggered += delegate
            {
                if (settings != null && !settings.IsDisposed && settings.RecordingKey) settings.RecordGlobal(prefs.Capture);
                else StartCapture();
            };
            captureDelay.Tick += delegate { captureDelay.Stop(); StartCapture(); };
            // Bring an existing start-with-Windows entry up to date (argument and Task Manager approval).
            try { if (Startup.Enabled) Startup.Set(true); }
            catch (Exception ex) { Log.Write("startup entry: " + ex.Message); }
            hotkey.Use(hotkey.Reserve(prefs.Capture));
            if (firstRun) ui.Post(delegate { ShowWelcome(); }, null);
            else if (!hotkey.Active) tray.ShowBalloonTip(6000, "PScreen", BusyKeyMessage(), ToolTipIcon.Info);
            activation = ThreadPool.RegisterWaitForSingleObject(showSignal, delegate
            {
                ui.Post(delegate { if (!signingOff) ShowPage(MenuCommand.Settings); }, null);
            }, null, Timeout.Infinite, false);
        }

        string BusyKeyMessage()
        {
            if ((prefs.Capture & Keys.KeyCode) == Keys.PrintScreen && WindowsCapture.SnippingOwnsPrintScreen)
                return L.T("Print Screen занят «Ножницами» Windows. Отключите его в «Параметры → Специальные возможности → Клавиатура» или выберите другую клавишу в настройках PScreen.");
            return L.T("Клавиша захвата занята. Выберите другую в настройках или начните снимок из меню значка.");
        }

        void BuildMenu()
        {
            var old = new List<ToolStripItem>();
            foreach (ToolStripItem item in menu.Items) old.Add(item);
            menu.Items.Clear();
            foreach (var item in old) item.Dispose();
            menu.AccessibleName = L.T("Меню PScreen");
            menu.CaptureShortcut = Preferences.KeyName(prefs.Capture);
            menu.AddCommand(MenuCommand.Capture, L.T("Сделать снимок"), delegate { captureDelay.Stop(); captureDelay.Start(); });
            menu.AddCommand(MenuCommand.Settings, L.T("Настройки…"), delegate { ShowPage(MenuCommand.Settings); });
            menu.AddInformation(ShowPage);
            menu.Items.Add(new ToolStripSeparator());
            menu.AddCommand(MenuCommand.Exit, L.T("Выйти из PScreen"), delegate { signingOff = true; ExitThread(); });
        }

        void ShowPage(MenuCommand page)
        {
            if (menu.Visible) menu.Close();
            if (editors.Count > 0)
            {
                var active = editors.Find(editor => editor.Visible && editor.Bounds.Contains(Cursor.Position))
                    ?? editors.Find(editor => editor.Visible);
                if (active != null) active.OpenPanelPage(page);
                return;
            }
            if (settings == null || settings.IsDisposed)
                settings = new SettingsWindow(prefs, Apply) { Icon = icon };
            settings.Navigate(page);
            settings.Show();
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Activate();
        }

        void ShowWelcome()
        {
            // Write the settings file now, so the welcome page appears only once.
            try { prefs.Store(Preferences.FilePath); }
            catch (Exception) { }
            bool snipping = (prefs.Capture & Keys.KeyCode) == Keys.PrintScreen && WindowsCapture.SnippingOwnsPrintScreen;
            if (settings != null && !settings.IsDisposed) settings.Dispose();
            settings = new SettingsWindow(prefs, Apply) { Icon = icon };
            settings.ShowWelcome(hotkey.Active && !snipping ? null : BusyKeyMessage(),
                delegate { captureDelay.Stop(); captureDelay.Start(); },
                delegate(bool on) { if (on != Startup.Enabled) Startup.Set(on); });
            settings.Show();
            settings.Activate();
        }

        void EditCaptureSettings(CaptureWindow owner)
        {
            if (settings == null || settings.IsDisposed)
                settings = new SettingsWindow(prefs, Apply) { Icon = icon };
            if (settings.Visible) settings.Hide();
            settings.WindowState = FormWindowState.Normal;
            settings.Navigate(MenuCommand.Settings);
            try { settings.ShowDialog(owner); }
            finally { settings.Dispose(); settings = null; }
        }

        string Apply(Preferences next, bool autoStart)
        {
            bool english = L.English;
            L.English = next.UsesEnglish;  // Validation messages follow the language being saved.
            string error = next.ValidationError();
            L.English = english;
            if (error != null) return error;
            next.TakeStyle(prefs);
            bool needKey = next.Capture != prefs.Capture || !hotkey.Active;
            int reserved = needKey ? hotkey.Reserve(next.Capture) : 0;
            if (needKey && reserved == 0 && next.Capture != prefs.Capture)
                return L.T("Это сочетание захвата уже занято. Предыдущее назначение сохранено.");
            bool changedStartup = false;
            try
            {
                if (autoStart != Startup.Enabled) { Startup.Set(autoStart); changedStartup = true; }
                next.Store(Preferences.FilePath);
            }
            catch (Exception ex)
            {
                hotkey.Release(reserved);
                if (changedStartup)
                {
                    try { Startup.Set(!autoStart); }
                    catch (Exception rollback) { return ex.Message + Environment.NewLine + rollback.Message; }
                }
                return L.T("Не удалось сохранить настройки.") + " " + ex.Message;
            }
            if (reserved != 0) hotkey.Use(reserved);
            prefs = next;
            L.English = next.UsesEnglish;
            BuildMenu();
            foreach (var editor in editors) editor.UpdatePreferences(next);
            if (!hotkey.Active)
                tray.ShowBalloonTip(4500, "PScreen", L.T("Настройки сохранены.") + " " + BusyKeyMessage(), ToolTipIcon.Info);
            return null;
        }

        void StartCapture()
        {
            if (editors.Count > 0 || finishing || signingOff || (settings != null && !settings.IsDisposed && settings.RecordingKey)) return;
            previous = GetForegroundWindow();
            try
            {
                // Freeze each display before any overlay is visible. The first drag selects one frame.
                foreach (Screen screen in Screen.AllScreens)
                {
                    Rectangle bounds = screen.Bounds;
                    Bitmap frame = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                    try
                    {
                        using (Graphics g = Graphics.FromImage(frame))
                            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                        editors.Add(new CaptureWindow(bounds, frame, prefs, PickDisplay, FinishCapture)
                            { EditSettings = EditCaptureSettings, Saved = QuickSaved, MarkStyleChanged = StoreStyle });
                    }
                    catch { frame.Dispose(); throw; }
                }
                CaptureWindow underMouse = null;
                foreach (var editor in editors)
                {
                    editor.Show();
                    if (editor.Bounds.Contains(Cursor.Position)) underMouse = editor;
                }
                if (underMouse != null) underMouse.Activate();
            }
            catch (Exception ex)
            {
                FinishCapture();
                MessageBox.Show(L.T("Не удалось сделать снимок.") + " " + ex.Message, "PScreen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void QuickSaved(string path)
        {
            lastSaved = path;
            tray.ShowBalloonTip(3500, L.T("Снимок сохранён"), path + Environment.NewLine + L.T("Щёлкните, чтобы открыть папку."), ToolTipIcon.None);
        }

        void RevealLastSaved()
        {
            if (string.IsNullOrEmpty(lastSaved) || !System.IO.File.Exists(lastSaved)) return;
            try { Process.Start("explorer.exe", "/select,\"" + lastSaved + "\""); }
            catch (System.ComponentModel.Win32Exception) { }
        }

        // Colours and mark size chosen in the editor are kept for the next screenshot.
        void StoreStyle()
        {
            try { prefs.Store(Preferences.FilePath); }
            catch (Exception ex) { Log.Write("saving the mark style: " + ex.Message); }
        }

        void PickDisplay(CaptureWindow selected)
        {
            foreach (var editor in editors) if (editor != selected) editor.Hide();
            selected.Activate();
        }

        void FinishCapture()
        {
            if (finishing) return;
            finishing = true;
            try
            {
                foreach (var editor in editors) editor.Dispose();
                editors.Clear();
                if (previous != IntPtr.Zero && !signingOff) SetForegroundWindow(previous);
                previous = IntPtr.Zero;
            }
            finally { finishing = false; }
        }

        protected override void ExitThreadCore()
        {
            signingOff = true;
            activation.Unregister(null);
            FinishCapture();
            if (settings != null) settings.Dispose();
            captureDelay.Dispose();
            trayClickDelay.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            hotkey.Dispose();
            icon.Dispose();
            base.ExitThreadCore();
        }
    }
}
