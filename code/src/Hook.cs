// Gaea 3 中文翻译插件（.NET 启动钩子 StartupHook）
// 不修改 Gaea 任何文件：由启动脚本注入本程序集，在进程内把界面英文文本替换为中文。
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

public static class StartupHook
{
    static Dictionary<string, string> s_map = new Dictionary<string, string>(StringComparer.Ordinal);
    static Dictionary<string, string> s_mapCI = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    // 反向表：中文 -> 英文，用于"还原英文"热切换
    static Dictionary<string, string> s_rev = new Dictionary<string, string>(StringComparer.Ordinal);
    // 节点名单独一张表，可单独开关
    static Dictionary<string, string> s_nodeMap = new Dictionary<string, string>(StringComparer.Ordinal);
    static Dictionary<string, string> s_nodeRev = new Dictionary<string, string>(StringComparer.Ordinal);
    static bool s_nodeOn = true;
    static string s_mode = "zh";
    static bool s_debug;
    // 前缀替换：处理带动态数值的文本，如 "Interface Scale (100%)"、"Monitor 0 (Primary)"
    static readonly string[][] s_prefixes = new string[][]
    {
        new[] { "Interface Scale", "界面缩放" },
        new[] { "Monitor ", "显示器 " },
        new[] { "Native (Score:", "原生 (评分:" },
        new[] { "CUDA (Score:", "CUDA (评分:" }
    };
    // 后缀替换：处理带动态版本号/文件名的标题，如 "Gaea 3.0 (2820) - Untitled"
    static readonly string[][] s_suffixes = new string[][]
    {
        new[] { " - Untitled", " - 未命名" },
        new[] { " Community", " 社区版" }
    };
    static string s_dir;
    static bool s_installed;

    public static void Initialize()
    {
        try
        {
            // 只作用于主程序 Gaea，不影响 Gaea.Swarm / 引擎等子进程
            var entry = System.Reflection.Assembly.GetEntryAssembly();
            var entryName = entry != null ? entry.GetName().Name : null;
            if (!string.Equals(entryName, "Gaea", StringComparison.OrdinalIgnoreCase))
                return;

            s_dir = AppContext.BaseDirectory;
            var asmPath = typeof(StartupHook).Assembly.Location;
            if (!string.IsNullOrEmpty(asmPath))
            {
                var asmDir = Path.GetDirectoryName(asmPath);
                if (!string.IsNullOrEmpty(asmDir) && File.Exists(Path.Combine(asmDir, "translations.json")))
                    s_dir = asmDir;
            }
            LoadDictionary();
            s_debug = File.Exists(Path.Combine(s_dir, "debug.txt"));
            CheckMode();
            Log("hook loaded, entries=" + s_map.Count + ", mode=" + s_mode + ", dir=" + s_dir);

            var th = new System.Threading.Thread(Bootstrap) { IsBackground = true };
            th.SetApartmentState(System.Threading.ApartmentState.STA);
            th.Start();
        }
        catch (Exception ex)
        {
            Log("Initialize error: " + ex);
        }
    }

    static void Bootstrap()
    {
        try
        {
            for (int i = 0; i < 1200; i++)
            {
                if (Application.Current != null) break;
                System.Threading.Thread.Sleep(100);
            }
            var app = Application.Current;
            if (app == null) { Log("no Application"); return; }

            app.Dispatcher.Invoke(new Action(() =>
            {
                Install(app);
            }), DispatcherPriority.Send);
        }
        catch (Exception ex)
        {
            Log("Bootstrap error: " + ex);
        }
    }

