using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("克里姆林宫危机：冷战 简体中文汉化补丁")]
[assembly: AssemblyProduct("克里姆林宫危机：冷战 简体中文汉化补丁")]
[assembly: AssemblyVersion("1.2.21.0")]

// Startup and F5 only need two game markers and a Steam manifest.
// Installation, verification and restoration always validate the target again in manage.py.
internal static class SteamQuery
{
    private const string AppId = "1922740", GameName = "Crisis in the Kremlin Cold War", Exe = "CrisisInTheKremlin2.exe", Asset = "CrisisInTheKremlin2_Data/resources.assets";
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private const string Steam = @"Software\Valve\Steam";

    private static string RegistryRoot(Microsoft.Win32.RegistryHive hive, Microsoft.Win32.RegistryView view, string name)
    {
        try
        {
            using (var root = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view))
            using (var key = root.OpenSubKey(Steam))
                return key == null ? null : key.GetValue(name, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.Security.SecurityException) { return null; }
        catch (IOException) { return null; }
    }
    private static IEnumerable<string> Roots()
    {
        yield return RegistryRoot(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Default, "SteamPath");
        yield return RegistryRoot(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32, "InstallPath");
        yield return RegistryRoot(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, "InstallPath");
        foreach (string env in new [] {"ProgramFiles(x86)", "ProgramFiles"})
        {
            string root = Environment.GetEnvironmentVariable(env);
            if (!string.IsNullOrEmpty(root)) yield return Path.Combine(root,"Steam");
        }
    }
    private static string Read(string path)
    {
        try
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var input = new StreamReader(file, Encoding.UTF8, true))
                return input.ReadToEnd();
        }
        catch (FileNotFoundException) { return ""; }
        catch (DirectoryNotFoundException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }
    private static IEnumerable<string> Libraries(IEnumerable<string> roots)
    {
        var clients = new HashSet<string>(Paths);
        var seen = new HashSet<string>(Paths);
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var path = Path.GetFullPath(root);
            if (!clients.Add(path)) continue;
            if (seen.Add(path)) yield return path;
            string vdf = Read(Path.Combine(path,@"steamapps\libraryfolders.vdf"));
            foreach (Match line in Regex.Matches(vdf, @"(?im)^\s*""(?:path|[0-9]+)""\s*""([^""\r\n]+)""", RegexOptions.CultureInvariant))
            {
                string entry = line.Groups[1].Value.Replace(@"\\", @"\");
                if (!Regex.IsMatch(entry, @"^(?:[a-zA-Z]:[\\/]|[\\/]{2}[^\\/]+[\\/][^\\/]+)")) continue;
                string lib = Path.GetFullPath(entry);
                if (seen.Add(lib)) yield return lib;
            }
        }
    }
    private static string Manifest(string apps, out string build)
    {
        build = "unknown";
        string data = Read(Path.Combine(apps, "appmanifest_" + AppId + ".acf"));
        if (!Regex.IsMatch(data, "(?i)\"appid\"\\s*\"" + AppId + "\"", RegexOptions.CultureInvariant)) return null;
        string name = Regex.Match(data, @"(?i)""installdir""\s*""([^""\r\n]+)""", RegexOptions.CultureInvariant).Groups[1].Value;
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.EndsWith(".") || name.EndsWith(" ")) return null;
        Match id = Regex.Match(data, @"(?i)""buildid""\s*""([1-9][0-9]*)""", RegexOptions.CultureInvariant);
        if (id.Success) build = id.Groups[1].Value;
        return Path.Combine(apps, "common", name);
    }
    private static bool Valid(string folder)
    {
        if (folder == null) return false;
        // Older Framework builds return false instead of a path error above MAX_PATH.
        if (folder.Length + Math.Max(Asset.Length, Exe.Length) >= 258) throw new PathTooLongException();
        return File.Exists(Path.Combine(folder, Exe)) && File.Exists(Path.Combine(folder, Asset));
    }
    private static string Find(IEnumerable<string> roots, out string build)
    {
        var fallback = new List<string>();
        foreach (string lib in Libraries(roots))
        {
            var apps = Path.Combine(lib,"steamapps");
            var active = Manifest(apps, out build);
            if (Valid(active)) return active;
            fallback.Add(Path.Combine(apps,"common",GameName));
        }
        build = "unknown";
        foreach (var folder in fallback) if (Valid(folder)) return folder;
        throw new InvalidOperationException("未找到游戏。请先在 Steam 安装，或点击「选择目录」指定游戏文件夹。");
    }
    internal static string Query(string action, string selected, IEnumerable<string> roots)
    {
        string folder, build;
        if (selected == null)
            folder = Find(roots, out build);
        else
        {
            if (selected.Length == 0 || selected.StartsWith(@"\\?\") || selected.StartsWith(@"\\.\")) return null;
            var absolute = Path.GetFullPath(selected);
            folder = absolute.Length > Path.GetPathRoot(absolute).Length ? absolute.TrimEnd('\\') : absolute;
            if (!Valid(folder)) throw new InvalidOperationException("所选目录中没有找到本游戏。请在 Steam 的「管理 → 浏览本地文件」中查看游戏目录。");
            var common = Directory.GetParent(folder);
            build = "unknown";
            if (common != null && common.Parent != null)
            {
                string registered = Manifest(common.Parent.FullName,out build);
                if (!Paths.Equals(registered,folder)) build = "unknown";
            }
        }
        // Use the existing Python resolver for junctions, symlinks and short aliases.
        if (folder.IndexOf('~') >= 0) return null;
        for (var part = new DirectoryInfo(folder); part != null; part = part.Parent)
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0) return null;
        if (action == "build") return build;
        return action == "locate" ? folder : folder + "\t" + build;
    }
    // Returning null delegates unusual filesystem cases to the original implementation.
    public static string TryQuery(string action, string selected)
    {
        try { return Query(action, selected, Roots()); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.Security.SecurityException) { return null; }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }
}

