using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace PScreen
{
    public sealed class Preferences
    {
        public Keys Capture { get; set; }
        public Keys Copy { get; set; }
        public Keys Save { get; set; }
        public Keys SelectAll { get; set; }
        public string Format { get; set; }
        public int PngCompression { get; set; }
        public int JpegCompression { get; set; }
        public bool QuickSave { get; set; }
        public string SaveFolder { get; set; }
        public string Language { get; set; }
        /// <summary>Colour of arrows, lines, shapes, text and numbers, as #RRGGBB.</summary>
        public string MarkColor { get; set; }
        /// <summary>Colour of the highlighter, as #RRGGBB.</summary>
        public string MarkerColor { get; set; }
        /// <summary>Index into the size steps of the editor, 0 (thin) to 4 (large).</summary>
        public int MarkSize { get; set; }
        /// <summary>The custom colours of the Windows colour dialog, as BGR integers.</summary>
        public int[] CustomColors { get; set; }

        public const int SizeSteps = 5;
        public static readonly System.Drawing.Color DefaultMark = System.Drawing.Color.FromArgb(207, 74, 49);
        public static readonly System.Drawing.Color DefaultMarker = System.Drawing.Color.FromArgb(255, 204, 21);

        public Preferences()
        {
            Capture = Keys.PrintScreen;
            Copy = Keys.Control | Keys.C;
            Save = Keys.Control | Keys.S;
            SelectAll = Keys.Control | Keys.A;
            Format = "PNG";
            PngCompression = 65;
            JpegCompression = 25;
            QuickSave = false;
            SaveFolder = DefaultSaveFolder;
            Language = "auto";
            MarkColor = ColorText(DefaultMark);
            MarkerColor = ColorText(DefaultMarker);
            MarkSize = 1;
        }

        public static string ColorText(System.Drawing.Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }

        public static System.Drawing.Color ParseColor(string text, System.Drawing.Color fallback)
        {
            int rgb;
            if (text != null && text.Length == 7 && text[0] == '#' &&
                int.TryParse(text.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                return System.Drawing.Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            return fallback;
        }

        /// <summary>Copies the editor's remembered colours and size, which the settings window does not edit.</summary>
        public void TakeStyle(Preferences from)
        {
            MarkColor = from.MarkColor; MarkerColor = from.MarkerColor;
            MarkSize = from.MarkSize; CustomColors = from.CustomColors;
        }

        public static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PScreen", "settings.xml"); }
        }

        public static string DefaultSaveFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "PScreen"); }
        }

        /// <summary>True when the interface should be shown in English.</summary>
        public bool UsesEnglish
        {
            get
            {
                if (Language == "en") return true;
                if (Language == "ru") return false;
                string culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return culture != "ru" && culture != "uk" && culture != "be" && culture != "kk";
            }
        }

        public static Preferences Load(string path)
        {
            if (!File.Exists(path)) return new Preferences();
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var value = (Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(stream);
                    if (value.Format != "JPEG") value.Format = "PNG";
                    value.PngCompression = Math.Max(0, Math.Min(100, value.PngCompression));
                    value.JpegCompression = Math.Max(0, Math.Min(100, value.JpegCompression));
                    if (string.IsNullOrWhiteSpace(value.SaveFolder)) value.SaveFolder = DefaultSaveFolder;
                    if (value.Language != "ru" && value.Language != "en") value.Language = "auto";
                    value.MarkColor = ColorText(ParseColor(value.MarkColor, DefaultMark));
                    value.MarkerColor = ColorText(ParseColor(value.MarkerColor, DefaultMarker));
                    value.MarkSize = Math.Max(0, Math.Min(SizeSteps - 1, value.MarkSize));
                    if (value.ValidationError() != null)
                    {
                        // Keep the safe parts of a damaged file, reset only the shortcuts.
                        var fallback = new Preferences();
                        value.Capture = fallback.Capture; value.Copy = fallback.Copy; value.Save = fallback.Save; value.SelectAll = fallback.SelectAll;
                        if (value.ValidationError() != null) return fallback;
                    }
                    return value;
                }
            }
            catch (InvalidOperationException) { return new Preferences(); }
            catch (IOException) { return new Preferences(); }
            catch (UnauthorizedAccessException) { return new Preferences(); }
        }

        public static bool IsEditorKey(Keys key)
        {
            return key == (Keys.Control | Keys.Z) || key == (Keys.Control | Keys.Y) || key == (Keys.Control | Keys.Shift | Keys.Z);
        }

        public string ValidationError()
        {
            var keys = new[] { Capture, Copy, Save, SelectAll };
            foreach (Keys key in keys)
            {
                Keys code = key & Keys.KeyCode;
                if (code == Keys.None || code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu ||
                    code == Keys.LWin || code == Keys.RWin || code == Keys.Tab || code == Keys.Escape || code == Keys.Enter ||
                    IsEditorKey(key))
                    return L.T("Выберите свободное сочетание. Esc, Tab, Enter, Ctrl+Z и Ctrl+Y используются редактором.");
                if ((key & Keys.Modifiers) == Keys.None && code != Keys.PrintScreen && (code < Keys.F1 || code > Keys.F24))
                    return L.T("Добавьте Ctrl, Alt или Shift либо выберите функциональную клавишу.");
            }
            for (int i = 0; i < keys.Length; i++)
                for (int j = i + 1; j < keys.Length; j++)
                    if (keys[i] == keys[j]) return L.T("Для каждого действия нужно своё сочетание.");
            if (QuickSave)
            {
                bool valid;
                try { valid = !string.IsNullOrWhiteSpace(SaveFolder) && Path.IsPathRooted(Environment.ExpandEnvironmentVariables(SaveFolder)); }
                catch (ArgumentException) { valid = false; }
                if (!valid) return L.T("Выберите папку для быстрого сохранения.");
            }
            return null;
        }

        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

        public static string KeyName(Keys key)
        {
            var name = "";
            if ((key & Keys.Control) != 0) name += "Ctrl+";
            if ((key & Keys.Alt) != 0) name += "Alt+";
            if ((key & Keys.Shift) != 0) name += "Shift+";
            return name + KeyCodeName(key & Keys.KeyCode);
        }

        static string KeyCodeName(Keys code)
        {
            if (code >= Keys.D0 && code <= Keys.D9) return ((int)(code - Keys.D0)).ToString();
            if (code >= Keys.NumPad0 && code <= Keys.NumPad9) return "Num " + (int)(code - Keys.NumPad0);
            switch (code)
            {
                case Keys.PrintScreen: return "Print Screen";
                case Keys.Prior: return "Page Up";
                case Keys.Next: return "Page Down";
                case Keys.Return: return "Enter";
                case Keys.Back: return "Backspace";
                case Keys.Space: return L.T("Пробел");
                case Keys.Capital: return "Caps Lock";
                case Keys.NumLock: return "Num Lock";
                case Keys.Scroll: return "Scroll Lock";
                case Keys.Multiply: return "Num *";
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Divide: return "Num /";
                case Keys.Decimal: return "Num .";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
            }
            string text = code.ToString();
            if (text.StartsWith("Oem", StringComparison.Ordinal))
            {
                // Show the character printed on the key, e.g. "/" instead of "OemQuestion".
                uint ch = MapVirtualKey((uint)code, 2) & 0x7FFF;
                if (ch >= 32) return char.ToUpperInvariant((char)ch).ToString();
            }
            return text;
        }

        public void Store(string path)
        {
            AtomicFile.Write(path, delegate(Stream output) { new XmlSerializer(typeof(Preferences)).Serialize(output, this); });
        }
    }

    internal static class AtomicFile
    {
        public static void Write(string path, Action<Stream> write)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            string staging = Path.Combine(folder, ".pscreen-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None)) write(stream);
                if (File.Exists(path)) File.Replace(staging, path, null);
                else File.Move(staging, path);
            }
            finally { if (File.Exists(staging)) File.Delete(staging); }
        }
    }

    internal static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        // Explorer keeps the on/off switch of Task Manager's "Startup apps" here.
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        public const string Argument = "/autostart";

        /// <summary>The path in a Run command such as "C:\Tools\PScreen.exe" /autostart.</summary>
        public static string CommandPath(string command)
        {
            command = (command ?? "").Trim();
            if (command.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = command.IndexOf('"', 1);
                return end > 0 ? command.Substring(1, end - 1) : command.Trim('"');
            }
            int space = command.IndexOf(" /", StringComparison.Ordinal);
            return space > 0 ? command.Substring(0, space) : command;
        }

        public static bool Enabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (key == null || !string.Equals(CommandPath(key.GetValue("PScreen") as string),
                        Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return false;
                // An odd first byte means the entry was switched off in Task Manager or Settings.
                using (var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var state = approved == null ? null : approved.GetValue("PScreen") as byte[];
                    return state == null || state.Length == 0 || (state[0] & 1) == 0;
                }
            }
        }

        public static void Set(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) key.SetValue("PScreen", "\"" + Application.ExecutablePath + "\" " + Argument, RegistryValueKind.String);
                else key.DeleteValue("PScreen", false);
            }
            using (var approved = Registry.CurrentUser.CreateSubKey(ApprovedKey))
            {
                // Mark the entry as switched on, the same way Task Manager does.
                if (enabled) approved.SetValue("PScreen", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                else approved.DeleteValue("PScreen", false);
            }
        }
    }

    internal static class WindowsCapture
    {
        /// <summary>
        /// Windows 11 can reserve Print Screen for its own Snipping Tool
        /// ("Use the Print screen key to open screen capture").
        /// </summary>
        public static bool SnippingOwnsPrintScreen
        {
            get
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard"))
                    {
                        object value = key == null ? null : key.GetValue("PrintScreenKeyForSnippingEnabled");
                        return value is int && (int)value == 1;
                    }
                }
                catch (System.Security.SecurityException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                catch (IOException) { return false; }
            }
        }
    }
}