    static void Install(Application app)
    {
        if (s_installed) return;
        s_installed = true;

        // 所有元素一加载就翻译（含弹出菜单、对话框）
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnLoaded), true);

        // 右键菜单：内容在独立窗口里，展开时整棵子树补翻一次
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
            new RoutedEventHandler(OnMenuOpened), true);

        // 周期性扫描已打开的窗口，兜住绑定后才出现的文本
        var timer = new DispatcherTimer(DispatcherPriority.Background, app.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(900)
        };
        timer.Tick += (s, e) => { CheckMode(); Sweep(); };
        timer.Start();

        foreach (Window w in app.Windows) TranslateTree(w, 0);
        Log("installed");
    }

    static void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var fe = sender as FrameworkElement;
            if (fe != null) TranslateElement(fe);
        }
        catch { }
    }

    static void OnMenuOpened(object sender, RoutedEventArgs e)
    {
        try
        {
            var cm = sender as ContextMenu;
            if (cm == null) return;
            TranslateTree(cm, 0);
            cm.Dispatcher.BeginInvoke(new Action(() => TranslateTree(cm, 0)),
                DispatcherPriority.Loaded);
        }
        catch { }
    }

    static void CheckMode()
    {
        try
        {
            var path = Path.Combine(s_dir, "ui_lang.txt");
            if (!File.Exists(path)) return;
            var v = File.ReadAllText(path, Encoding.UTF8).Trim().ToLowerInvariant();
            if (v != "zh" && v != "en") return;
            if (v != s_mode)
            {
                s_mode = v;
                Log("mode -> " + s_mode);
            }

            var np = Path.Combine(s_dir, "node_lang.txt");
            if (File.Exists(np))
            {
                var nv = File.ReadAllText(np, Encoding.UTF8).Trim().ToLowerInvariant();
                if (nv == "on" || nv == "off")
                {
                    var on = nv == "on";
                    if (on != s_nodeOn)
                    {
                        s_nodeOn = on;
                        Log("node translation -> " + nv);
                    }
                }
            }
        }
        catch { }
    }

    static void Sweep()
    {
        try
        {
            var app = Application.Current;
            if (app == null) return;
            foreach (Window w in app.Windows) TranslateTree(w, 0);
        }
        catch { }
    }

    static void TranslateTree(DependencyObject root, int depth)
    {
        if (root == null || depth > 400) return;

        // 单个元素失败不影响兄弟节点
        try
        {
            var fe = root as FrameworkElement;
            if (fe != null) TranslateElement(fe);
        }
        catch { }

        try
        {
            // 展开中的弹出菜单/下拉框：内容在独立窗口，需要单独进入
            var pop = root as Popup;
            if (pop != null && pop.IsOpen && pop.Child != null)
                TranslateTree(pop.Child, depth + 1);
        }
        catch { }

        int n = 0;
        try { n = VisualTreeHelper.GetChildrenCount(root); } catch { return; }
        for (int i = 0; i < n; i++)
        {
            DependencyObject child = null;
            try { child = VisualTreeHelper.GetChild(root, i); } catch { }
            if (child != null) TranslateTree(child, depth + 1);
        }
    }

    static void TranslateElement(FrameworkElement fe)
    {
        try
        {
            if (fe is TextBlock tb) TranslateTextBlock(tb);
            else if (fe is AccessText at)
            {
                var t = T(at.Text);
                if (t != null) { DropBinding(at, AccessText.TextProperty); at.Text = t; }
            }
            else if (fe is Window w) { var t = T(w.Title); if (t != null) w.Title = t; }

            if (fe is HeaderedContentControl hcc)
            {
                if (hcc.Header is string hs) { var t = T(hs); if (t != null) hcc.Header = t; }
            }
            else if (fe is HeaderedItemsControl hic)
            {
                if (hic.Header is string hs) { var t = T(hs); if (t != null) hic.Header = t; }
            }

            if (fe is ContentControl cc && !(fe is TextBlock))
            {
                if (cc.Content is string cs) { var t = T(cs); if (t != null) cc.Content = t; }
            }

            object tip = fe.ToolTip;
            if (tip is string ts) { var t = T(ts); if (t != null) fe.ToolTip = t; }
            else if (tip is TextBlock tbt) TranslateTextBlock(tbt);
        }
        catch { }
    }

    static void TranslateTextBlock(TextBlock tb)
    {
        try
        {
            var inlines = tb.Inlines;
            string text = null;
            if (inlines != null && inlines.Count == 1 && inlines.FirstInline is Run r0) text = r0.Text;
            else if (inlines == null || inlines.Count == 0) text = tb.Text;

            if (!string.IsNullOrEmpty(text))
            {
                var t = T(text);
                if (s_debug) Log("tb \"" + text + "\" -> " + (t ?? "null"));
                if (t != null)
                {
                    // 停靠面板页签这类由数据模型驱动的标题：改模型，避免被绑定刷回
                    if (TrySetSourceText(tb, text, t)) return;

                    if (inlines != null && inlines.Count > 1)
                    {
                        foreach (var inl in inlines)
                        {
                            var rr = inl as Run;
                            if (rr == null) continue;
                            var tt = T(rr.Text);
                            if (tt != null) rr.Text = tt;
                        }
                        return;
                    }

                    if (!RebindWithTranslator(tb)) DropBinding(tb, TextBlock.TextProperty);
                    if (inlines != null && inlines.Count == 1 && inlines.FirstInline is Run r1) r1.Text = t;
                    else tb.Text = t;
                    return;
                }
            }

            if (inlines != null && inlines.Count > 1)
            {
                foreach (var inl in inlines)
                {
                    var run = inl as Run;
                    if (run == null) continue;
                    var t = T(run.Text);
                    if (t != null) run.Text = t;
                }
            }
        }
        catch { }
    }

    // 直接改数据源上的文本属性（Title / Header / Content / Name）
    static bool TrySetSourceText(TextBlock tb, string original, string translated)
    {
        try
        {
            var dc = tb.DataContext;
            if (dc == null) return false;
            var type = dc.GetType();
            foreach (var name in new[] { "Title", "Header", "Content", "Name" })
            {
                var pi = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (pi == null || pi.PropertyType != typeof(string) || !pi.CanWrite) continue;
                var cur = pi.GetValue(dc) as string;
                if (!string.Equals(cur, original, StringComparison.Ordinal)) continue;
                pi.SetValue(dc, translated);
                return true;
            }
        }
        catch { }
        return false;
    }

    // 把 TextBlock.Text 的绑定换成"同源 + 翻译转换器"的绑定
    static bool RebindWithTranslator(TextBlock tb)
    {
        try
        {
            var be = BindingOperations.GetBinding(tb, TextBlock.TextProperty);
            if (be == null) return false;
            if (be.Converter is TrConverter) return true;

            var nb = new Binding();
            if (be.Path != null) nb.Path = new PropertyPath(be.Path.Path);
            if (be.Source != null) nb.Source = be.Source;
            else if (be.RelativeSource != null) nb.RelativeSource = be.RelativeSource;
            else if (!string.IsNullOrEmpty(be.ElementName)) nb.ElementName = be.ElementName;
            else return false;
            nb.Mode = BindingMode.OneWay;
            nb.Converter = new TrConverter();
            BindingOperations.SetBinding(tb, TextBlock.TextProperty, nb);
            return true;
        }
        catch { return false; }
    }

    // 文本若被绑定到英文 Header，直接赋值会被绑定覆盖，先解绑
    static void DropBinding(System.Windows.DependencyObject o, System.Windows.DependencyProperty dp)
    {
        try
        {
            if (BindingOperations.GetBindingExpressionBase(o, dp) != null)
                BindingOperations.ClearBinding(o, dp);
        }
        catch { }
    }

    internal static string Translate(string s) { return T(s); }

    static string T(string s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        if (s_mode == "en") return TEn(s);

        // 候选写法：原文 / 去空白 / 去菜单下划线 / 去下划线后再去空白
        var cands = new List<string>(4);
        cands.Add(s);
        var trimmed = s.Trim();
        if (!string.Equals(trimmed, s, StringComparison.Ordinal)) cands.Add(trimmed);
        if (s.IndexOf('_') >= 0)
        {
            var clean = s.Replace("_", "");
            if (!cands.Contains(clean)) cands.Add(clean);
            var cleanTrim = clean.Trim();
            if (!cands.Contains(cleanTrim)) cands.Add(cleanTrim);
        }

        foreach (var c in cands)
        {
            var hit = LookupExact(c);
            if (hit != null) return hit;
        }

        // 节点名（可单独关闭）
        if (s_nodeOn)
        {
            foreach (var c in cands)
            {
                string nh;
                if (s_nodeMap.TryGetValue(c, out nh)) return nh;
            }
        }
        else
        {
            // 已翻译过的节点名，关闭后还原成英文
            foreach (var c in cands)
            {
                string ne;
                if (s_nodeRev.TryGetValue(c, out ne)) return ne;
            }
        }

        // 忽略大小写兜底
        foreach (var c in cands)
        {
            string hit;
            if (s_mapCI.TryGetValue(c, out hit)) return hit;
        }
        return null;
    }

    static string TEn(string s)
    {
        string hit;
        if (s_rev.TryGetValue(s, out hit)) return hit;
        var tr = s.Trim();
        if (!string.Equals(tr, s, StringComparison.Ordinal) && s_rev.TryGetValue(tr, out hit)) return hit;
        if (s.IndexOf('_') >= 0 && s_rev.TryGetValue(s.Replace("_", ""), out hit)) return hit;
        if (s_nodeRev.TryGetValue(s, out hit)) return hit;
        if (s_nodeRev.TryGetValue(tr, out hit)) return hit;
        return null;
    }

    static string LookupExact(string k)
    {
        string hit;
        if (s_map.TryGetValue(k, out hit)) return hit;

        // 省略号容错："Manage License..." 与 "Manage License" 视为同一条
        if (k.EndsWith("...", StringComparison.Ordinal))
        {
            var bk = k.Substring(0, k.Length - 3);
            if (s_map.TryGetValue(bk, out hit)) return hit + "...";
        }
        if (k.EndsWith("\u2026", StringComparison.Ordinal))
        {
            var bk = k.Substring(0, k.Length - 1);
            if (s_map.TryGetValue(bk, out hit)) return hit + "\u2026";
        }
        if (s_map.TryGetValue(k + "...", out hit)) return hit;

        // 带动态数值的前缀匹配
        foreach (var kv in s_prefixes)
        {
            if (k.StartsWith(kv[0], StringComparison.OrdinalIgnoreCase))
                return kv[1] + k.Substring(kv[0].Length);
            if (k.StartsWith(kv[1], StringComparison.Ordinal))
                return null; // 已经是中文，不重复处理
        }

        // 带动态版本号的后缀匹配
        foreach (var kv in s_suffixes)
        {
            if (k.EndsWith(kv[0], StringComparison.OrdinalIgnoreCase))
                return k.Substring(0, k.Length - kv[0].Length) + kv[1];
            if (k.EndsWith(kv[1], StringComparison.Ordinal))
                return null;
        }
        return null;
    }

    static void LoadDictionary()
    {
        try
        {
            var path = Path.Combine(s_dir, "translations.json");
            if (!File.Exists(path)) { Log("translations.json not found in " + s_dir); return; }
            var json = File.ReadAllText(path, Encoding.UTF8);
            var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) continue;
                var v = p.Value.GetString();
                if (string.IsNullOrEmpty(p.Name) || string.IsNullOrEmpty(v)) continue;
                s_map[p.Name] = v;
                s_mapCI[p.Name] = v;
                if (!s_rev.ContainsKey(v)) s_rev[v] = p.Name;
            }
            LoadNodeDictionary();
        }
        catch (Exception ex)
        {
            Log("LoadDictionary error: " + ex.Message);
        }
    }

    static void LoadNodeDictionary()
    {
        try
        {
            var path = Path.Combine(s_dir, "node_translations.json");
            if (!File.Exists(path)) return;
            var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8), new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) continue;
                var v = p.Value.GetString();
                if (string.IsNullOrEmpty(p.Name) || string.IsNullOrEmpty(v)) continue;
                s_nodeMap[p.Name] = v;
                if (!s_nodeRev.ContainsKey(v)) s_nodeRev[v] = p.Name;
            }
        }
        catch (Exception ex)
        {
            Log("LoadNodeDictionary error: " + ex.Message);
        }
    }

    static void Log(string msg)
    {
        try
        {
            var dir = s_dir ?? AppContext.BaseDirectory;
            File.AppendAllText(Path.Combine(dir, "hook.log"),
                DateTime.Now.ToString("HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }
}

// 值转换器：把绑定源里的英文过一遍词库
public class TrConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var s = value as string;
        if (string.IsNullOrEmpty(s)) return value;
        var t = StartupHook.Translate(s);
        return t ?? value;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        return value;
    }
}