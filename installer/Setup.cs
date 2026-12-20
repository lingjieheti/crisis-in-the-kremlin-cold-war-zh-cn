using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("克里姆林宫危机：冷战 简体中文汉化补丁")]
[assembly: AssemblyProduct("克里姆林宫危机：冷战 简体中文汉化补丁")]
[assembly: AssemblyVersion("1.2.20.0")]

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

// System-DPI-aware layout. Native controls stay keyboard and screen reader accessible.
internal sealed class ActionButton : Button
{
    public Color Ink;
    public bool Primary, Quiet;
    private bool hot, down;
    public ActionButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        UseMnemonic = false;
        BackColor = Color.White;
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = down = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = g.DpiX / 96f;
        var fill = Primary ? Ink : BackColor;
        if (!Enabled) fill = Primary ? Color.FromArgb(226,231,236) : BackColor;
        else if (down || hot || Focused)
            fill = Primary ? ControlPaint.Dark(Ink, down ? .32f : .12f) : Color.FromArgb(237,241,245);
        var line = Quiet || Primary ? fill : Color.FromArgb(206,215,224);
        var fg = Enabled ? (Primary ? Color.White : Ink) : Color.FromArgb(111,124,137);
        using (var shape = new System.Drawing.Drawing2D.GraphicsPath())
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(line, Math.Max(1f, s)))
        {
            float d = 16 * s, x = Width - d - s, y = Height - d - s;
            shape.AddArc(s, s, d, d, 180, 90); shape.AddArc(x, s, d, d, 270, 90);
            shape.AddArc(x, y, d, d, 0, 90); shape.AddArc(s, y, d, d, 90, 90);
            shape.CloseFigure(); g.FillPath(brush, shape); g.DrawPath(pen, shape);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5,-5), fg, fill);
    }
}

