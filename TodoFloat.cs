// 桌面待办浮窗 —— 单文件 WPF 程序（C# 5 / .NET Framework 4.x，用 build.bat 编译）
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using D = System.Drawing;
using WF = System.Windows.Forms;

namespace TodoFloat
{
    public class TodoItem
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }
        public string Created { get; set; }
        public string DoneAt { get; set; }
        public string Due { get; set; }      // 目标完成时间
        public List<string> Images { get; set; }   // 图片文件名（存放在 存储目录\images 下）
    }

    // 大图查看窗口
    public class ImageViewer : Window
    {
        readonly List<string> paths;
        readonly Action<string> onDelete;
        int idx;
        readonly Image img = new Image { Stretch = Stretch.Uniform };
        readonly TextBlock info = new TextBlock { Foreground = Brushes.Gainsboro, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        readonly TextBlock missing = new TextBlock { Text = "图片文件不存在或无法打开", Foreground = Brushes.Gray, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Border prevBtn, nextBtn;

        static SolidColorBrush Fz(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }
        static readonly SolidColorBrush BtnBg = Fz("#F0F1F2"), BtnHv = Fz("#E4E7EB");

        public static BitmapImage Load(string path, int decodeH)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bi = new BitmapImage();
                using (var fs = File.OpenRead(path))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;   // 读完即关闭文件，不占用
                    bi.StreamSource = fs;
                    if (decodeH > 0) bi.DecodePixelHeight = decodeH;
                    bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        Border Btn(string text, Action act)
        {
            var b = new Border
            {
                Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 },
                Background = BtnBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(3, 0, 3, 0), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
            };
            b.MouseEnter += (s, e) => b.Background = BtnHv;
            b.MouseLeave += (s, e) => b.Background = BtnBg;
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
            return b;
        }

        public ImageViewer(List<string> paths, int start, string caption, Action<string> onDelete)
        {
            this.paths = paths;
            this.onDelete = onDelete;
            idx = Math.Max(0, Math.Min(start, paths.Count - 1));
            Title = "查看图片";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Sarasa Mono SC, Noto Sans Mono CJK SC, LXGW WenKai Mono, Microsoft YaHei UI, Segoe UI");
            MinWidth = 380; MinHeight = 260;

            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(caption) ? "图片" : caption, Foreground = Brushes.White, FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 4, 6)
            });
            var area = new Grid { Background = Brushes.Transparent };
            area.Children.Add(missing);
            area.Children.Add(img);
            Grid.SetRow(area, 1);
            g.Children.Add(area);

            var bar = new Grid { Margin = new Thickness(0, 8, 14, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var nav = new StackPanel { Orientation = Orientation.Horizontal };
            prevBtn = Btn("◀", () => Go(-1));
            nextBtn = Btn("▶", () => Go(1));
            nav.Children.Add(prevBtn); nav.Children.Add(info); nav.Children.Add(nextBtn);
            bar.Children.Add(nav);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            acts.Children.Add(Btn("打开原图", () => { try { Process.Start(Cur); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "桌面待办"); } }));
            acts.Children.Add(Btn("复制", () => { var b = Load(Cur, 0); if (b != null) try { Clipboard.SetImage(b); } catch { } }));
            acts.Children.Add(Btn("所在文件夹", () => { try { Process.Start("explorer.exe", "/select,\"" + Cur + "\""); } catch { } }));
            if (onDelete != null) acts.Children.Add(Btn("删除", DeleteCur));
            acts.Children.Add(Btn("关闭", Close));
            Grid.SetColumn(acts, 1);
            bar.Children.Add(acts);
            Grid.SetRow(bar, 2);
            g.Children.Add(bar);

            Content = new Border
            {
                Background = Fz("#FFF9FAFB"), CornerRadius = new CornerRadius(10), BorderBrush = Fz("#FFD9DDE3"),
                BorderThickness = new Thickness(1), Padding = new Thickness(10), Child = g
            };

            MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
            MouseWheel += (s, e) => Go(e.Delta > 0 ? -1 : 1);
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Left) Go(-1);
                else if (e.Key == Key.Right) Go(1);
                else if (e.Key == Key.Delete && onDelete != null) DeleteCur();
            };

            // 按第一张图的尺寸决定窗口大小（最大占屏幕 85%）
            var wa = SystemParameters.WorkArea;
            var first = Load(Cur, 0);
            if (first != null)
            {
                double pw = first.PixelWidth, ph = first.PixelHeight;
                double sc = Math.Min(1, Math.Min((wa.Width * 0.85 - 24) / pw, (wa.Height * 0.85 - 90) / ph));
                Width = Math.Max(MinWidth, pw * sc + 24);
                Height = Math.Max(MinHeight, ph * sc + 90);
            }
            else { Width = 480; Height = 320; }
            Show1();
        }

        string Cur { get { return paths[idx]; } }

        void Show1()
        {
            var b = Load(Cur, 0);
            img.Source = b;
            missing.Visibility = b == null ? Visibility.Visible : Visibility.Collapsed;
            info.Text = string.Format("{0} / {1}", idx + 1, paths.Count);
            var v = paths.Count > 1 ? Visibility.Visible : Visibility.Hidden;
            prevBtn.Visibility = v; nextBtn.Visibility = v; info.Visibility = v;
        }

        void Go(int d)
        {
            if (paths.Count < 2) return;
            idx = (idx + d + paths.Count) % paths.Count;
            Show1();
        }

        void DeleteCur()
        {
            if (MessageBox.Show(this, "确定删除这张图片？", "桌面待办", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            string p = Cur;
            img.Source = null;
            onDelete(p);
            paths.RemoveAt(idx);
            if (paths.Count == 0) { Close(); return; }
            idx = Math.Min(idx, paths.Count - 1);
            Show1();
        }
    }

    public class AppSettings
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double FontSize { get; set; }
        public int Rows { get; set; }
        public bool Locked { get; set; }
        public string DataDir { get; set; }
        public double BgOpacity { get; set; }
        public bool BottomMost { get; set; }   // true：贴在桌面底层，不挡其他窗口
        public bool TimeCols { get; set; }     // 已为时间列加宽过窗口
        public bool TimeCols2 { get; set; }    // 已为“目标完成时间”列加宽过窗口

        public AppSettings()
        {
            Left = -99999; Top = -99999; Width = 300; Height = 0;
            FontSize = 15; Rows = 10; Locked = false; DataDir = null; BgOpacity = 0.88; BottomMost = true;
        }
    }

    class Win32Owner : WF.IWin32Window
    {
        public IntPtr Handle { get; set; }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool created;
            var mutex = new Mutex(true, "TodoFloat_Desktop_SingleInstance", out created);
            if (!created)
            {
                MessageBox.Show("桌面待办已经在运行（可在右下角托盘找到）。", "桌面待办");
                return;
            }
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.Run(new MainWindow());
            GC.KeepAlive(mutex);
        }
    }

    public class MainWindow : Window
    {
        const double Pad = 8, HeaderH = 30, ColHeadH = 18;

        static SolidColorBrush B(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }
        static readonly SolidColorBrush White = B("#202123"), Gray = B("#8A8F98"), Dim = B("#5F636B"),
            RowHover = B("#F1F3F5"), Field = B("#F7F7F8"), Btn = B("#F0F1F2"), BtnHover = B("#E4E7EB"),
            IconHover = B("#E8EAED"), DoneBox = B("#E3E5E8"), HlBg = B("#FFF0B8"), HlFg = B("#6E5200"),
            LockOn = B("#B7791F"), HintFg = B("#A0A5AD"), Red = B("#C53D4B"), Accent = B("#2563EB");
        const string TF = "yyyy-MM-dd HH:mm:ss";
        string pendingDue;            // 输入框里待添加事项的目标时间
        bool editing, duePopupOpen;
        Border dueBtn;
        DispatcherTimer tickTimer;

        // ================= 图片 =================
        static readonly string[] ImgExts = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico" };
        readonly List<string> pendingImgs = new List<string>();   // 输入框里待添加的图片
        readonly Dictionary<string, BitmapImage> thumbCache = new Dictionary<string, BitmapImage>();
        WrapPanel pendingPanel;

        string ImgDir { get { return Path.Combine(S.DataDir, "images"); } }
        static bool HasImgs(TodoItem it) { return it.Images != null && it.Images.Count > 0; }
        static bool IsImageFile(string f) { return f != null && ImgExts.Contains(Path.GetExtension(f).ToLowerInvariant()); }
        static string NewImgName(string ext)
        {
            return DateTime.Now.ToString("yyyyMMdd_HHmmss_") + Guid.NewGuid().ToString("N").Substring(0, 8) + ext;
        }

        BitmapImage Thumb(string name, int h)
        {
            string key = name + "|" + h;
            BitmapImage b;
            if (thumbCache.TryGetValue(key, out b)) return b;
            b = ImageViewer.Load(Path.Combine(ImgDir, name), h * 2);
            if (b != null) thumbCache[key] = b;
            return b;
        }

        List<string> ImportFiles(IEnumerable<string> files)
        {
            var res = new List<string>();
            foreach (var f in files)
            {
                if (!IsImageFile(f) || !File.Exists(f)) continue;
                try
                {
                    Directory.CreateDirectory(ImgDir);
                    string n = NewImgName(Path.GetExtension(f).ToLowerInvariant());
                    File.Copy(f, Path.Combine(ImgDir, n));
                    res.Add(n);
                }
                catch (Exception ex) { Ask("导入图片失败：" + f + "\n" + ex.Message, MessageBoxButton.OK, MessageBoxImage.Warning); }
            }
            return res;
        }

        static bool ClipHasText()
        {
            try { return WF.Clipboard.ContainsText(); } catch { return false; }
        }

        // 从剪贴板取图片：截图/网页复制的图片，或在资源管理器中复制的图片文件
        List<string> ImportClipboard()
        {
            try
            {
                if (WF.Clipboard.ContainsFileDropList())
                    return ImportFiles(WF.Clipboard.GetFileDropList().Cast<string>().ToList());
                if (WF.Clipboard.ContainsImage())
                {
                    using (var im = WF.Clipboard.GetImage())
                    {
                        if (im == null) return new List<string>();
                        Directory.CreateDirectory(ImgDir);
                        string n = NewImgName(".png");
                        im.Save(Path.Combine(ImgDir, n), D.Imaging.ImageFormat.Png);
                        return new List<string> { n };
                    }
                }
            }
            catch (Exception ex) { Ask("读取剪贴板图片失败：" + ex.Message, MessageBoxButton.OK, MessageBoxImage.Warning); }
            return new List<string>();
        }

        List<string> UploadImages()
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择图片", Multiselect = true,
                Filter = "图片|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff;*.ico|所有文件|*.*"
            };
            bool? ok;
            modalDepth++;
            try { ok = dlg.ShowDialog(this); } finally { modalDepth--; }
            return ok == true ? ImportFiles(dlg.FileNames) : new List<string>();
        }

        void DeleteImageFile(string name)
        {
            try { File.Delete(Path.Combine(ImgDir, name)); } catch { }
            foreach (var k in thumbCache.Keys.Where(k => k.StartsWith(name + "|")).ToList()) thumbCache.Remove(k);
        }

        void AddImagesTo(TodoItem it, List<string> names)
        {
            if (names.Count == 0) return;
            if (it.Images == null) it.Images = new List<string>();
            it.Images.AddRange(names);
            SaveItems();
            Rebuild(false);
        }

        void AddPending(List<string> names)
        {
            if (names.Count == 0) return;
            pendingImgs.AddRange(names);
            UpdatePending();
            inputBox.Focus();
        }

        void UpdatePending()
        {
            pendingPanel.Children.Clear();
            pendingPanel.Visibility = pendingImgs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var n in pendingImgs.ToList())
            {
                string nn = n;
                var g = new Grid { Margin = new Thickness(0, 4, 8, 4) };
                var bmp = Thumb(nn, 44);
                g.Children.Add(new Border
                {
                    BorderBrush = B("#FFD9DDE3"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
                    Child = bmp != null ? (UIElement)new Image { Source = bmp, Height = 44, MaxWidth = 88, Stretch = Stretch.Uniform }
                                        : new TextBlock { Text = "?", Foreground = Gray, Width = 44, Height = 44 }
                });
                var x = FlatButton("", Icons, 8, B("#E0000000"), () => { pendingImgs.Remove(nn); DeleteImageFile(nn); UpdatePending(); });
                x.Padding = new Thickness(3);
                x.HorizontalAlignment = HorizontalAlignment.Right;
                x.VerticalAlignment = VerticalAlignment.Top;
                x.Margin = new Thickness(0, -4, -6, 0);
                x.ToolTip = "移除这张图片";
                g.Children.Add(x);
                pendingPanel.Children.Add(g);
            }
            UpdateInputHint();
        }

        void UpdateInputHint()
        {
            var d = ParseT(pendingDue);
            string s = pendingImgs.Count > 0 ? string.Format("输入文字（可留空），回车添加 {0} 张图片", pendingImgs.Count) : "添加待办，回车确认（Ctrl+V 可粘贴图片）";
            if (d.HasValue) s += "  · 目标 " + ShortTime(pendingDue);
            inputHint.Text = s;
        }

        void OpenViewer(TodoItem it, int index)
        {
            if (!HasImgs(it)) return;
            var paths = it.Images.Select(n => Path.Combine(ImgDir, n)).ToList();
            Action<string> del = null;
            if (!S.Locked)
                del = p =>
                {
                    string n = Path.GetFileName(p);
                    it.Images.Remove(n);
                    DeleteImageFile(n);
                    SaveItems();
                    Rebuild(false);
                };
            new ImageViewer(paths, index, it.Text, del).Show();
        }

        static List<string> DropFiles(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return new List<string>();
            var arr = e.Data.GetData(DataFormats.FileDrop) as string[];
            return arr == null ? new List<string>() : arr.Where(IsImageFile).ToList();
        }

        static TodoItem FindItem(DependencyObject d)
        {
            while (d != null)
            {
                var fe = d as FrameworkElement;
                if (fe != null && fe.Tag is TodoItem) return (TodoItem)fe.Tag;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }
        static readonly FontFamily Icons = new FontFamily("Segoe MDL2 Assets");

        readonly string exeDir, settingsPath;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        AppSettings S;
        List<TodoItem> items = new List<TodoItem>();

        Border root, lockBtn, settingsBtn, settingsPanel;
        Grid header, inputRow, inputWrap, colHead;
        TextBlock titleText, searchHint, inputHint, dirText;
        TextBox searchBox, inputBox, xBox, yBox, wBox, hBox;
        ScrollViewer scroll;
        StackPanel list;
        Slider fontSlider, rowsSlider, opSlider;
        bool hovering, suppress, saveErrorShown, trayTipShown;
        DispatcherTimer saveTimer;
        WF.NotifyIcon tray;
        WF.ToolStripMenuItem trayLockItem, trayAutoItem, trayBottomItem;
        bool peek;          // 临时显示到最前（单击托盘图标），失去焦点后回到底层
        int modalDepth;     // 打开对话框期间不强制置底，避免对话框被压住
        IntPtr hwnd;

        // ---- Win32：保持窗口在最底层 ----
        [StructLayout(LayoutKind.Sequential)]
        struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        const int WM_WINDOWPOSCHANGING = 0x0046;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        static readonly IntPtr HWND_TOP = IntPtr.Zero;
        const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int idObj, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint evMin, uint evMax, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;
        WinEventProc fgProc;          // 保持引用，防止被回收
        IntPtr fgHook;
        bool selfZ;                   // 自己调整层级时不拦截
        DispatcherTimer zTimer;

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "TodoFloat";
        static string ExePath { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        string DataPath { get { return Path.Combine(S.DataDir, "todos.json"); } }
        double RowHeight() { return Math.Round(S.FontSize * 1.8); }
        double CalcHeight() { return Pad * 2 + 2 + HeaderH + ColHeadH + S.Rows * RowHeight() + RowHeight() + 6 + 2; }
        static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); }

        // ---- 列布局：勾选框 | 内容 | 创建时间 | 完成时间 | 删除 ----
        double TimeFs() { return Math.Max(9, Math.Round(S.FontSize * 0.75)); }
        double BoxColW() { return Math.Round(S.FontSize * 0.95) + 14; }
        double DelColW() { return Math.Round(Math.Max(9, S.FontSize * 0.7)) + 16; }
        double TimeColW()
        {
#pragma warning disable 618
            var ft = new FormattedText("00-00 00:00", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), TimeFs(), Brushes.White);
