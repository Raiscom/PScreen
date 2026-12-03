using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace PScreen
{
    internal sealed class SettingsWindow : Forms.Form
    {
        readonly Func<Preferences,bool,string> apply;
        readonly UserControl view;
        readonly CheckBox startup, quickSave;
        readonly ComboBox format, language;
        readonly Slider compression;
        readonly TextBlock percent, hint, notice, folderText;
        static readonly string[] Languages = { "auto", "ru", "en" };
        string saveFolder;
        readonly Dictionary<Button,Forms.Keys> shortcuts = new Dictionary<Button,Forms.Keys>();
        readonly Button captureKey, copyKey, saveKey, selectAllKey;
        readonly RadioButton generalTab, keysTab, helpTab, aboutTab;
        readonly Border welcome;
        Action takeShot;
        Action<bool> setStartup;
        Button recording;
        int pngCompression, jpegCompression;
        bool switchingFormat;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        public SettingsWindow(Preferences prefs, Func<Preferences,bool,string> save)
        {
            apply = save;
            Text = L.T("PScreen — Настройки");
            StartPosition = Forms.FormStartPosition.CenterScreen;
            FormBorderStyle = Forms.FormBorderStyle.None;
            AutoScaleMode = Forms.AutoScaleMode.None;
            BackColor = System.Drawing.Color.FromArgb(250,249,252);
            ClientSize = new System.Drawing.Size(792,560);
            using (Stream xaml = typeof(SettingsWindow).Assembly.GetManifestResourceStream("PScreen.SettingsView.xaml"))
                view = (UserControl)XamlReader.Load(xaml);
            if (L.English) Translate(view);
            var host = new ElementHost { Dock = Forms.DockStyle.Fill, Child = view };
            Controls.Add(host);
            startup = Find<CheckBox>("Startup"); format = Find<ComboBox>("Format");
            compression = Find<Slider>("Compression"); percent = Find<TextBlock>("Percent");
            hint = Find<TextBlock>("CompressionHint"); notice = Find<TextBlock>("Notice");
            quickSave = Find<CheckBox>("QuickSave"); language = Find<ComboBox>("Language");
            folderText = Find<TextBlock>("SaveFolderText");
            quickSave.IsChecked = prefs.QuickSave;
            ShowFolder(prefs.SaveFolder);
            Find<Button>("SaveFolderButton").Click += delegate { PickFolder(); };
            language.ItemsSource = new[] { L.T("Как в Windows"), "Русский", "English" };
            language.SelectedIndex = Math.Max(0, Array.IndexOf(Languages, prefs.Language));
            if (prefs.Capture == Forms.Keys.PrintScreen && WindowsCapture.SnippingOwnsPrintScreen)
            {
                var intro = Find<TextBlock>("KeysIntro");
                intro.Text = L.T("Print Screen сейчас открывает «Ножницы» Windows. Отключите это в «Параметры → Специальные возможности → Клавиатура» или назначьте для захвата другое сочетание.");
                intro.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(164,50,61));
            }
            if (apply != null)
            {
                try { startup.IsChecked = Startup.Enabled; }
                catch (Exception ex) { startup.IsEnabled = false; notice.Text = ex.Message; }
            }

            pngCompression = prefs.PngCompression; jpegCompression = prefs.JpegCompression;
            format.ItemsSource = new[] { "PNG", "JPEG" };
            format.SelectionChanged += delegate { SetFormat(); };
            compression.ValueChanged += delegate { ReadCompression(); };
            format.SelectedItem = prefs.Format;
            captureKey = BindKey("CaptureKey", prefs.Capture);
            copyKey = BindKey("CopyKey", prefs.Copy);
            saveKey = BindKey("SaveKey", prefs.Save);
            selectAllKey = BindKey("SelectAllKey", prefs.SelectAll);
            Find<Button>("DefaultsButton").Click += delegate { ResetKeys(); };
            view.PreviewKeyDown += ReadKey;
            view.PreviewKeyUp += delegate(object sender, System.Windows.Input.KeyEventArgs e)
            {
                if (recording != null && e.Key == Key.PrintScreen) { RecordGlobal(Forms.Keys.PrintScreen | Forms.Control.ModifierKeys); e.Handled = true; }
            };
            generalTab=Find<RadioButton>("GeneralTab"); keysTab=Find<RadioButton>("KeysTab");
            helpTab=Find<RadioButton>("HelpTab"); aboutTab=Find<RadioButton>("AboutTab");
            foreach(var tab in new[]{generalTab,keysTab,helpTab,aboutTab})
                tab.Checked += delegate { UpdatePage(); };
            Find<TextBlock>("HelpCapture").Text=L.F("Нажмите {0}. Зажмите левую кнопку мыши на нужном мониторе, протяните рамку и отпустите кнопку. Снаружи изображение потемнеет, а рядом с рамкой появятся инструменты.",Preferences.KeyName(prefs.Capture));
            Find<TextBlock>("HelpCopy").Text=L.F("Нажмите {0} или кнопку «Копировать». Когда панель закроется, поставьте курсор в поле сообщения и нажмите Ctrl+V. Проверьте снимок перед отправкой.",Preferences.KeyName(prefs.Copy));
            Find<TextBlock>("HelpWholeScreen").Text=L.F("Чтобы снять монитор целиком, сделайте двойной щелчок по нему вместо выделения рамки или нажмите {0}. Рамка займёт весь экран, после этого можно рисовать пометки, копировать и сохранять как обычно.",Preferences.KeyName(prefs.SelectAll));
            Find<TextBlock>("HelpSave").Text=L.F("Нажмите {0} или «Сохранить», укажите папку и имя файла. В списке тем выше выберите «Буфер обмена, файлы и сжатие», чтобы подобрать формат.",Preferences.KeyName(prefs.Save));
            var topic=Find<ComboBox>("HelpTopic");
            topic.SelectionChanged+=delegate
            {
                foreach(ComboBoxItem item in topic.Items)
                    Find<StackPanel>((string)item.Tag).Visibility=item==topic.SelectedItem ? Visibility.Visible : Visibility.Collapsed;
                Find<ScrollViewer>("HelpScroll").ScrollToTop();
            };
            topic.SelectedIndex=0;
            var version=typeof(SettingsWindow).Assembly.GetName().Version;
            Find<TextBlock>("VersionText").Text=L.T("Версия")+" "+version.ToString(3);
            ((Hyperlink)view.FindName("DeveloperLink")).RequestNavigate += delegate(object sender,System.Windows.Navigation.RequestNavigateEventArgs e)
            {
                e.Handled=true;
                try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute=true }); }
                catch (System.ComponentModel.Win32Exception) { notice.Text=L.T("Адрес разработчика:")+" "+e.Uri.AbsoluteUri; }
            };
            if(apply==null)
            {
                generalTab.Visibility=keysTab.Visibility=Find<Border>("NavDivider").Visibility=Visibility.Collapsed;
                Find<TextBlock>("NavTitle").Text="PScreen";
                Find<Button>("MinimizeWindow").Visibility=Visibility.Collapsed;
                Navigate(MenuCommand.Help);
            }
            Find<Button>("ApplyButton").Click += delegate
            {
                if(helpTab.IsChecked==true || aboutTab.IsChecked==true) Close(); else Apply();
            };
            Find<Button>("CloseWindow").Click += delegate { Close(); };
            welcome = Find<Border>("Welcome");
            Find<Button>("WelcomeCapture").Click += delegate
            {
                FinishWelcome(); Close();
                if (takeShot != null) takeShot();
            };
            Find<Button>("WelcomeSettings").Click += delegate { FinishWelcome(); generalTab.Focus(); };
            Find<Button>("WelcomeChangeKey").Click += delegate { FinishWelcome(); keysTab.IsChecked = true; keysTab.Focus(); };
            Find<Button>("MinimizeWindow").Click += delegate { WindowState = Forms.FormWindowState.Minimized; };
            Shown += delegate
            {
                if (Welcoming) { Find<Button>("WelcomeCapture").Focus(); return; }
                foreach(var tab in new[]{generalTab,keysTab,helpTab,aboutTab})
                    if(tab.IsChecked==true) { tab.Focus(); break; }
            };
            Find<Border>("Header").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                var node = e.OriginalSource as DependencyObject;
                while (node != null && !(node is ButtonBase) && node != sender)
                    node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
                if (node == sender) { ReleaseCapture(); SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero); }
            };
        }

        T Find<T>(string name) where T : FrameworkElement { return (T)view.FindName(name); }

        bool Welcoming { get { return welcome.Visibility == Visibility.Visible; } }

        // First run: a welcome page over the whole window. Leaving it applies the startup switch.
        internal void ShowWelcome(string warning, Action capture, Action<bool> autoStart)
        {
            takeShot = capture; setStartup = autoStart;
            welcome.Visibility = Visibility.Visible;
            Text = L.T("PScreen — Добро пожаловать");
            Find<TextBlock>("WelcomeStep1Title").Text = KeepKeys(L.F("Нажмите {0}", Preferences.KeyName(shortcuts[captureKey])));
            Find<TextBlock>("WelcomeStep2Text").Text = KeepKeys(L.F("Протяните рамку мышью. Весь экран — двойной щелчок или {0}. Рядом появятся инструменты.",
                Preferences.KeyName(shortcuts[selectAllKey])));
            Find<TextBlock>("WelcomeStep3Text").Text = KeepKeys(L.F("{0} копирует снимок, а Ctrl+V вставляет его в сообщение. {1} сохраняет файл.",
                Preferences.KeyName(shortcuts[copyKey]), Preferences.KeyName(shortcuts[saveKey])));
            Find<Border>("WelcomeWarning").Visibility = warning == null ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("WelcomeWarningText").Text = warning;
            var welcomeStartup = Find<CheckBox>("WelcomeStartup");
            welcomeStartup.IsEnabled = startup.IsEnabled;
            welcomeStartup.IsChecked = startup.IsEnabled;
        }

        // Word joiners keep "Ctrl+V" on one line.
        static string KeepKeys(string text) { return text.Replace("+", "\u2060+\u2060"); }

        void FinishWelcome()
        {
            if (!Welcoming) return;
            welcome.Visibility = Visibility.Collapsed;
            var welcomeStartup = Find<CheckBox>("WelcomeStartup");
            if (welcomeStartup.IsEnabled && setStartup != null)
            {
                bool wanted = welcomeStartup.IsChecked == true;
                try { setStartup(wanted); startup.IsChecked = wanted; }
                catch (Exception ex) { notice.Text = ex.Message; }
            }
            UpdatePage();
        }

        protected override void OnFormClosing(Forms.FormClosingEventArgs e)
        {
            FinishWelcome();
            base.OnFormClosing(e);
        }

        void ResetKeys()
        {
            EndRecording();
            var defaults = new Preferences();
            SetKey(captureKey, defaults.Capture); SetKey(copyKey, defaults.Copy);
            SetKey(saveKey, defaults.Save); SetKey(selectAllKey, defaults.SelectAll);
            notice.Text = L.T("Стандартные сочетания вернутся после сохранения.");
        }

        void SetKey(Button button, Forms.Keys chord) { shortcuts[button] = chord; button.Content = Preferences.KeyName(chord); }

        void ShowFolder(string folder)
        {
            saveFolder = folder;
            folderText.Text = folder;
            folderText.ToolTip = folder;
        }

        void PickFolder()
        {
            using (var dialog = new Forms.FolderBrowserDialog { Description = L.T("Папка, в которую «Сохранить» записывает снимки без вопросов."),
                ShowNewFolderButton = true })
            {
                try
                {
                    string current = Environment.ExpandEnvironmentVariables(saveFolder ?? "");
                    if (Directory.Exists(current)) dialog.SelectedPath = current;
                }
                catch (ArgumentException) { }
                if (dialog.ShowDialog(this) != Forms.DialogResult.OK) return;
                ShowFolder(dialog.SelectedPath);
                quickSave.IsChecked = true;
            }
        }

        // The layout is written in Russian; for English, replace each visible string through the dictionary in L.
        static void Translate(DependencyObject node)
        {
            var text = node as TextBlock;
            if (text != null && (text.Inlines.Count == 0 || (text.Inlines.Count == 1 && text.Inlines.FirstInline is Run)))
                text.Text = L.T(text.Text);
            var content = node as ContentControl;
            if (content != null && content.Content is string) content.Content = L.T((string)content.Content);
            var element = node as FrameworkElement;
            if (element != null && element.ToolTip is string) element.ToolTip = L.T((string)element.ToolTip);
            var inline = node as FrameworkContentElement;
            if (inline != null && inline.ToolTip is string) inline.ToolTip = L.T((string)inline.ToolTip);
            string name = System.Windows.Automation.AutomationProperties.GetName(node);
            if (!string.IsNullOrEmpty(name)) System.Windows.Automation.AutomationProperties.SetName(node, L.T(name));
            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                var next = child as DependencyObject;
                if (next != null) Translate(next);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var work = Forms.Screen.FromControl(Owner ?? this).WorkingArea;
            double dpi;
            try { dpi = Math.Max(1, GetDpiForWindow(Handle)/96.0); }
            catch (EntryPointNotFoundException) { using(var g=CreateGraphics()) dpi=g.DpiX/96.0; }
            double scale = Math.Min(dpi, Math.Min((work.Width-12)/792.0, (work.Height-12)/560.0));
            ClientSize = new System.Drawing.Size((int)Math.Round(792*scale),(int)Math.Round(560*scale));
            Location = new System.Drawing.Point(work.Left+(work.Width-Width)/2,work.Top+(work.Height-Height)/2);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (ClientSize.Width < 2 || ClientSize.Height < 2 || WindowState==Forms.FormWindowState.Minimized) return;
            using (var path = Ui.Round(ClientRectangle,12f*ClientSize.Width/792))
            { var old=Region; Region=new Region(path); if (old!=null) old.Dispose(); }
        }

        void SetFormat()
        {
            switchingFormat = true;
            bool jpeg = (string)format.SelectedItem == "JPEG";
            compression.Value = jpeg ? jpegCompression : pngCompression;
            hint.Text = L.T(jpeg ? "Выше сжатие — меньше файл и ниже качество деталей." : "PNG сохраняет исходные пиксели при любом значении.");
            switchingFormat = false;
            ReadCompression();
        }

        void ReadCompression()
        {
            if (switchingFormat) return;
            int value=(int)Math.Round(compression.Value);
            percent.Text = value + " %";
            if ((string)format.SelectedItem == "JPEG") jpegCompression = value;
            else pngCompression = value;
        }

        internal void Navigate(MenuCommand page)
        {
            FinishWelcome();
            RadioButton tab=page==MenuCommand.Help ? helpTab : page==MenuCommand.About ? aboutTab : generalTab;
            tab.IsChecked=true;
        }

        void UpdatePage()
        {
            EndRecording();
            var active=helpTab.IsChecked==true ? helpTab : aboutTab.IsChecked==true ? aboutTab :
                keysTab.IsChecked==true ? keysTab : generalTab;
            string title=(string)active.Content;
            Text="PScreen — "+title;
            Find<TextBlock>("Heading").Text=title;
            Find<StackPanel>("General").Visibility=active==generalTab ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("KeysPage").Visibility=active==keysTab ? Visibility.Visible : Visibility.Collapsed;
            Find<Grid>("HelpPage").Visibility=active==helpTab ? Visibility.Visible : Visibility.Collapsed;
            Find<ScrollViewer>("AboutPage").Visibility=active==aboutTab ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("DefaultsButton").Visibility=active==keysTab ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("ApplyButton").Content=active==helpTab || active==aboutTab ?
                L.T(apply==null ? "Вернуться к снимку" : "Закрыть") : L.T("Сохранить");
        }

        Button BindKey(string name,Forms.Keys chord)
        {
            var button=Find<Button>(name);
            shortcuts.Add(button,chord); button.Content=Preferences.KeyName(chord);
            button.Click += delegate
            {
                EndRecording(); recording=button;
                button.Focus(); button.Content=L.T("Нажмите сочетание…");
            };
            button.LostKeyboardFocus += delegate { if (recording==button) EndRecording(); };
            return button;
        }

        internal bool RecordingKey { get { return recording != null; } }
        void EndRecording()
        {
            if (recording == null) return;
            recording.Content=Preferences.KeyName(shortcuts[recording]); recording=null;
        }
        internal void RecordGlobal(Forms.Keys chord)
        {
            if (recording==null) return;
            shortcuts[recording]=chord; EndRecording(); notice.Text="";
        }

        void ReadKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (recording==null)
            {
                if(e.Key==Key.Escape && (Welcoming || helpTab.IsChecked==true || aboutTab.IsChecked==true))
                { e.Handled=true; Close(); }
                return;
            }
            Key key=e.Key==Key.System ? e.SystemKey : e.Key;
            if (key==Key.Tab) { EndRecording(); return; }
            e.Handled=true;
            if (key==Key.Escape) { EndRecording(); return; }
            if (key==Key.LeftCtrl || key==Key.RightCtrl || key==Key.LeftAlt || key==Key.RightAlt ||
                key==Key.LeftShift || key==Key.RightShift || key==Key.LWin || key==Key.RWin) return;
            RecordGlobal((Forms.Keys)KeyInterop.VirtualKeyFromKey(key) | Forms.Control.ModifierKeys);
        }

        void Apply()
        {
            EndRecording();
            var value=new Preferences { Capture=shortcuts[captureKey],Copy=shortcuts[copyKey],Save=shortcuts[saveKey],SelectAll=shortcuts[selectAllKey],
                Format=(string)format.SelectedItem,PngCompression=pngCompression,JpegCompression=jpegCompression,
                QuickSave=quickSave.IsChecked==true,SaveFolder=saveFolder,Language=Languages[Math.Max(0,language.SelectedIndex)] };
            string problem=apply(value,startup.IsChecked==true);
            if(problem==null) Close(); else notice.Text=problem;
        }
    }
}