internal sealed class Installer : Form
{
    private const string GameName = "克里姆林宫危机：冷战";
    private const string Patch = "v1.2.20";
    private const string Target = "支持游戏 1.2.5.6 – 1.2.5.8";
    private static readonly string[] Builds = { "27532544", "26995703", "26977018", "26955082", "26891377", "26243566" };
    private static readonly Color Accent = Color.FromArgb(54,87,144);
    private static readonly Color Night = Color.FromArgb(25,40,68);
    private static readonly Color Sun = Color.FromArgb(246,197,120);
    private static readonly Color Ink = Color.FromArgb(27,42,57);
    private static readonly Color Muted = Color.FromArgb(80,99,117);
    private static readonly Color Paper = Color.FromArgb(244,247,250);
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
            Font = Type(primary ? 15f : 14f, primary), TabIndex = order, AccessibleName = text };
        Controls.Add(button);
        return button;
    }

    public Installer(Payload payload)
    {
        this.payload = payload;
        AutoScaleMode = AutoScaleMode.None;
        Text = GameName + " · 汉化补丁";
        BackColor = Color.White;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        ShowIcon = false;
        using (var g = CreateGraphics()) scale = Math.Max(1f,g.DpiX / 96f);
        SuspendLayout();
        Font = Type(14, false);
        ClientSize = new Size(Px(694), Px(452));
        MinimumSize = SizeFromClientSize(new Size(Px(568),Px(438)));
        edition = Caption("简体中文汉化   /   " + Patch, 13f, Sun, Night, true);
        heading = Caption(GameName, 26f, Color.White, Night, true);
        version = Caption(Target, 13f, Color.FromArgb(218,230,238), Night, false);
        folderTitle = Caption("Steam 游戏目录", 15f, Ink, Color.White, true);
        build = Caption("", 13f, Muted, Color.White, false);
        build.TextAlign = ContentAlignment.MiddleRight;
        path.ReadOnly = true;
        path.BackColor = Paper;
        path.ForeColor = Ink;
        path.BorderStyle = BorderStyle.None;
        path.Font = Type(14f,false);
        path.AccessibleName = "Steam 游戏目录，支持拖入文件夹或按 Ctrl+V 粘贴路径";
        path.TabIndex = 0;
        path.Enter += delegate { if (game != null) { path.Text = game; path.SelectAll(); } };
        path.LostFocus += delegate { DisplayPath(); };
        path.SizeChanged += delegate { if (ready) DisplayPath(); };
        Controls.Add(path);
        browse = ButtonFor("选择目录…", Ink, false, false, 1);
        scan = ButtonFor("重新检测", Accent, false, true, 2);
        tip.SetToolTip(scan, "重新查找 Steam 游戏目录 (F5)");
        state = Caption("", 16f, Ink, Paper, true);
        status = Caption("", 14f, Muted, Paper, false);
        status.TextAlign = ContentAlignment.TopLeft;
        progress.Style = ProgressBarStyle.Marquee;
        progress.MarqueeAnimationSpeed = 28;
        progress.AccessibleName = "操作进行中";
        Controls.Add(progress);
        install = ButtonFor("安装汉化", Accent, true, false, 3);
        verify = ButtonFor("核验汉化", Ink, false, false, 4);
        restore = ButtonFor("还原原版", Color.FromArgb(154,60,44), false, true, 5);
        details = ButtonFor("操作记录", Muted, false, true, 6);
        copy = ButtonFor("复制记录", Accent, false, true, 8);
        journal.Multiline = true;
        journal.ReadOnly = true;
        journal.ScrollBars = ScrollBars.Vertical;
        journal.Font = Type(13f,false);
        journal.ForeColor = Ink;
        journal.BackColor = Color.White;
        journal.BorderStyle = BorderStyle.None;
        journal.AccessibleName = "本次操作记录";
        journal.TabIndex = 7;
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tip.Dispose(); flushLog.Dispose(); }
        base.Dispose(disposing);
    }

    private void Place(Control c, int x, int y, int width, int height)
    {
        c.SetBounds(Px(x),Px(y),Px(width),Px(height));
    }
    private int WidthUnits { get { return (int)Math.Round(ClientSize.Width / scale); } }
    private int HeightUnits { get { return (int)Math.Round(ClientSize.Height / scale); } }
    private int Footer { get { return HeightUnits - 69; } }
    private int InfoBottom { get { return expanded ? 346 : Footer - 22; } }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!ready) return;
        int w = WidthUnits, row = Footer;
        Place(edition,30,16,248,22); Place(heading,29,40,300,40); Place(version,30,83,303,23);
        Place(folderTitle,30,141,166,27);
        Place(build,198,141,w-228,27);
        Place(path,43,186,w-305,25);
        Place(browse,w-245,174,117,44); Place(scan,w-122,174,94,44);
        Place(state,55,253,w-239,27);
        Place(status,55,287,w-107,InfoBottom-294);
        Place(progress,w-174,260,123,10);
        Place(details,23,row,89,42); Place(restore,114,row,90,42);
        Place(verify,w-299,row,117,42); Place(install,w-172,row,142,42);
        if (expanded)
        {
            Place(journal,32,361,w-175,Math.Max(34,row-383));
            Place(copy,w-134,358,105,35);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!ready) return;
        var g = e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int w = WidthUnits;
        using (var brush = new SolidBrush(Night)) g.FillRectangle(brush,0,0,w+2,122);
        var save = g.Save();
        g.SetClip(new Rectangle(335,0,w-335,122));
        g.TranslateTransform(w-355,0);
        PaintScenery(g);
        g.Restore(save);
        using (var fill = new SolidBrush(Paper))
        using (var line = new Pen(Color.FromArgb(219,226,233)))
        using (var mark = new SolidBrush(state.ForeColor))
        {
            g.FillRectangle(fill,30,175,w-284,42);
            g.DrawRectangle(line,30,175,w-284,42);
            g.FillRectangle(fill,30,238,w-60,InfoBottom-238);
            g.FillRectangle(mark,30,238,4,InfoBottom-238);
            g.DrawLine(line,30,Footer-13,w-30,Footer-13);
        }
    }
    private void PaintScenery(Graphics g)
    {
        using (var disc = new SolidBrush(Sun))
        using (var far = new SolidBrush(Color.FromArgb(64,Sun)))
        using (var near = new SolidBrush(Accent))
        using (var ridge = new SolidBrush(Night))
        using (var tracery = new Pen(Color.FromArgb(85,Sun),1f))
        {
            g.FillEllipse(disc,217,22,82,82);
            g.DrawEllipse(tracery,205,10,106,106);
            g.DrawEllipse(tracery,193,-2,130,130);
            g.DrawLine(tracery,95,44,201,44);
            g.DrawLine(tracery,143,50,166,50);
            g.DrawLine(tracery,302,28,352,28);
            g.FillPolygon(far,new Point[] {new Point(0,122),new Point(115,57),new Point(195,88),
                new Point(310,52),new Point(365,78),new Point(365,124),new Point(0,124)});
            g.FillRectangle(near,102,87,280,40);
            for(int i=0;i<25;i++)g.FillRectangle(near,102+i*11,81,6,9);
            for(int i=0;i<3;i++)
            {
                int x=137+i*83, y=i==1 ? 55:72;
                g.FillRectangle(ridge,x-14,y,28,66);
                g.FillPolygon(ridge,new Point[]{new Point(x-17,y+2),new Point(x,y-35),new Point(x+17,y+2)});
                g.DrawLine(tracery,x,y-36,x,y-42);
                g.FillEllipse(disc,x-6,y+6,12,12);
                g.FillRectangle(far,x-4,y+26,8,11);
            }
            g.FillPolygon(ridge,new Point[] {new Point(0,122),new Point(95,108),new Point(178,119),
                new Point(302,102),new Point(365,108),new Point(365,125),new Point(0,125)});
            for (int i=0;i<4;i++) g.DrawLine(tracery,112+i*32,115-i*2,130+i*32,115-i*2);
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
            while (leaf.Length > 2 && MeasurePath(shown) > path.ClientSize.Width)
            {
                leaf = leaf.Substring(char.IsSurrogatePair(leaf,0) ? 2 : 1);
                shown = prefix + "…" + leaf;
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
            Height = Math.Min(working.Height, Math.Max(Height, SizeFromClientSize(new Size(Px(568),Px(553))).Height));
            if (Bottom > working.Bottom) Top = Math.Max(working.Top,working.Bottom-Height);
        }
        MinimumSize = SizeFromClientSize(new Size(Px(568),Px(expanded ? 498 : 438)));
        if (expanded) compactHeight = WindowState == FormWindowState.Normal ? y : 0;
        else if (WindowState == FormWindowState.Normal && compactHeight > 0) Height = compactHeight;
        details.Text = expanded ? "收起记录" : "操作记录";
        details.AccessibleName = details.Text;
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
        state.Text = title;
        state.ForeColor = kind == 1 ? Color.FromArgb(16,104,80) : kind == 2 ? Color.FromArgb(147,75,17) : Ink;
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
        progress.Visible = active;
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
            else SetState("游戏版本匹配","请先退出游戏。已安装汉化时，可先核验文件。",1);
        }
        catch (Exception ex)
        {
            path.Text = "拖入文件夹，或按 Ctrl+V 粘贴路径";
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