#pragma warning restore 618
            return Math.Ceiling(ft.WidthIncludingTrailingWhitespace) + 12;
        }

        void AddColumns(Grid g)
        {
            double tw = TimeColW();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BoxColW()) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tw) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tw) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tw) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DelColW()) });
        }

        static DateTime? ParseT(string s)
        {
            DateTime t;
            if (string.IsNullOrEmpty(s)) return null;
            if (DateTime.TryParseExact(s, new[] { TF, "yyyy-MM-dd HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            return null;
        }

        // 今年显示 “11-30 14:05”，其他年份显示 “2025-11-30”
        static string ShortTime(string s)
        {
            var t = ParseT(s);
            if (!t.HasValue) return "";
            return t.Value.Year == DateTime.Now.Year ? t.Value.ToString("MM-dd HH:mm") : t.Value.ToString("yyyy-MM-dd");
        }

        static string Span(TimeSpan t)
        {
            t = t.Duration();
            if (t.TotalDays >= 1) return string.Format("{0}天{1}小时", (int)t.TotalDays, t.Hours);
            if (t.TotalHours >= 1) return string.Format("{0}小时{1}分", (int)t.TotalHours, t.Minutes);
            return string.Format("{0}分钟", Math.Max(1, (int)Math.Ceiling(t.TotalMinutes)));
        }

        static string Remain(DateTime due)
        {
            var left = due - DateTime.Now;
            return left.TotalSeconds < 0 ? "已逾期 " + Span(left) : "剩余 " + Span(left);
        }

        // 显示顺序：已完成（按完成时间，作为历史在上方）→ 有目标时间的未完成（越紧急越靠上）→ 无目标时间的未完成（按添加顺序）
        static List<TodoItem> SortForView(List<TodoItem> src)
        {
            var done = src.Where(i => i.Done).OrderBy(i => i.DoneAt ?? "");
            var withDue = src.Where(i => !i.Done && ParseT(i.Due).HasValue).OrderBy(i => ParseT(i.Due).Value);
            var noDue = src.Where(i => !i.Done && !ParseT(i.Due).HasValue);
            return done.Concat(withDue).Concat(noDue).ToList();
        }

        static bool TryParseTime(string s, out TimeSpan ts)
        {
            ts = TimeSpan.Zero;
            s = (s ?? "").Trim().Replace('：', ':').Replace('.', ':');
            int h, m = 0;
            if (s.Contains(":"))
            {
                var p = s.Split(':');
                if (p.Length != 2 || !int.TryParse(p[0], out h) || !int.TryParse(p[1], out m)) return false;
            }
            else if (s.Length <= 2) { if (!int.TryParse(s, out h)) return false; }
            else if (s.Length <= 4)
            {
                if (!int.TryParse(s.Substring(0, s.Length - 2), out h) || !int.TryParse(s.Substring(s.Length - 2), out m)) return false;
            }
            else return false;
            if (h < 0 || h > 23 || m < 0 || m > 59) return false;
            ts = new TimeSpan(h, m, 0);
            return true;
        }

        void BuildColHead()
        {
            colHead.Children.Clear();
            colHead.ColumnDefinitions.Clear();
            AddColumns(colHead);
            string[] t = { "事项", "创建时间", "目标完成", "实际完成" };
            for (int i = 0; i < 4; i++)
            {
                var tb = new TextBlock
                {
                    Text = t[i], Foreground = Gray, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center
                };
                Grid.SetColumn(tb, i + 1);
                colHead.Children.Add(tb);
            }
        }

        public MainWindow()
        {
            exeDir = AppDomain.CurrentDomain.BaseDirectory;
            settingsPath = Path.Combine(exeDir, "settings.json");
            json.MaxJsonLength = int.MaxValue;
            LoadSettings();

            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            saveTimer.Tick += (s, e) => { saveTimer.Stop(); SaveSettings(); };

            Title = "桌面待办";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = !S.BottomMost;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.CanResize;
            FontFamily = new FontFamily("Sarasa Mono SC, Noto Sans Mono CJK SC, LXGW WenKai Mono, Microsoft YaHei UI, Segoe UI");
            MinWidth = 380; MinHeight = 130;

            BuildUI();
            BuildTray();
            LoadItems();

            var wa = SystemParameters.WorkArea;
            if (!S.TimeCols2)
            {
                // 新增了时间列，首次运行时把窗口加宽并按新布局重算高度
                S.TimeCols = true;
                S.TimeCols2 = true;
                S.Width = Math.Max(S.Width, 520);
                S.Height = 0;
            }
            Width = S.Width;
            Height = S.Height > 0 ? S.Height : CalcHeight();
            if (S.Left < -90000) { Left = wa.Right - Width - 24; Top = wa.Top + 80; }
            else
            {
                Left = S.Left; Top = S.Top;
                if (Left + Width > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width - 24);
            }
            ClampToScreen();

            ApplyLock();
            ApplyOpacity();
            ApplyFontToInput();
            Rebuild(true);

            LocationChanged += (s, e) => ScheduleSave();
            SizeChanged += (s, e) => { ScheduleSave(); UpdateFade(); };
            MouseEnter += (s, e) => { hovering = true; UpdateHeader(); };
            MouseLeave += (s, e) => { hovering = false; UpdateHeader(); };
            MouseLeftButtonDown += (s, e) =>
            {
                if (S.Locked || e.ButtonState != MouseButtonState.Pressed) return;
                try { DragMove(); } catch { }
            };
            KeyDown += OnKey;

            // 把图片文件拖到浮窗：拖到某条待办上 → 加到该条；拖到其他位置 → 加到输入框
            AllowDrop = true;
            DragEventHandler over = (s, e) =>
            {
                e.Effects = !S.Locked && DropFiles(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            PreviewDragEnter += over;
            PreviewDragOver += over;
            PreviewDrop += (s, e) =>
            {
                e.Handled = true;
                if (S.Locked) return;
                var files = DropFiles(e);
                if (files.Count == 0) return;
                var target = FindItem(e.OriginalSource as DependencyObject);
                var names = ImportFiles(files);
                if (target != null) AddImagesTo(target, names); else AddPending(names);
            };

            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
                // 前台窗口变化（包括点击桌面、Win+D）时，重新把浮窗放回桌面之上
                fgProc = (hk, ev, h, o, c, t, tm) => Dispatcher.BeginInvoke(new Action(() => { EnsureOnDesktop(); zTimer.Stop(); zTimer.Start(); }));
                fgHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, fgProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            };
            // 兜底：稍后再检查一次（资源管理器有时会延迟调整桌面层级），并每 2 秒巡检
            zTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            zTimer.Tick += (s, e) => { zTimer.Stop(); EnsureOnDesktop(); };
            var zPatrol = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            zPatrol.Tick += (s, e) => EnsureOnDesktop();
            zPatrol.Start();
            Closed += (s, e) => { if (fgHook != IntPtr.Zero) UnhookWinEvent(fgHook); };
            Deactivated += (s, e) =>
            {
                if (peek && modalDepth == 0) { peek = false; ApplyZOrder(); }
            };
            // “显示桌面”等操作若把窗口最小化，自动还原
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; };
            ContentRendered += (s, e) => { ScrollToFocus(); UpdateFade(); ApplyZOrder(); };

            // 每分钟刷新一次，让“逾期 / 即将到期”的颜色和排序保持最新
            tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            tickTimer.Tick += (s, e) =>
            {
                if (!editing && !duePopupOpen && IsVisible && Mouse.LeftButton == MouseButtonState.Released
                    && items.Any(i => !i.Done && i.Due != null)) Rebuild(false);
            };
            tickTimer.Start();
            Closing += (s, e) =>
            {
                SaveSettings();
                SaveItems();
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
                foreach (var n in pendingImgs) DeleteImageFile(n);   // 未添加的临时图片
            };
        }

        // ================= UI 构建 =================

        void BuildUI()
        {
            root = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10),
                BorderThickness = new Thickness(1),
                BorderBrush = B("#FFD9DDE3"),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.14, Color = Colors.Black }
            };
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderH + 4) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(ColHeadH + 4) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Child = grid;

            // ---- 顶部工具栏（鼠标悬停时显示，保持轻量编辑器感）----
            header = new Grid { Background = Brushes.Transparent, Opacity = 0 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            titleText = new TextBlock { Foreground = Accent, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
            header.Children.Add(titleText);

            var searchWrap = new Grid { Margin = new Thickness(0, 2, 8, 2) };
            searchBox = MakeTextBox(12);
            searchHint = MakeHint("搜索…  (Ctrl+F)", 12);
            searchWrap.Children.Add(searchBox);
            searchWrap.Children.Add(searchHint);
            searchBox.TextChanged += (s, e) =>
            {
                searchHint.Visibility = searchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                Rebuild(true);
                UpdateHeader();
            };
            searchBox.GotKeyboardFocus += (s, e) => UpdateHeader();
            searchBox.LostKeyboardFocus += (s, e) => UpdateHeader();
            Grid.SetColumn(searchWrap, 1);
            header.Children.Add(searchWrap);

            lockBtn = FlatButton("", Icons, 14, null, ToggleLock);
            Grid.SetColumn(lockBtn, 2);
            header.Children.Add(lockBtn);

            settingsBtn = FlatButton("", Icons, 14, null, OpenSettings);
            settingsBtn.ToolTip = "设置";
            Grid.SetColumn(settingsBtn, 3);
            header.Children.Add(settingsBtn);
            grid.Children.Add(header);

            // ---- 待办列表 ----
            list = new StackPanel();
            scroll = new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false,
                Focusable = false
            };
            scroll.ScrollChanged += (s, e) => UpdateFade();
            scroll.PreviewMouseWheel += OnWheel;
            Grid.SetRow(scroll, 2);
            grid.Children.Add(scroll);

            // ---- 列标题 ----
            colHead = new Grid();
            Grid.SetRow(colHead, 1);
            grid.Children.Add(colHead);

            // ---- 底部输入 ----
            inputRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputWrap = new Grid();
            inputBox = MakeTextBox(S.FontSize);
            inputHint = MakeHint("添加待办，回车确认", S.FontSize);
            inputWrap.Children.Add(inputBox);
            inputWrap.Children.Add(inputHint);
            inputBox.TextChanged += (s, e) => inputHint.Visibility = inputBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            inputBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; AddFromInput(); } };
            inputBox.PreviewKeyDown += (s, e) =>
            {
                bool paste = (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
                             || (e.Key == Key.Insert && Keyboard.Modifiers == ModifierKeys.Shift);
                if (!paste || S.Locked || ClipHasText()) return;   // 剪贴板有文字时按普通文字粘贴
                var n = ImportClipboard();
                if (n.Count > 0) { e.Handled = true; AddPending(n); }
            };
            inputRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            inputRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pendingPanel = new WrapPanel { Visibility = Visibility.Collapsed, ToolTip = "这些图片会和下一条待办一起添加" };
            Grid.SetColumnSpan(pendingPanel, 4);
            inputRow.Children.Add(pendingPanel);
            Grid.SetRow(inputWrap, 1);
            inputRow.Children.Add(inputWrap);
            var imgBtn = FlatButton("", Icons, 14, Btn, () => AddPending(UploadImages()));
            imgBtn.Margin = new Thickness(6, 0, 0, 0);
            imgBtn.ToolTip = "添加图片（也可 Ctrl+V 粘贴，或把图片文件拖到浮窗上）";
            Grid.SetColumn(imgBtn, 1);
            Grid.SetRow(imgBtn, 1);
            inputRow.Children.Add(imgBtn);
            var addBtn = FlatButton("", Icons, 14, Btn, AddFromInput);
            addBtn.Margin = new Thickness(6, 0, 0, 0);
            addBtn.ToolTip = "添加";
            Grid.SetColumn(addBtn, 3);
            Grid.SetRow(addBtn, 1);
            inputRow.Children.Add(addBtn);
            dueBtn = FlatButton("", Icons, 14, Btn, () =>
                ShowDuePicker(dueBtn, pendingDue, v => { pendingDue = v; UpdateDueBtn(); inputBox.Focus(); }));
            dueBtn.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(dueBtn, 2);
            Grid.SetRow(dueBtn, 1);
            inputRow.Children.Add(dueBtn);
            UpdateDueBtn();
            Grid.SetRow(inputRow, 3);
            grid.Children.Add(inputRow);

            // ---- 设置面板（覆盖层）----
            settingsPanel = BuildSettings();
            Grid.SetRowSpan(settingsPanel, 4);
            grid.Children.Add(settingsPanel);

            // ---- 右键菜单 ----
            var cm = new ContextMenu();
            var miLock = new MenuItem();
            miLock.Click += (s, e) => ToggleLock();
            var miSet = new MenuItem { Header = "设置…" };
            miSet.Click += (s, e) => OpenSettings();
            var miBottom = new MenuItem { Header = "始终置顶（所有窗口上方）", IsCheckable = true };
            miBottom.Click += (s, e) => ToggleBottomMost();
            var miAuto = new MenuItem { Header = "开机自启动", IsCheckable = true };
            miAuto.Click += (s, e) => ToggleAutoStart();
            var miHide = new MenuItem { Header = "隐藏到托盘" };
            miHide.Click += (s, e) => HideToTray();
            var miExit = new MenuItem { Header = "退出" };
            miExit.Click += (s, e) => Close();
            cm.Items.Add(miLock); cm.Items.Add(miSet); cm.Items.Add(new Separator());
            cm.Items.Add(miBottom); cm.Items.Add(miAuto); cm.Items.Add(new Separator());
            cm.Items.Add(miHide); cm.Items.Add(miExit);
            cm.Opened += (s, e) =>
            {
                miLock.Header = S.Locked ? "解锁" : "锁定"; miSet.IsEnabled = !S.Locked;
                miBottom.IsChecked = S.BottomMost; miAuto.IsChecked = IsAutoStart();
            };
            root.ContextMenu = cm;

            Content = root;
        }

        Border BuildSettings()
        {
            var sp = new StackPanel { Margin = new Thickness(8, 4, 8, 8) };

            var top = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(new TextBlock { Text = "设置", Foreground = White, FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            var x = FlatButton("", Icons, 12, null, CloseSettings);
            x.ToolTip = "关闭设置 (Esc)";
            Grid.SetColumn(x, 1);
            top.Children.Add(x);
            sp.Children.Add(top);

            fontSlider = AddSlider(sp, "待办字体大小（Ctrl+滚轮也可调）", 10, 36, "{0:0}", v => SetFont(v));
            rowsSlider = AddSlider(sp, "显示行数（按行数调整窗口高度）", 3, 30, "{0:0} 行", v =>
            {
                S.Rows = (int)Math.Round(v);
                Height = CalcHeight();
                Rebuild(true);
            });
            opSlider = AddSlider(sp, "背景不透明度", 30, 100, "{0:0}%", v => { S.BgOpacity = v / 100.0; ApplyOpacity(); });

            sp.Children.Add(SectionLabel("位置与大小（也可直接拖动窗口 / 边缘）"));
            var pg = new Grid();
            for (int i = 0; i < 4; i++) pg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            xBox = MakeTextBox(12); yBox = MakeTextBox(12); wBox = MakeTextBox(12); hBox = MakeTextBox(12);
            string[] names = { "X", "Y", "宽", "高" };
            TextBox[] boxes = { xBox, yBox, wBox, hBox };
            for (int i = 0; i < 4; i++)
            {
                var cell = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 3 ? 0 : 3, 0) };
                cell.Children.Add(new TextBlock { Text = names[i], Foreground = Dim, FontSize = 11 });
                boxes[i].KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; ApplyPosFields(); } };
                cell.Children.Add(boxes[i]);
                Grid.SetColumn(cell, i);
                pg.Children.Add(cell);
            }
            sp.Children.Add(pg);
            sp.Children.Add(ButtonRow(
                Tuple.Create("应用", (Action)ApplyPosFields),
                Tuple.Create("移到右上角", (Action)(() =>
                {
                    var wa = SystemParameters.WorkArea;
                    Left = wa.Right - Width - 24; Top = wa.Top + 80;
                    RefreshSettingsFields();
                }))));

            sp.Children.Add(SectionLabel("历史待办存储目录"));
            dirText = new TextBlock { Foreground = White, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            sp.Children.Add(dirText);
            sp.Children.Add(ButtonRow(
                Tuple.Create("选择目录…", (Action)ChooseDataDir),
                Tuple.Create("打开目录", (Action)OpenDataDir)));

            sp.Children.Add(SectionLabel("其他"));
            sp.Children.Add(ButtonRow(
                Tuple.Create("清除已完成", (Action)ClearDone),
                Tuple.Create("隐藏到托盘", (Action)(() => { CloseSettings(); HideToTray(); })),
                Tuple.Create("退出程序", (Action)Close)));

            sp.Children.Add(new TextBlock
            {
                Text = "快捷提示：双击编辑 · 右键更多操作 · 滚轮查看历史 · Ctrl+滚轮调整字体 · 锁定后不可移动/缩放/增删。",
                Foreground = Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
            });

            var sv = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            return new Border { Background = B("#FFF9FAFB"), BorderBrush = B("#FFD9DDE3"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = sv, Visibility = Visibility.Collapsed };
        }

        TextBlock SectionLabel(string t)
        {
            return new TextBlock { Text = t, Foreground = Dim, FontSize = 12, Margin = new Thickness(0, 12, 0, 3) };
        }

        StackPanel ButtonRow(params Tuple<string, Action>[] btns)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var t in btns)
            {
                var b = FlatButton(t.Item1, null, 12, Btn, t.Item2);
                b.Margin = new Thickness(0, 0, 6, 0);
                b.Padding = new Thickness(10, 4, 10, 4);
                p.Children.Add(b);
            }
            return p;
        }

        Slider AddSlider(Panel p, string label, double min, double max, string fmt, Action<double> act)
        {
            // 标签、数值和滑块分层，避免中文等宽字体下拥挤或上下错位
            var head = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            var labelText = new TextBlock
            {
                Text = label, Foreground = Dim, FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            head.Children.Add(labelText);
            var val = new TextBlock
            {
                Foreground = Accent, FontSize = 11, FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Background = B("#EAF1FF"), Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(4, 0, 0, 0)
            };
            Grid.SetColumn(val, 1);
            head.Children.Add(val);
            var sl = new Slider
            {
                Minimum = min, Maximum = max, TickFrequency = 1, IsSnapToTickEnabled = true,
                Height = 20, Margin = new Thickness(0, 4, 0, 0), Tag = Tuple.Create(val, fmt)
            };
            sl.ValueChanged += (s, e) =>
            {
                val.Text = string.Format(fmt, e.NewValue);
                if (!suppress) act(e.NewValue);
            };
            p.Children.Add(head);
            p.Children.Add(sl);
            return sl;
        }

        void SetSlider(Slider sl, double v)
        {
            suppress = true;
            sl.Value = v;
            var tag = (Tuple<TextBlock, string>)sl.Tag;
            tag.Item1.Text = string.Format(tag.Item2, sl.Value);
            suppress = false;
        }

        TextBox MakeTextBox(double fs)
        {
            return new TextBox
            {
                Background = Field, Foreground = White, CaretBrush = Accent, BorderThickness = new Thickness(0),
                FontSize = fs, Padding = new Thickness(8, 4, 8, 4), VerticalContentAlignment = VerticalAlignment.Center,
                SelectionBrush = B("#4A90E2")
            };
        }

        TextBlock MakeHint(string text, double fs)
        {
            return new TextBlock
            {
                Text = text, Foreground = HintFg, FontSize = fs, IsHitTestVisible = false,
                Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
        }

        Border FlatButton(string text, FontFamily font, double fs, Brush baseBg, Action onClick)
        {
            var tb = new TextBlock
            {
                Text = text, Foreground = White, FontSize = fs,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            if (font != null) tb.FontFamily = font;
            Brush normal = baseBg ?? Brushes.Transparent;
            var b = new Border
            {
                Child = tb, Background = normal, CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 5, 8, 5), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
            };
            b.MouseEnter += (s, e) => b.Background = baseBg != null ? BtnHover : IconHover;
            b.MouseLeave += (s, e) => b.Background = normal;
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        // ================= 列表 =================

        void Rebuild(bool toEnd)
        {
            if (list == null) return;
            double old = scroll.VerticalOffset;
            BuildColHead();
            list.Children.Clear();
            string q = searchBox.Text.Trim();
            var shown = SortForView(q.Length == 0 ? items
                : items.Where(i => i.Text != null && i.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList());
            focusIndex = shown.FindIndex(i => !i.Done);
            if (focusIndex < 0) focusIndex = shown.Count;
            foreach (var it in shown) list.Children.Add(MakeRow(it, q));
            if (shown.Count == 0)
            {
                list.Children.Add(new TextBlock
                {
                    Text = q.Length > 0 ? "没有匹配的待办" : (S.Locked ? "暂无待办" : "暂无待办，在下方输入框添加"),
                    Foreground = Gray, FontSize = S.FontSize * 0.9, Margin = new Thickness(8, RowHeight() * 0.3, 0, 0)
                });
            }
            int undone = items.Count(i => !i.Done);
            titleText.Text = q.Length == 0 ? string.Format("未完成 {0} / 共 {1}", undone, items.Count)
                                           : string.Format("匹配 {0} 条", shown.Count);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (toEnd) ScrollToFocus(); else scroll.ScrollToVerticalOffset(old);
                UpdateFade();
            }));
        }

        int focusIndex;
        // 默认把第一条未完成（最紧急）的事项放在可见区域顶部；未完成不足一屏时显示到底部，上方是历史
        void ScrollToFocus()
        {
            scroll.UpdateLayout();
            scroll.ScrollToVerticalOffset(Math.Min(focusIndex * RowHeight(), scroll.ScrollableHeight));
        }

        void UpdateDueBtn()
        {
            var icon = (TextBlock)dueBtn.Child;
            var d = ParseT(pendingDue);
            icon.Foreground = d.HasValue ? LockOn : White;
            dueBtn.ToolTip = d.HasValue ? "目标完成时间：" + d.Value.ToString("yyyy-MM-dd HH:mm") + "（点击修改）" : "设置目标完成时间（可选）";
            UpdateInputHint();
        }

        Border SmallBtn(string text, Action act)
        {
            var b = FlatButton(text, null, 12, Btn, act);
            b.Margin = new Thickness(0, 0, 4, 4);
            b.Padding = new Thickness(7, 3, 7, 3);
            return b;
        }

        // 目标完成时间选择器：onResult(null) 表示清除，取消则不回调
        void ShowDuePicker(FrameworkElement anchor, string current, Action<string> onResult)
        {
            if (S.Locked) return;
            var cur = ParseT(current);
            DateTime now = DateTime.Now;
            DateTime date = cur.HasValue ? cur.Value.Date : (now.Hour < 18 ? now.Date : now.Date.AddDays(1));
            var pop = new Popup
            {
                PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false,
                AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade
            };
            var sp = new StackPanel { Margin = new Thickness(10), Width = 260 };
            sp.Children.Add(new TextBlock { Text = "目标完成时间", Foreground = White, FontSize = 13, FontWeight = FontWeights.Bold });

            var cal = new System.Windows.Controls.Calendar { SelectedDate = date, DisplayDate = date, Margin = new Thickness(0, 8, 0, 6), HorizontalAlignment = HorizontalAlignment.Center };
            cal.PreviewMouseUp += (s, e) => { if (Mouse.Captured is CalendarItem) Mouse.Capture(null); };
            var timeBox = MakeTextBox(13);
            timeBox.Text = cur.HasValue ? cur.Value.ToString("HH:mm") : "18:00";
            timeBox.Width = 70;
            var preview = new TextBlock { FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };

            Func<DateTime?> result = () =>
            {
                TimeSpan ts;
                if (!cal.SelectedDate.HasValue || !TryParseTime(timeBox.Text, out ts)) return null;
                return cal.SelectedDate.Value.Date + ts;
            };
            Action upd = () =>
            {
                var r = result();
                preview.Text = r.HasValue ? r.Value.ToString("yyyy-MM-dd HH:mm") + "（" + Remain(r.Value) + "）"
                                          : (cal.SelectedDate.HasValue ? "时间格式应为 时:分，如 18:00" : "请选择日期");
                preview.Foreground = r.HasValue ? (r.Value < DateTime.Now ? Red : Dim) : Red;
            };
            Action<DateTime> setDate = d => { cal.SelectedDate = d; cal.DisplayDate = d; };
            Action ok = () =>
            {
                var r = result();
                if (!r.HasValue) { upd(); return; }
                pop.IsOpen = false;
                onResult(r.Value.ToString(TF));
            };
            cal.SelectedDatesChanged += (s, e) => upd();
            timeBox.TextChanged += (s, e) => upd();
            timeBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; ok(); }
                else if (e.Key == Key.Escape) { e.Handled = true; pop.IsOpen = false; }
            };

            var quick = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            int toMon = ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7;
            if (toMon == 0) toMon = 7;
            quick.Children.Add(SmallBtn("今天", () => setDate(now.Date)));
            quick.Children.Add(SmallBtn("明天", () => setDate(now.Date.AddDays(1))));
            quick.Children.Add(SmallBtn("后天", () => setDate(now.Date.AddDays(2))));
            quick.Children.Add(SmallBtn("下周一", () => setDate(now.Date.AddDays(toMon))));
            quick.Children.Add(SmallBtn("一周后", () => setDate(now.Date.AddDays(7))));
            sp.Children.Add(quick);
            sp.Children.Add(cal);

            var tr = new WrapPanel();
            tr.Children.Add(new TextBlock { Text = "时间", Foreground = Dim, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
            timeBox.Margin = new Thickness(0, 0, 6, 4);
            tr.Children.Add(timeBox);
            foreach (var t in new[] { "09:00", "12:00", "18:00", "23:59" })
            {
                string tt = t;
                tr.Children.Add(SmallBtn(tt, () => timeBox.Text = tt));
            }
            sp.Children.Add(tr);
            sp.Children.Add(preview);

            var br = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            br.Children.Add(SmallBtn("清除", () => { pop.IsOpen = false; onResult(null); }));
            br.Children.Add(SmallBtn("取消", () => pop.IsOpen = false));
            var okb = SmallBtn("确定", ok);
            okb.Background = B("#2F5D8A");
            okb.MouseLeave += (s, e) => okb.Background = B("#2F5D8A");
            br.Children.Add(okb);
            sp.Children.Add(br);

            pop.Child = new Border
            {
                Background = B("#FFF9FAFB"), BorderBrush = B("#FFD9DDE3"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Child = sp
            };
            upd();
            duePopupOpen = true;
            pop.Closed += (s, e) => duePopupOpen = false;
            pop.IsOpen = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { timeBox.Focus(); timeBox.SelectAll(); }));
        }

        UIElement MakeRow(TodoItem it, string q)
        {
            double fs = S.FontSize, rh = RowHeight();
            var row = new Grid { Height = rh, Background = Brushes.Transparent, Tag = it };
            AddColumns(row);

            var bg = new Border { CornerRadius = new CornerRadius(7) };
            Grid.SetColumnSpan(bg, 6);
            row.Children.Add(bg);

            // 勾选框
            double bs = Math.Round(fs * 0.95);
            var box = new Border
            {
                Width = bs, Height = bs, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1.5),
                BorderBrush = it.Done ? Gray : White, Background = it.Done ? (Brush)DoneBox : Brushes.Transparent,
                Margin = new Thickness(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand,
                ToolTip = it.Done ? "标为未完成" : "标为完成"
            };
            if (it.Done)
                box.Child = new TextBlock
                {
                    Text = "", FontFamily = Icons, FontSize = Math.Max(8, bs * 0.7), Foreground = Accent,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
            box.MouseLeftButtonDown += (s, e) => e.Handled = true;
            box.MouseLeftButtonUp += (s, e) => { e.Handled = true; Toggle(it); };
            row.Children.Add(box);

            // 文本（已完成：变灰 + 删除线）
            var tb = new TextBlock
            {
                FontSize = fs, Foreground = it.Done ? Gray : White, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap
            };
            if (it.Done) tb.TextDecorations = TextDecorations.Strikethrough;
            FillText(tb, it.Text ?? "", q, it.Done);
            var due = ParseT(it.Due);
            tb.ToolTip = (it.Text ?? "") + "\n创建：" + it.Created
                + (due.HasValue ? "\n目标：" + due.Value.ToString("yyyy-MM-dd HH:mm") + (it.Done ? "" : "（" + Remain(due.Value) + "）") : "")
                + (it.Done && it.DoneAt != null ? "\n完成：" + it.DoneAt : "")
                + (HasImgs(it) ? "\n图片：" + it.Images.Count + " 张" : "");

            // 内容单元格：文字 + 右侧图片缩略图
            var cell = new DockPanel { LastChildFill = true, Background = Brushes.Transparent };
            if (HasImgs(it))
            {
                var tp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 2, 0) };
                int th = (int)Math.Max(10, rh - 8);
                const int maxShow = 3;
                for (int k = 0; k < it.Images.Count && k < maxShow; k++)
                {
                    int kk = k;
                    var bmp = Thumb(it.Images[k], th);
                    UIElement el = bmp != null
                        ? (UIElement)new Image { Source = bmp, Height = th, MaxWidth = th * 2, Stretch = Stretch.Uniform }
                        : new TextBlock { Text = "", FontFamily = Icons, FontSize = th * 0.6, Foreground = Gray, Width = th, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    var bd = new Border
                    {
                        Child = el, Margin = new Thickness(3, 0, 0, 0), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                        BorderBrush = B("#FFD9DDE3"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                        ToolTip = bmp != null ? "点击查看大图" : "图片文件丢失"
                    };
                    if (it.Done) bd.Opacity = 0.45;
                    bd.MouseLeftButtonDown += (s, e) => e.Handled = true;
                    bd.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenViewer(it, kk); };
                    tp.Children.Add(bd);
                }
                if (it.Images.Count > maxShow)
                {
                    var more = new TextBlock
                    {
                        Text = "+" + (it.Images.Count - maxShow), Foreground = Dim, FontSize = TimeFs(),
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Hand
                    };
                    more.MouseLeftButtonDown += (s, e) => e.Handled = true;
                    more.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenViewer(it, maxShow); };
                    tp.Children.Add(more);
                }
                DockPanel.SetDock(tp, Dock.Right);
                cell.Children.Add(tp);
            }
            tb.Margin = new Thickness(3, 0, 3, 0);
            cell.Children.Add(tb);
            cell.MouseLeftButtonDown += (s, e) =>
            {
                // 首次点击也留在内容区，避免被窗口拖动抢走，导致双击不稳定。
                e.Handled = true;
                if (e.ClickCount == 2 && !S.Locked) BeginEdit(it, row, cell);
            };
            Grid.SetColumn(cell, 1);
            row.Children.Add(cell);

            // 创建时间 / 完成时间（自动记录）
            string c = ShortTime(it.Created), d = it.Done ? ShortTime(it.DoneAt) : "";
            var ct = new TextBlock
            {
                Text = c, FontSize = TimeFs(), Foreground = Dim,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = string.IsNullOrEmpty(it.Created) ? null : "创建：" + it.Created
            };
            Grid.SetColumn(ct, 2);
            row.Children.Add(ct);
            var dt = new TextBlock
            {
                Text = d.Length > 0 ? d : "—", FontSize = TimeFs(), Foreground = d.Length > 0 ? Dim : HintFg,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = it.Done && !string.IsNullOrEmpty(it.DoneAt) ? "完成：" + it.DoneAt : "未完成"
            };
            Grid.SetColumn(dt, 4);
            row.Children.Add(dt);

            // 目标完成时间：逾期红色，24 小时内橙色；解锁时点击可设置
            Brush dueFg = HintFg;
            if (due.HasValue)
            {
                if (it.Done) dueFg = Gray;
                else
                {
                    double h = (due.Value - DateTime.Now).TotalHours;
                    dueFg = h < 0 ? Red : h < 24 ? LockOn : Dim;
                }
            }
            var dueText = new TextBlock
            {
                Text = due.HasValue ? ShortTime(it.Due) : "—", FontSize = TimeFs(), Foreground = dueFg,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            if (due.HasValue && !it.Done && due.Value < DateTime.Now) dueText.FontWeight = FontWeights.Bold;
            var dueCell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(3), Child = dueText, Margin = new Thickness(2, 3, 2, 3) };
            string dueTip = due.HasValue ? "目标：" + due.Value.ToString("yyyy-MM-dd HH:mm") + (it.Done ? "" : "\n" + Remain(due.Value)) : "未设置目标时间";
            if (!S.Locked)
            {
                dueTip += "\n点击设置";
                dueCell.Cursor = Cursors.Hand;
                dueCell.MouseEnter += (s, e) => dueCell.Background = IconHover;
                dueCell.MouseLeave += (s, e) => dueCell.Background = Brushes.Transparent;
                dueCell.MouseLeftButtonDown += (s, e) => e.Handled = true;
                dueCell.MouseLeftButtonUp += (s, e) => { e.Handled = true; EditDue(it, dueCell); };
            }
            dueCell.ToolTip = dueTip;
            Grid.SetColumn(dueCell, 3);
            row.Children.Add(dueCell);

            // 删除按钮（悬停显示，锁定时不显示）
            var del = FlatButton("", Icons, Math.Max(9, fs * 0.7), null, () => DeleteItem(it));
            del.Visibility = Visibility.Collapsed;
            del.HorizontalAlignment = HorizontalAlignment.Center;
            del.ToolTip = "删除";
            Grid.SetColumn(del, 5);
            row.Children.Add(del);

            row.MouseEnter += (s, e) => { bg.Background = RowHover; if (!S.Locked) del.Visibility = Visibility.Visible; };
            row.MouseLeave += (s, e) => { bg.Background = null; del.Visibility = Visibility.Collapsed; };

            if (!S.Locked)
            {
                var cm = new ContextMenu();
                var m1 = new MenuItem { Header = "编辑" };
                m1.Click += (s, e) => BeginEdit(it, row, cell);
                var m2 = new MenuItem { Header = it.Done ? "标为未完成" : "标为完成" };
                m2.Click += (s, e) => Toggle(it);
                var m3 = new MenuItem { Header = "删除" };
                m3.Click += (s, e) => DeleteItem(it);
                var m4 = new MenuItem { Header = "设置目标完成时间…" };
                m4.Click += (s, e) => EditDue(it, dueCell);
                var m5 = new MenuItem { Header = "添加图片…" };
                m5.Click += (s, e) => AddImagesTo(it, UploadImages());
                var m6 = new MenuItem { Header = "粘贴图片" };
                m6.Click += (s, e) =>
                {
                    var n = ImportClipboard();
                    if (n.Count == 0) Ask("剪贴板里没有图片。", MessageBoxButton.OK, MessageBoxImage.Information);
                    AddImagesTo(it, n);
                };
                var m7 = new MenuItem { Header = "查看图片", IsEnabled = HasImgs(it) };
                m7.Click += (s, e) => OpenViewer(it, 0);
                cm.Items.Add(m1); cm.Items.Add(m4); cm.Items.Add(new Separator());
                cm.Items.Add(m5); cm.Items.Add(m6); cm.Items.Add(m7); cm.Items.Add(new Separator());
                cm.Items.Add(m2); cm.Items.Add(m3);
                row.ContextMenu = cm;
            }
            return row;
        }

        void FillText(TextBlock tb, string text, string q, bool done)
        {
            if (q.Length == 0) { tb.Inlines.Add(MkRun(text, done, false)); return; }
            int i = 0;
            while (i < text.Length)
            {
                int k = text.IndexOf(q, i, StringComparison.OrdinalIgnoreCase);
                if (k < 0) { tb.Inlines.Add(MkRun(text.Substring(i), done, false)); break; }
                if (k > i) tb.Inlines.Add(MkRun(text.Substring(i, k - i), done, false));
                tb.Inlines.Add(MkRun(text.Substring(k, q.Length), done, true));
                i = k + q.Length;
            }
        }

        Run MkRun(string s, bool done, bool hl)
        {
            var r = new Run(s);
            if (done) r.TextDecorations = TextDecorations.Strikethrough;
            if (hl) { r.Background = HlBg; r.Foreground = HlFg; }
            return r;
        }

        void EditDue(TodoItem it, FrameworkElement anchor)
        {
            ShowDuePicker(anchor, it.Due, v =>
            {
                it.Due = v;
                SaveItems();
                Rebuild(true);
            });
        }

        void BeginEdit(TodoItem it, Grid row, FrameworkElement tb)
        {
            if (S.Locked || editing) return;
            editing = true;
            var box = MakeTextBox(S.FontSize);
            box.Text = it.Text ?? "";
            box.Margin = new Thickness(0, 1, 0, 1);
            box.Padding = new Thickness(3, 0, 3, 0);
            box.Background = B("#EEF4FF");
            Grid.SetColumn(box, 1);
            tb.Visibility = Visibility.Collapsed;
            row.Children.Add(box);
            bool finished = false;
            Action<bool> finish = commit =>
            {
                if (finished) return;
                finished = true;
                editing = false;
                if (commit)
                {
                    var t = box.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                    if ((t.Length > 0 || HasImgs(it)) && t != it.Text) { it.Text = t; SaveItems(); }
                }
                Dispatcher.BeginInvoke(new Action(() => Rebuild(false)));
            };
            box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; finish(true); }
                else if (e.Key == Key.Escape) { e.Handled = true; finish(false); }
            };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.V || (Keyboard.Modifiers & ModifierKeys.Control) == 0 || ClipHasText()) return;
                var n = ImportClipboard();
                if (n.Count == 0) return;
                e.Handled = true;
                if (it.Images == null) it.Images = new List<string>();
                it.Images.AddRange(n);
                finish(true);
                SaveItems();
            };
            box.LostKeyboardFocus += (s, e) => finish(true);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                Activate();
                box.Focus();
                Keyboard.Focus(box);
                box.SelectAll();
            }));
        }

        void UpdateFade()
        {
            if (scroll == null) return;
            double h = scroll.ActualHeight;
            if (h <= 1) return;
            bool top = scroll.VerticalOffset > 0.5;
            bool bot = scroll.VerticalOffset < scroll.ScrollableHeight - 0.5;
            if (!top && !bot) { scroll.OpacityMask = null; return; }
            double f = Math.Min(RowHeight() * 2.2, h * 0.4) / h;
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            if (top)
            {
                g.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0, 0, 0), 0));
                g.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, 0, 0, 0), f * 0.5));
                g.GradientStops.Add(new GradientStop(Colors.Black, f));
            }
            else g.GradientStops.Add(new GradientStop(Colors.Black, 0));
            if (bot)
            {
                g.GradientStops.Add(new GradientStop(Colors.Black, 1 - f * 0.5));
                g.GradientStops.Add(new GradientStop(Color.FromArgb(0x40, 0, 0, 0), 1));
            }
            else g.GradientStops.Add(new GradientStop(Colors.Black, 1));
            g.Freeze();
            scroll.OpacityMask = g;
        }

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (!S.Locked) SetFont(S.FontSize + (e.Delta > 0 ? 1 : -1));
                return;
            }
            int steps = Math.Max(1, Math.Abs(e.Delta) / 120);
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset - Math.Sign(e.Delta) * RowHeight() * steps);
        }

        void UpdateHeader()
        {
            bool show = hovering || searchBox.Text.Length > 0 || searchBox.IsKeyboardFocused
                        || settingsPanel.Visibility == Visibility.Visible;
            header.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(160)));
        }

        // ================= 操作 =================

        void AddFromInput()
        {
            if (S.Locked) return;
            var lines = inputBox.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                     .Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count == 0 && pendingImgs.Count == 0) return;
            if (lines.Count == 0) lines.Add("");   // 只有图片、没有文字
            TodoItem last = null;
            foreach (var t in lines)
            {
                last = new TodoItem { Id = Guid.NewGuid().ToString("N"), Text = t, Done = false, Created = Now(), Due = pendingDue };
                items.Add(last);
            }
            if (pendingImgs.Count > 0)
            {
                last.Images = new List<string>(pendingImgs);
                pendingImgs.Clear();
                UpdatePending();
            }
            inputBox.Clear();
            pendingDue = null;
            UpdateDueBtn();
            SaveItems();
            if (searchBox.Text.Length > 0) searchBox.Text = ""; // 会触发 Rebuild
            else Rebuild(true);
        }

        void Toggle(TodoItem it)
        {
            it.Done = !it.Done;
            it.DoneAt = it.Done ? Now() : null;
            SaveItems();
            Rebuild(false);
        }

        void DeleteItem(TodoItem it)
        {
            if (S.Locked) return;
            if (HasImgs(it) && Ask(string.Format("这条待办带有 {0} 张图片，确定删除？", it.Images.Count),
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            items.Remove(it);
            SaveItems();
            if (HasImgs(it)) foreach (var n in it.Images) DeleteImageFile(n);
            Rebuild(false);
        }

        void ClearDone()
        {
            int n = items.Count(i => i.Done);
            if (n == 0) { Ask("没有已完成的待办。", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (Ask(string.Format("确定删除 {0} 条已完成的待办？此操作不可撤销。", n),
                    MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            var gone = items.Where(i => i.Done && HasImgs(i)).SelectMany(i => i.Images).ToList();
            items.RemoveAll(i => i.Done);
            SaveItems();
            foreach (var g in gone) DeleteImageFile(g);
            Rebuild(true);
        }

        void ToggleLock()
        {
            S.Locked = !S.Locked;
            ApplyLock();
            SaveSettings();
            Rebuild(false);
        }

        void ApplyLock()
        {
            var icon = (TextBlock)lockBtn.Child;
            icon.Text = S.Locked ? "" : "";
            icon.Foreground = S.Locked ? LockOn : White;
            lockBtn.ToolTip = S.Locked ? "已锁定（点击解锁）" : "未锁定（点击锁定：禁止移动/缩放/增删）";
            settingsBtn.Visibility = S.Locked ? Visibility.Collapsed : Visibility.Visible;
            inputRow.Visibility = S.Locked ? Visibility.Collapsed : Visibility.Visible;
            ResizeMode = S.Locked ? ResizeMode.NoResize : ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false,
                ResizeBorderThickness = new Thickness(S.Locked ? 0 : 6)
            });
            if (S.Locked && settingsPanel.Visibility == Visibility.Visible) CloseSettings();
            if (trayLockItem != null) trayLockItem.Text = S.Locked ? "解锁" : "锁定";
        }

        void ApplyOpacity()
        {
            // Codex 风格的暖白纸张背景：仍由设置中的不透明度控制
            root.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(S.BgOpacity * 255), 255, 255, 255));
        }

        void ApplyFontToInput()
        {
            inputBox.FontSize = S.FontSize;
            inputHint.FontSize = S.FontSize;
            inputWrap.Height = RowHeight();
        }

        void SetFont(double v)
        {
            v = Math.Max(10, Math.Min(36, Math.Round(v)));
            if (v == S.FontSize) return;
            S.FontSize = v;
            ApplyFontToInput();
            Height = CalcHeight();
            if (settingsPanel.Visibility == Visibility.Visible) { SetSlider(fontSlider, v); RefreshSettingsFields(); }
            Rebuild(true);
        }

        void OpenSettings()
        {
            if (!IsVisible) ShowWin();
            RefreshSettingsFields();
            settingsPanel.Visibility = Visibility.Visible;
            UpdateHeader();
        }

        void CloseSettings()
        {
            settingsPanel.Visibility = Visibility.Collapsed;
            SaveSettings();
            UpdateHeader();
        }

        void RefreshSettingsFields()
        {
            SetSlider(fontSlider, S.FontSize);
            SetSlider(rowsSlider, S.Rows);
            SetSlider(opSlider, S.BgOpacity * 100);
            xBox.Text = ((int)Math.Round(Left)).ToString();
            yBox.Text = ((int)Math.Round(Top)).ToString();
            wBox.Text = ((int)Math.Round(Width)).ToString();
            hBox.Text = ((int)Math.Round(Height)).ToString();
            dirText.Text = S.DataDir;
        }

        void ApplyPosFields()
        {
            double x, y, w, h;
            if (double.TryParse(xBox.Text, out x)) Left = x;
            if (double.TryParse(yBox.Text, out y)) Top = y;
            if (double.TryParse(wBox.Text, out w)) Width = Math.Max(MinWidth, w);
            if (double.TryParse(hBox.Text, out h)) Height = Math.Max(MinHeight, h);
            ClampToScreen();
            RefreshSettingsFields();
            SaveSettings();
        }

        void ChooseDataDir()
        {
            using (var dlg = new WF.FolderBrowserDialog())
            {
                dlg.Description = "选择历史待办的存储目录（数据文件为 todos.json）";
                dlg.ShowNewFolderButton = true;
                if (Directory.Exists(S.DataDir)) dlg.SelectedPath = S.DataDir;
                var owner = new Win32Owner { Handle = new WindowInteropHelper(this).Handle };
                WF.DialogResult dr;
                modalDepth++;
                try { dr = dlg.ShowDialog(owner); } finally { modalDepth--; }
                if (dr != WF.DialogResult.OK) return;
                string nd = dlg.SelectedPath;
                if (string.Equals(Path.GetFullPath(nd).TrimEnd('\\'), Path.GetFullPath(S.DataDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;

                string np = Path.Combine(nd, "todos.json");
                if (File.Exists(np))
                {
                    var r = Ask(
                        "该目录中已有待办数据（todos.json）。\n\n" +
                        "是：直接使用该目录中的数据\n" +
                        "否：把当前待办与该目录数据合并\n" +
                        "取消：不更改目录\n\n（原目录中的数据会保留，不会被删除）",
                        MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (r == MessageBoxResult.Cancel) return;
                    var other = ReadItems(np);
                    if (other == null) return;
                    if (r == MessageBoxResult.Yes) items = other;
                    else
                    {
                        var ids = new HashSet<string>(other.Select(i => i.Id));
                        items = other.Concat(items.Where(i => !ids.Contains(i.Id)))
                                     .OrderBy(i => i.Created ?? "").ToList();
                    }
                }
                // 把图片一并复制到新目录（原目录的文件保留）
                string oldImg = ImgDir, newImg = Path.Combine(nd, "images");
                foreach (var n in items.Where(HasImgs).SelectMany(i => i.Images).Concat(pendingImgs))
                {
                    try
                    {
                        string src = Path.Combine(oldImg, n), dst = Path.Combine(newImg, n);
                        if (File.Exists(src) && !File.Exists(dst)) { Directory.CreateDirectory(newImg); File.Copy(src, dst); }
                    }
                    catch { }
                }
                thumbCache.Clear();
                S.DataDir = nd;
                SaveItems();
                SaveSettings();
                dirText.Text = S.DataDir;
                Rebuild(true);
            }
        }

        void OpenDataDir()
        {
            try
            {
                Directory.CreateDirectory(S.DataDir);
                Process.Start("explorer.exe", "\"" + S.DataDir + "\"");
            }
            catch (Exception ex) { Ask(ex.Message, MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        MessageBoxResult Ask(string msg, MessageBoxButton btn, MessageBoxImage img)
        {
            modalDepth++;
            try { return MessageBox.Show(this, msg, "桌面待办", btn, img); }
            finally { modalDepth--; }
        }

        // ================= 层级 / 自启动 =================

        IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // 点击浮窗等操作想把它提到最前时，改为保持在“桌面之上、其他窗口之下”
            if (msg == WM_WINDOWPOSCHANGING && S.BottomMost && !peek && !selfZ && modalDepth == 0)
            {
                var wp = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
                if ((wp.flags & SWP_NOZORDER) == 0)
                {
                    IntPtr after;
                    if (TargetSlot(out after)) wp.hwndInsertAfter = after;
                    else wp.flags |= SWP_NOZORDER;   // 已经在正确位置
                    Marshal.StructureToPtr(wp, lParam, false);
                }
            }
            return IntPtr.Zero;
        }

        static string ClassOf(IntPtr h)
        {
            var sb = new StringBuilder(64);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        static bool IsDesktopWnd(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            string c = ClassOf(h);
            return c == "Progman" || c == "WorkerW";
        }

        // 承载桌面图标的窗口：前台是桌面时取前台窗口，否则找含 SHELLDLL_DefView 的 Progman / WorkerW
        static IntPtr DesktopHost()
        {
            var fg = GetForegroundWindow();
            if (IsDesktopWnd(fg)) return fg;
            var pm = FindWindow("Progman", null);
            if (pm != IntPtr.Zero && FindWindowEx(pm, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return pm;
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return w;
            return pm;
        }

        // 计算应该插在哪个窗口之后（紧贴桌面上方）；返回 false 表示已经在正确位置
        bool TargetSlot(out IntPtr after)
        {
            after = HWND_TOP;
            var host = DesktopHost();
            if (host == IntPtr.Zero || hwnd == IntPtr.Zero) return false;
            var prev = GetWindow(host, GW_HWNDPREV);
            if (prev == hwnd) return false;
            after = prev == IntPtr.Zero ? HWND_TOP : prev;
            return true;
        }

        // 浮窗被压到桌面下面（看不见）时，把它放回桌面正上方
        void EnsureOnDesktop()
        {
            if (!S.BottomMost || peek || modalDepth > 0 || hwnd == IntPtr.Zero || !IsVisible) return;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            var host = DesktopHost();
            if (host == IntPtr.Zero) return;
            // 从浮窗往下找，找到桌面窗口说明浮窗在桌面之上，无需处理
            int guard = 0;
            for (var w = GetWindow(hwnd, GW_HWNDNEXT); w != IntPtr.Zero && guard < 5000; w = GetWindow(w, GW_HWNDNEXT), guard++)
                if (w == host) return;
            PlaceOnDesktop();
        }

        void PlaceOnDesktop()
        {
            IntPtr after;
            if (!TargetSlot(out after)) return;
            selfZ = true;
            try { SetWindowPos(hwnd, after, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); }
            finally { selfZ = false; }
        }

        void ApplyZOrder()
        {
            Topmost = !S.BottomMost;
            if (S.BottomMost && hwnd != IntPtr.Zero && !peek) PlaceOnDesktop();
            if (trayBottomItem != null) trayBottomItem.Checked = S.BottomMost;
        }

        void ToggleBottomMost()
        {
            S.BottomMost = !S.BottomMost;
            peek = false;
            ApplyZOrder();
            SaveSettings();
        }

        static bool IsAutoStart()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var v = k == null ? null : k.GetValue(RunName) as string;
                    return v != null && v.Trim('"').Equals(ExePath, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        void ToggleAutoStart()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (IsAutoStart()) k.DeleteValue(RunName, false);
                    else k.SetValue(RunName, "\"" + ExePath + "\"");
                }
            }
            catch (Exception ex) { Ask("设置开机自启动失败：\n" + ex.Message, MessageBoxButton.OK, MessageBoxImage.Error); }
            if (trayAutoItem != null) trayAutoItem.Checked = IsAutoStart();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                searchBox.Focus();
                searchBox.SelectAll();
                UpdateHeader();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (settingsPanel.Visibility == Visibility.Visible) CloseSettings();
                else if (searchBox.Text.Length > 0) searchBox.Text = "";
                else Keyboard.ClearFocus();
                UpdateHeader();
            }
        }

        void ClampToScreen()
        {
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
            if (Left + Width < vl + 40 || Left > vl + vw - 40 || Top < vt - 10 || Top > vt + vh - 40)
            {
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 24;
                Top = wa.Top + 80;
            }
        }

        // ================= 托盘 =================

        void BuildTray()
        {
            tray = new WF.NotifyIcon { Text = "桌面待办", Icon = MakeIcon(), Visible = true };
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("显示到最前（临时）", null, (s, e) => ShowWin());
            menu.Items.Add("隐藏", null, (s, e) => Hide());
            trayLockItem = new WF.ToolStripMenuItem("锁定", null, (s, e) => ToggleLock());
            menu.Items.Add(trayLockItem);
            menu.Items.Add("设置…", null, (s, e) => { ShowWin(); OpenSettings(); });
            menu.Items.Add(new WF.ToolStripSeparator());
            trayBottomItem = new WF.ToolStripMenuItem("始终置顶（所有窗口上方）", null, (s, e) => ToggleBottomMost());
            trayAutoItem = new WF.ToolStripMenuItem("开机自启动", null, (s, e) => ToggleAutoStart());
            menu.Items.Add(trayBottomItem);
            menu.Items.Add(trayAutoItem);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => Close());
            menu.Opening += (s, e) =>
            {
                trayLockItem.Text = S.Locked ? "解锁" : "锁定";
                trayBottomItem.Checked = S.BottomMost;
                trayAutoItem.Checked = IsAutoStart();
            };
            tray.ContextMenuStrip = menu;
            // 左键单击：隐藏时显示；被其他窗口挡住时临时显示到最前；已在最前则隐藏
            tray.MouseClick += (s, e) =>
            {
                if (e.Button != WF.MouseButtons.Left) return;
                if (IsVisible && (peek || !S.BottomMost)) Hide(); else ShowWin();
            };
        }

        static D.Icon MakeIcon()
        {
            var bmp = new D.Bitmap(32, 32);
            using (var g = D.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(D.Color.Transparent);
                using (var br = new D.SolidBrush(D.Color.Black)) g.FillRectangle(br, 1, 1, 30, 30);
                using (var pen = new D.Pen(D.Color.FromArgb(200, 255, 255, 255), 2f)) g.DrawRectangle(pen, 2, 2, 27, 27);
                using (var pen = new D.Pen(D.Color.White, 3.5f))
                    g.DrawLines(pen, new[] { new D.PointF(8, 16), new D.PointF(14, 22), new D.PointF(24, 9) });
            }
            return D.Icon.FromHandle(bmp.GetHicon());
        }

        void ToggleVisible()
        {
            if (IsVisible) Hide(); else ShowWin();
        }

        void ShowWin()
        {
            Show();
            if (S.BottomMost)
            {
                // 兼容旧设置：关闭“始终置顶”时，托盘显示仍临时置前
                peek = true;
                Topmost = true;
                Topmost = false;
            }
            else Topmost = true;
            Activate();
        }

        void HideToTray()
        {
            Hide();
            if (!trayTipShown && tray != null)
            {
                trayTipShown = true;
                tray.ShowBalloonTip(2500, "桌面待办", "已隐藏到托盘，单击托盘图标即可重新显示。", WF.ToolTipIcon.Info);
            }
        }

        // ================= 存储 =================

        void ScheduleSave()
        {
            if (saveTimer == null) return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        void LoadSettings()
        {
            S = null;
            try
            {
                if (File.Exists(settingsPath))
                    S = json.Deserialize<AppSettings>(File.ReadAllText(settingsPath, Encoding.UTF8));
            }
            catch { }
            if (S == null) S = new AppSettings();
            if (string.IsNullOrEmpty(S.DataDir)) S.DataDir = Path.Combine(exeDir, "data");
            S.FontSize = Math.Max(10, Math.Min(36, S.FontSize <= 0 ? 15 : S.FontSize));
            S.Rows = Math.Max(3, Math.Min(30, S.Rows <= 0 ? 10 : S.Rows));
            S.BgOpacity = Math.Max(0.3, Math.Min(1, S.BgOpacity <= 0 ? 0.88 : S.BgOpacity));
            S.Width = Math.Max(200, S.Width <= 0 ? 300 : S.Width);
        }

        void SaveSettings()
        {
            if (S == null) return;
            if (WindowState == WindowState.Normal && !double.IsNaN(Left))
            {
                S.Left = Left; S.Top = Top;
                if (!double.IsNaN(Width)) S.Width = Width;
                if (!double.IsNaN(Height)) S.Height = Height;
            }
            WriteAtomic(settingsPath, json.Serialize(S));
        }

        void LoadItems()
        {
            var r = File.Exists(DataPath) ? ReadItems(DataPath) : new List<TodoItem>();
            items = r ?? new List<TodoItem>();
        }

        List<TodoItem> ReadItems(string path)
        {
            try
            {
                var list = json.Deserialize<List<TodoItem>>(File.ReadAllText(path, Encoding.UTF8)) ?? new List<TodoItem>();
                foreach (var i in list)
                {
                    if (string.IsNullOrEmpty(i.Id)) i.Id = Guid.NewGuid().ToString("N");
                    if (i.Created == null) i.Created = "";
                }
                return list;
            }
            catch (Exception ex)
            {
                // 文件损坏时备份，避免被覆盖
                string bak = path + ".broken-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                try { File.Copy(path, bak, true); } catch { }
                MessageBox.Show("读取待办数据失败，已备份为：\n" + bak + "\n\n" + ex.Message, "桌面待办",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }
        }

        void SaveItems()
        {
            try { Directory.CreateDirectory(S.DataDir); } catch { }
            WriteAtomic(DataPath, json.Serialize(items));
        }

        void WriteAtomic(string path, string text)
        {
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                if (!saveErrorShown)
                {
                    saveErrorShown = true;
                    MessageBox.Show("保存失败：" + path + "\n\n" + ex.Message + "\n\n请在设置中更换存储目录。", "桌面待办",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