internal sealed class Payload : IDisposable
{
    private string folder;

    private bool hasAll;
    private void Prepare(bool installing)
    {
        if (folder != null && (!installing || hasAll)) return;
        var staging = Path.Combine(Path.GetTempPath(), "SteamZhCN-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            bool complete = Extract(staging, installing);
            string previous = folder;
            folder = staging;
            hasAll = complete;
            RemoveTemp(previous);
        }
        catch
        {
            RemoveTemp(staging);
            throw;
        }
    }

    private static bool Extract(string folder, bool installing)
    {
        using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream("patch.zip"))
        using (ZipArchive archive = new ZipArchive(source, ZipArchiveMode.Read))
        {
            string prefix = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            bool complete = true;
            byte[] buffer = new byte[65536];
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string path = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("安装文件路径无效，请重新下载安装程序。");
                if (entry.Name.Length == 0) continue;
                // Only building the Mao translation uses third-party Python packages.
                if (!installing && entry.FullName.StartsWith("runtime/Lib/site-packages/",StringComparison.Ordinal))
                {
                    complete = false;
                    continue;
                }
                string parent = Path.GetDirectoryName(path);
                if (directories.Add(parent)) Directory.CreateDirectory(parent);
                using (Stream input = entry.Open())
                using (FileStream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                {
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, n);
                }
            }
            return complete;
        }
    }

    // The only variable argument is a validated Windows directory. Escape terminal slashes
    // as required by the Windows command-line parser when the directory is a drive root.
    private static string QuotePath(string path)
    {
        if (path.Contains("\"")) throw new ArgumentException("游戏路径无效。");
        string plain = path.TrimEnd('\\');
        return "\"" + plain + new string('\\', (path.Length - plain.Length) * 2) + "\"";
    }

    public string Run(string action, string game, Action<string> report)
    {
        // Resolve relative arguments before the child changes its working directory.
        if (game != null && !Regex.IsMatch(game, @"^(?:[A-Za-z]:[\\/]|[\\/]{2})"))
            game = Path.GetFullPath(game);
        if (action == "inspect" || action == "locate" || action == "build")
        {
            string fast = SteamQuery.TryQuery(action, game);
            if (fast != null)
            {
                if (report != null) report(fast);
                return fast;
            }
        }
        Prepare(action == "install");
        var info = new ProcessStartInfo(Path.Combine(folder, "runtime", "python.exe"));
        info.WorkingDirectory = folder;
        info.Arguments = "-B -u -X utf8 manage.py " + action;
        if (game != null) info.Arguments += " --game-dir " + QuotePath(game);
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = info.RedirectStandardError = info.RedirectStandardOutput = true;
        info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        using (var proc = new Process { StartInfo = info })
        {
            proc.Start();
            proc.StandardInput.Close();
            Task<string> errors = proc.StandardError.ReadToEndAsync();
            string line, last = "";
            while ((line = proc.StandardOutput.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                last = line;
                if (report != null) report(line);
            }
            proc.WaitForExit();
            string error = errors.GetAwaiter().GetResult().Trim();
            if (proc.ExitCode != 0)
                throw new InvalidOperationException(error.Length > 0 ? error :
                    (last.Length > 0 ? last : "操作没有完成。请关闭游戏后重试。"));
            return last;
        }
    }

    private static void RemoveTemp(string folder)
    {
        if (folder == null) return;
        try { Directory.Delete(folder, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose() { RemoveTemp(folder); }
}

// Draw surfaces only. Buttons, fields, keyboard traversal and accessible roles stay native.
internal static class Surface
{
    public static readonly bool Contrast = SystemInformation.HighContrast;
    private static bool IsDark()
    {
        try
        {
            return object.Equals(Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1), 0);
        }
        catch (UnauthorizedAccessException) { return false; }
        catch (System.Security.SecurityException) { return false; }
        catch (IOException) { return false; }
    }
    public static readonly bool Dark = !Contrast && IsDark();
    public static Color Tone(int light, int dark, Color contrast)
    {
        return Contrast ? contrast : Color.FromArgb((Dark ? dark : light) | unchecked((int)0xff000000));
    }
    public static readonly Color Page = Tone(0xf3f4f8, 0x19191c, SystemColors.Window);
    public static readonly Color Panel = Tone(0xffffff, 0x262629, SystemColors.Window);
    public static readonly Color Field = Tone(0xf1f2f6, 0x36363a, SystemColors.Control);
    public static readonly Color Ink = Tone(0x1d1d20, 0xf5f5f7, SystemColors.WindowText);
    public static readonly Color Secondary = Tone(0x5e6069, 0xbdbdc6, SystemColors.WindowText);
    public static readonly Color Line = Tone(0xdddfe5, 0x444449, SystemColors.WindowText);
    public static readonly Color Link = Tone(0x075ec8, 0x73baff, SystemColors.HotTrack);
    public static GraphicsPath Rounded(float x, float y, float w, float h, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(w, h));
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x+w-d, y, d, d, 270, 90);
        path.AddArc(x+w-d, y+h-d, d, d, 0, 90);
        path.AddArc(x, y+h-d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class ActionButton : Button
{
    public Color Ink;
    public bool Primary, Quiet, Disclosure, Expanded;
    private bool hot, down;
    public ActionButton()
    {
        FlatStyle = Surface.Contrast ? FlatStyle.System : FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        UseMnemonic = false;
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleName = Text; }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = down = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { down = true; Invalidate(); } base.OnKeyDown(e); }
    protected override void OnKeyUp(KeyEventArgs e) { down = false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnLostFocus(EventArgs e) { down = false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Surface.Contrast) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = g.DpiX / 96f;
        var fill = Primary ? Ink : Quiet ? BackColor : Surface.Tone(0xe5e7ee, 0x414147, SystemColors.Control);
        if (!Enabled && !Quiet) fill = Surface.Tone(0xe6e7ec, 0x39393e, SystemColors.Control);
        else if (Enabled && (down || hot))
            fill = Primary ? ControlPaint.Dark(Ink, down ? .35f : .12f)
                : down ? Surface.Tone(0xced4de, 0x57575e, SystemColors.Control)
                       : Surface.Tone(0xdce2ec, 0x4c4c53, SystemColors.Control);
        var fg = Enabled ? (Primary ? Color.White : Ink) : Surface.Secondary;
        using (var shape = Surface.Rounded(3*s, 3*s, Width-6*s, Height-6*s, Height/2f))
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
        var label = ClientRectangle;
        if (Disclosure)
        {
            using (var pen = new Pen(fg, 1.8f*s))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float x = 17*s, y = Height/2f, d = 4*s;
                g.DrawLines(pen, Expanded ?
                    new [] { new PointF(x-d,y-d/2),new PointF(x,y+d/2),new PointF(x+d,y-d/2) } :
                    new [] { new PointF(x-d/2,y-d),new PointF(x+d/2,y),new PointF(x-d/2,y+d) });
            }
            label.X += (int)(16*s);
            label.Width -= (int)(16*s);
        }
        TextRenderer.DrawText(g, Text, Font, label, fg, TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues)
            using (var ring = Surface.Rounded(s, s, Width-2*s, Height-2*s, Height/2f))
            using (var pen = new Pen(Surface.Link, 2*s)) g.DrawPath(pen, ring);
    }
}


internal sealed class Installer : Form
{
    private const string GameName = "克里姆林宫危机：冷战";
    private const string Patch = "v1.2.21";
    private const string Target = "支持游戏 1.2.5.6 – 1.2.5.9";
    private static readonly string[] Builds = { "27532544", "26995703", "26977018", "26955082", "26891377", "26243566" };
    private static readonly Color Accent = Color.FromArgb(54,87,144);
    private static readonly Color Night = Color.FromArgb(25,40,68);
    private static readonly Color Sun = Color.FromArgb(246,197,120);
    private static readonly Color Ink = Surface.Ink;
    private static readonly Color Muted = Surface.Secondary;
    private static readonly Color Paper = Surface.Panel;
    private readonly Payload payload;
    private readonly TextBox path = new TextBox(), journal = new TextBox();
    private readonly Label folderTitle, heading, version, edition, status, state, build;
    private readonly ActionButton browse, scan, install, verify, restore, details, copy;
    private readonly ProgressBar progress = new ProgressBar();
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 18000, InitialDelay = 350 };
    private readonly System.Collections.Generic.Queue<string> history = new System.Collections.Generic.Queue<string>();
    private readonly float scale;
    private bool busy, expanded, ready;
    private readonly Timer flushLog = new Timer { Interval = 100 };
    private string game;
    private int Px(int value) { return (int)Math.Round(value * scale); }
    private Font Type(float size, bool bold)
    {
        return new Font("Microsoft YaHei UI", size * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }
    private Label Caption(string text, float size, Color fg, Color bg, bool bold)
    {
        var label = new Label { Text = text, ForeColor = fg, BackColor = bg, Font = Type(size, bold),
            AutoSize = false, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        Controls.Add(label);
        return label;
    }
    private ActionButton ButtonFor(string text, Color ink, bool primary, bool quiet, int order)
    {
        var button = new ActionButton { Text = text, Ink = ink, ForeColor = ink, Primary = primary, Quiet = quiet,
            BackColor = Paper, Font = Type(primary ? 15f : 14f, primary), TabIndex = order, AccessibleName = text };
        Controls.Add(button);
        return button;
    }

    public Installer(Payload payload)
    {
        this.payload = payload;
        AutoScaleMode = AutoScaleMode.None;
        Text = GameName + " · 汉化补丁";
        BackColor = Surface.Page;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        ShowIcon = false;
        using (var g = CreateGraphics()) scale = Math.Max(1f,g.DpiX / 96f);
        SuspendLayout();
        Font = Type(14, false);
        ClientSize = new Size(Px(668), Px(436));
        MinimumSize = SizeFromClientSize(new Size(Px(542),Px(422)));
        edition = Caption("简体中文汉化  " + Patch, 13.5f, Muted, BackColor, false);
        heading = Caption(GameName, 24f, Ink, BackColor, true);
        version = Caption(Target, 13.5f, Muted, BackColor, false);
        folderTitle = Caption("Steam 游戏目录", 15f, Ink, Paper, true);
        build = Caption("", 13f, Muted, Paper, false);
        build.TextAlign = ContentAlignment.MiddleRight;
        path.ReadOnly = true;
        path.BackColor = Surface.Field;
        path.ForeColor = Surface.Contrast ? SystemColors.ControlText : Ink;
        path.BorderStyle = BorderStyle.None;
        path.Font = Type(14f,false);
        path.AccessibleName = "Steam 游戏目录，支持拖入文件夹或按 Ctrl+V 粘贴路径";
        path.TabIndex = 0;
        path.Enter += delegate { Invalidate(); if (game != null) { path.Text = game; path.SelectAll(); } };
        path.LostFocus += delegate { Invalidate(); DisplayPath(); };
        path.SizeChanged += delegate { if (ready) DisplayPath(); };
        Controls.Add(path);
        browse = ButtonFor("选择目录…", Ink, false, false, 1);
        var tint = Surface.Contrast ? Ink : Surface.Dark ? Color.FromArgb(159,199,255) : Accent;
        scan = ButtonFor("重新检测", tint, false, true, 2);
        tip.SetToolTip(scan, "重新查找 Steam 游戏目录 (F5)");
        state = Caption("", 17f, Ink, Paper, true);
        status = Caption("", 14f, Muted, Paper, false);
        status.TextAlign = ContentAlignment.TopLeft;
        progress.Style = ProgressBarStyle.Marquee;
        progress.MarqueeAnimationSpeed = 28;
        progress.AccessibleName = "操作进行中";
        Controls.Add(progress);
        install = ButtonFor("安装汉化", Surface.Contrast ? Ink : Accent, true, false, 3);
        verify = ButtonFor("核验汉化", Ink, false, false, 4);
        restore = ButtonFor("还原原版", Muted, false, true, 5);
        install.BackColor = verify.BackColor = restore.BackColor = BackColor;
        details = ButtonFor("操作记录", Muted, false, true, 6);
        details.Disclosure = true;
        copy = ButtonFor("复制记录", tint, false, true, 7);
        tip.SetToolTip(details, "展开或收起本次操作记录 (Esc 收起)");
        tip.SetToolTip(install, "安装后自动核验汉化文件");
        tip.SetToolTip(restore, "还原本补丁修改的文件和设置");
        journal.Multiline = true;
        journal.ReadOnly = true;
        journal.ScrollBars = ScrollBars.Vertical;
        journal.Font = Type(13f,false);
        journal.ForeColor = Ink;
        journal.BackColor = Paper;
        journal.BorderStyle = BorderStyle.None;
        journal.AccessibleName = "本次操作记录";
        journal.TabIndex = 8;
        Controls.Add(journal);
        journal.Visible = copy.Visible = false;
        browse.Click += async delegate { await ChooseFolder(); };
        scan.Click += async delegate { await Detect(null); };
        verify.Click += async delegate { await Apply("verify"); };
        restore.Click += async delegate {
            if (!busy && game != null && MessageBox.Show(this, "还原本补丁修改的文件和设置？\n\n" + game,
                "还原原版",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                await Apply("restore");
        };
        install.Click += async delegate { await Apply("install"); };
        details.Click += delegate { ToggleDetails(); };
        copy.Click += delegate {
            if (flushLog.Enabled) { flushLog.Stop(); RefreshLog(); }
            try { if (journal.TextLength > 0) { Clipboard.SetText(journal.Text); copy.Text = "已复制"; } }
            catch (System.Runtime.InteropServices.ExternalException) { journal.Focus(); journal.SelectAll(); copy.Text = "请按 Ctrl+C"; }
        };
        KeyPreview = true;
        KeyDown += async delegate(object sender, KeyEventArgs e) {
            if (expanded && e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                ToggleDetails();
                details.Focus();
                return;
            }
            if (busy) return;
            if (e.KeyCode == Keys.F5) { e.SuppressKeyPress = true; await Detect(null); }
            else if (e.Control && e.KeyCode == Keys.V && !journal.Focused)
            {
                e.SuppressKeyPress = true;
                try
                {
                    string chosen = Clipboard.GetText().Trim().Trim('"');
                    if (chosen.Length > 0 && chosen.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(chosen))
                        await Detect(chosen);
                    else MessageBox.Show(this,"请复制一个完整的游戏目录路径后重试。",Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
                }
                catch (System.Runtime.InteropServices.ExternalException) { SetState("剪贴板不可用","请使用「选择目录」指定文件夹。",2); }
            }
        };
        AllowDrop = true;
        DragEnter += delegate(object sender, DragEventArgs e) {
            e.Effect = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        };
        DragDrop += async delegate(object sender, DragEventArgs e) {
            var items = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (busy) return;
            if (items != null && items.Length == 1) await Detect(items[0]);
            else MessageBox.Show(this,"一次请拖入一个游戏目录。",Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
        };
        SetBusy(true);
        Shown += async delegate { await Detect(null); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (busy && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                status.Text = "当前操作尚未结束，请稍候再关闭窗口。";
            }
        };
        flushLog.Tick += delegate { flushLog.Stop(); if (expanded) RefreshLog(); };
        ready = true;
        ResumeLayout(true);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Surface.Dark)
        {
            // DWMWA_USE_IMMERSIVE_DARK_MODE is ignored on older Windows versions.
            int enabled = 1;
            DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tip.Dispose(); flushLog.Dispose(); }
        base.Dispose(disposing);
    }

    private void Place(Control c, int x, int y, int width, int height)
    {
        c.SetBounds(Px(x),Px(y + TopInset),Px(width),Px(height));
    }
    private int WidthUnits { get { return (int)Math.Round(ClientSize.Width / scale); } }
    private int HeightUnits { get { return (int)Math.Round(ClientSize.Height / scale); } }
    private int Footer { get { return HeightUnits - 68 - 2 * TopInset; } }
    private int TopInset { get { return expanded ? 0 : Math.Max(0, (HeightUnits - 470) / 2); } }
    private int DisclosureTop { get { return expanded ? 298 : Footer - 57; } }
    private int Inset { get { return Math.Max(24, (WidthUnits - 860) / 2); } }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!ready || WindowState == FormWindowState.Minimized) return;
        int x = Inset, r = WidthUnits - x, w = r - x;
        int y = DisclosureTop;
        Place(heading,x+94,21,w-94,41);
        Place(edition,x+95,63,148,25);
        Place(version,x+247,63,w-247,25);
        Place(folderTitle,x+19,121,150,29);
        Place(build,x+170,121,w-190,29);
        Place(path,x+32,168,w-262,24);
        Place(browse,r-213,156,113,46);
        Place(scan,r-100,156,93,46);
        Place(state,x+66,225,w-(busy ? 218 : 86),30);
        Place(status,x+66,254,w-87,y-257);
        Place(progress,r-138,235,118,9);
        Place(details,x+12,y,112,42);
        if (expanded)
        {
            Place(copy,r-129,y,121,44);
            Place(journal,x+21,y+49,w-42,Footer-y-77);
        }
        Place(restore,x-3,Footer,102,46);
        Place(verify,r-260,Footer,116,46);
        Place(install,r-141,Footer,144,46);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!ready || WindowState == FormWindowState.Minimized) return;
        var g = e.Graphics;
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(0, TopInset);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = Inset, w = WidthUnits - 2*x;
        using (var card = Surface.Rounded(x,110,w,Footer-122,19))
        using (var field = Surface.Rounded(x+19,159,w-239,40,10))
        using (var paper = new SolidBrush(Surface.Panel))
        using (var gray = new SolidBrush(Surface.Field))
        using (var line = new Pen(Surface.Line,1f / scale))
        {
            g.FillPath(paper,card);
            g.DrawPath(line,card);
            g.FillPath(gray,field);
            if (path.Focused || Surface.Contrast)
                using (var focus = new Pen(path.Focused ? Surface.Link : Surface.Line, 2))
                    g.DrawPath(focus,field);
            g.DrawLine(line,x+20,215,x+w-20,215);
            g.DrawLine(line,x+20,DisclosureTop-2,x+w-20,DisclosureTop-2);
        }
        var save = g.Save();
        g.TranslateTransform(x,20);
        // Keep each game's illustration as a compact identifier beside the title.
        using (var tile = Surface.Rounded(0,0,76,76,17))
        using (var ground = new SolidBrush(Night))
        {
            g.FillPath(ground,tile);
            g.SetClip(tile, CombineMode.Intersect);
            PaintScenery(g);
        }
        g.Restore(save);
        DrawStatus(g,x+37,247);
    }

    private int stateKind;
    private void DrawStatus(Graphics g, int x, int y)
    {
        var ink = state.ForeColor;
        using (var wash = new SolidBrush(Color.FromArgb(Surface.Dark ? 33 : 20, ink)))
        using (var mark = new Pen(ink,2.3f))
        {
            mark.StartCap = mark.EndCap = LineCap.Round;
            mark.LineJoin = LineJoin.Round;
            if (!Surface.Contrast) g.FillEllipse(wash,x-18,y-18,36,36);
            if (stateKind == 1)
                g.DrawLines(mark,new [] {new Point(x-7,y), new Point(x-2,y+5), new Point(x+8,y-6)});
            else if (stateKind == 2)
            {
                g.DrawLine(mark,x,y-7,x,y+1);
                g.DrawLine(mark,x,y+6,x,y+6.3f);
            }
            else g.DrawArc(mark, x-8,y-8,16,16, -80, 265);
        }
    }


    private void PaintScenery(Graphics g)
    {
        using (var sky = new LinearGradientBrush(new Rectangle(0,0,76,76), Color.FromArgb(23,41,102), Color.FromArgb(146,183,241), 78f))
        using (var highlight = new SolidBrush(Sun))
        using (var mid = new SolidBrush(Color.FromArgb(54,82,135)))
        using (var front = new SolidBrush(Color.FromArgb(17,31,74)))
        {
            g.FillRectangle(sky,0,0,76,76);
            g.FillEllipse(highlight,38,10,29,29);
            // Clock tower and crenellations at dusk
            g.FillRectangle(mid,0,47,76,30);
            for(int i=0;i<11;i++) g.FillRectangle(mid,i*7,43,4,5);
            for(int i=0;i<3;i++)
            {
                int x=7+25*i, y=i==1 ? 35 : 51;
                g.FillRectangle(front,x-9,y,18,37);
                g.FillPolygon(front,new[] {new Point(x-11,y+1),new Point(x,y-25),new Point(x+11,y+1)});
                g.FillRectangle(front,x-1,y-30,2,7);
                g.FillEllipse(highlight,x-5,y-33,3,3);
                if(i==1)
                {
                    g.FillEllipse(highlight,x-6,y+4,12,12);
                    using (var needle = new Pen(Night,1.5f))
                        g.DrawLines(needle,new [] {new Point(x,y+6),new Point(x,y+10),new Point(x+3,y+12)});
                }
                g.FillRectangle(mid,x-3,y+20,6,12);
            }
            g.FillRectangle(front,0,66,76,12);
        }
    }

    // Keep the drive and game name visible. Focus exposes the verbatim, selectable path.
    private void DisplayPath()
    {
        if (game == null) return;
        var shown = game;
        if (!path.Focused && MeasurePath(game) > path.ClientSize.Width)
        {
            var root = Path.GetPathRoot(game);
            var leaf = Path.GetFileName(game.TrimEnd('\\'));
            var prefix = root + "…\\";
            shown = prefix + leaf;
            // A very long final component gets one ellipsis, never two adjacent ones.
            while (leaf.Length > 2 && MeasurePath(shown) > path.ClientSize.Width)
            {
                leaf = leaf.Substring(char.IsSurrogatePair(leaf,0) ? 2 : 1);
                shown = root + "…" + leaf;
            }
        }
        if (path.Text != shown) path.Text = shown;
        path.AccessibleDescription = game;
    }
    private int MeasurePath(string name)
    {
        return TextRenderer.MeasureText(name,path.Font,Size.Empty,TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
    }
    private void ToggleDetails()
    {
        expanded = !expanded;
        int y = Height;
        var working = Screen.FromControl(this).WorkingArea;
        if (WindowState == FormWindowState.Normal && expanded)
        {
            Height = Math.Min(working.Height, Math.Max(Height, SizeFromClientSize(new Size(Px(542),Px(594))).Height));
            if (Bottom > working.Bottom) Top = Math.Max(working.Top,working.Bottom-Height);
        }
        MinimumSize = SizeFromClientSize(new Size(Px(542),Px(expanded ? 502 : 422)));
        if (expanded) compactHeight = WindowState == FormWindowState.Normal ? y : 0;
        else if (WindowState == FormWindowState.Normal && compactHeight > 0) Height = compactHeight;
        details.Text = expanded ? "收起记录" : "操作记录";
        details.Expanded = expanded;
        journal.Visible = copy.Visible = expanded;
        PerformLayout();
        if (expanded) RefreshLog();
    }
    private int compactHeight;
    private void RefreshLog()
    {
        journal.Text = string.Join(Environment.NewLine,history.ToArray());
        journal.SelectionStart = journal.TextLength;
        journal.ScrollToCaret();
        copy.Text = "复制记录";
    }
    private void Log(string line)
    {
        if (history.Count >= 150) history.Dequeue();
        history.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "   " + line);
        if (expanded && !flushLog.Enabled) flushLog.Start();
    }
    private void SetState(string title, string message, int kind)
    {
        stateKind = kind;
        state.Text = title;
        state.ForeColor = kind == 1 ? Surface.Tone(0x116448, 0x74e3b3, Ink) :
            kind == 2 ? Surface.Tone(0x914508, 0xffc276, Ink) : Ink;
        status.Text = message;
        tip.SetToolTip(status,message);
        Log(title + "   " + message);
        Invalidate();
    }
    private void SetBusy(bool active)
    {
        busy = active;
        install.Enabled = restore.Enabled = verify.Enabled = !active && game != null;
        browse.Enabled = scan.Enabled = !active;
        // With no Steam directory, choosing one is the only way to proceed.
        browse.Primary = !active && game == null;
        browse.Ink = browse.Primary && !Surface.Contrast ? Accent : Ink;
        browse.Invalidate();
        progress.Visible = active;
        if (ready) PerformLayout();
        if (!active && expanded) { flushLog.Stop(); RefreshLog(); }
    }
    private async Task Detect(string selected)
    {
        game = null;
        path.AccessibleDescription = null;
        SetBusy(true);
        build.Text = "";
        path.Text = "正在查找游戏目录…";
        tip.SetToolTip(path,null);
        SetState("正在检测","正在检查游戏目录和 Steam 构建号。",0);
        try
        {
            string[] found = await Task.Run(delegate {
                return payload.Run("inspect",selected,null).Split('\t');
            });
            if (found.Length != 2 || string.IsNullOrWhiteSpace(found[0])) throw new InvalidDataException("无法识别游戏目录。");
            game = found[0];
            DisplayPath();
            tip.SetToolTip(path,game);
            Log(game);
            string local = found[1];
            build.Text = local == "unknown" ? "本机构建号未知" : "本机构建 " + local;
            Log(build.Text);
            if (local == "unknown") SetState("已找到游戏，构建号未知","安装前会检查游戏文件。已有汉化可先点「核验汉化」。",2);
            else if (Array.IndexOf(Builds,local) < 0) SetState("游戏版本与适配版本不同","安装前会核对文件，请留意兼容性提示。",2);
            else SetState("游戏版本匹配","请先退出游戏，再安装汉化。已安装过可直接核验。",1);
        }
        catch (Exception ex)
        {
            path.Text = "拖入文件夹或按 Ctrl+V 粘贴路径";
            SetState("请选择游戏目录", ex.Message.StartsWith("未找到游戏。",StringComparison.Ordinal)
                ? "未找到游戏。请先在 Steam 安装，或点「选择目录」指定位置。" : ex.Message, 2);
        }
        finally
        {
            SetBusy(false);
            if (path.Focused) browse.Focus();
            DisplayPath();
        }
    }
    private async Task ChooseFolder()
    {
        using (var dialog = new FolderBrowserDialog { Description = "选择包含游戏主程序的目录", ShowNewFolderButton = false })
        {
            if (game != null) dialog.SelectedPath = game;
            if (dialog.ShowDialog(this) == DialogResult.OK) await Detect(dialog.SelectedPath);
        }
    }
    private async Task Apply(string action)
    {
        if (busy || game == null) return;
        SetBusy(true);
        SetState(action == "install" ? "正在安装汉化" : action == "verify" ? "正在核验汉化" : "正在还原原版",
            "请等待操作完成后再关闭此窗口。",0);
        var updates = new Progress<string>(delegate(string line) {
            Log(line);
            if (busy) { status.Text = line; tip.SetToolTip(status,line); }
        });
        try
        {
            string languageHint = null;
            await Task.Run(delegate {
                Action<string> report = delegate(string line) {
                    if (line.StartsWith("成就卡仍显示外文时",StringComparison.Ordinal)) languageHint = line;
                    ((IProgress<string>)updates).Report(line);
                };
                payload.Run(action,game,report);
                if (action == "install")
                {
                    report("安装完成，正在核验汉化文件…");
                    payload.Run("verify",game,report);
                }
            });
            string message = action == "install" ? "现在可从 Steam 启动游戏。" : action == "verify" ? "核验通过，汉化文件完整。" : "已还原本补丁修改的文件和设置。";
            SetState(action == "install" ? "安装并核验完成" : action == "verify" ? "核验完成" : "还原完成",message,1);
            if (languageHint != null) MessageBox.Show(this,languageHint,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
        catch (Exception ex) { SetState("操作未完成",ex.Message,2); }
        finally { SetBusy(false); }
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        using (var payload = new Payload())
        {
            if (args.Length > 0)
            {
                try
                {
                    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                    Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
                    string action = args[0].TrimStart('-');
                    if (action != "inspect" && action != "locate" && action != "build" && action != "install" && action != "verify" && action != "restore")
                        throw new ArgumentException("可用操作：--inspect、--locate、--build、--install、--verify、--restore [游戏目录]");
                    if (args.Length > 2) throw new ArgumentException("最多可指定一个游戏目录。");
                    string selected = args.Length == 2 ? args[1] : null;
                    payload.Run(action,selected,Console.WriteLine);
                    if (action == "install") payload.Run("verify",selected,Console.WriteLine);
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Installer(payload));
            return 0;
        }
    }
}
