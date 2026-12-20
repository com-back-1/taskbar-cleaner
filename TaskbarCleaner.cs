using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TaskbarCleanerApp
{
    public class TaskbarWindowItem
    {
        public IntPtr Handle { get; set; }
        public uint ProcessId { get; set; }
        public uint RealProcessId { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string ClassName { get; set; }
        public ImageSource Icon { get; set; }
        public bool IsWhitelisted { get; set; }
        public bool IsExplorerWindow { get; set; }
    }

    public static class NativeMethods
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern IntPtr GetWindowLong32(IntPtr hWnd, int nIndex);

        public static long GetWindowLongVal(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return GetWindowLongPtr64(hWnd, nIndex).ToInt64();
            return GetWindowLong32(hWnd, nIndex).ToInt64();
        }

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "GetClassLongPtr")]
        private static extern IntPtr GetClassLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetClassLong")]
        private static extern uint GetClassLong32(IntPtr hWnd, int nIndex);

        public static IntPtr GetClassLongPtrVal(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return GetClassLongPtr64(hWnd, nIndex);
            return new IntPtr(GetClassLong32(hWnd, nIndex));
        }

        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_APPWINDOW = 0x00040000L;
        public const long WS_EX_NOACTIVATE = 0x08000000L;
        public const uint GW_OWNER = 4;
        public const int DWMWA_CLOAKED = 14;
        public const uint WM_CLOSE = 0x0010;
        public const uint WM_GETICON = 0x007F;
        public const int ICON_SMALL = 0;
        public const int ICON_BIG = 1;
        public const int ICON_SMALL2 = 2;
        public const int GCL_HICON = -14;
        public const int GCL_HICONSM = -34;
        public const int SW_MINIMIZE = 6;
    }

    public class MainWindow : Window
    {
        private readonly string _appDir;
        private readonly string _whitelistPath;
        private readonly HashSet<string> _whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private readonly uint _selfPid;

        // Hardcore Windows OS processes that must NEVER have Process.Kill() called on them
        private static readonly HashSet<string> ProtectedSystemProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "ApplicationFrameHost", "dwm", "csrss", "wininit", "winlogon",
            "services", "lsass", "svchost", "sihost", "taskhostw", "ShellExperienceHost",
            "StartMenuExperienceHost", "SearchHost", "SearchApp", "TextInputHost", "LockApp",
            "SystemSettingsBroker", "RuntimeBroker", "fontdrvhost", "smss"
        };

        private static readonly HashSet<string> IgnoredWindowClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow"
        };

        private List<TaskbarWindowItem> _currentItems = new List<TaskbarWindowItem>();
        private StackPanel _listContainer;
        private TextBlock _badgeText;
        private Button _cleanBtn;
        private TextBlock _cleanBtnTitle;
        private TextBlock _cleanBtnSub;
        private Button _forceBtn;
        private TextBlock _statusText;
        private ToggleButton _pinBtn;
        private DispatcherTimer _refreshTimer;
        private bool _isBusy = false;

        public MainWindow()
        {
            _selfPid = (uint)Process.GetCurrentProcess().Id;
            _appDir = AppDomain.CurrentDomain.BaseDirectory;
            _whitelistPath = System.IO.Path.Combine(_appDir, "whitelist.txt");

            LoadWhitelist();
            InitializeWindowStyle();
            BuildUI();
            RefreshWindowList();

            _refreshTimer = new DispatcherTimer();
            _refreshTimer.Interval = TimeSpan.FromSeconds(2.5);
            _refreshTimer.Tick += delegate
            {
                if (!_isBusy && IsVisible)
                {
                    RefreshWindowListIfChanged();
                }
            };
            _refreshTimer.Start();
        }

        private void LoadWhitelist()
        {
            _whitelist.Clear();
            if (File.Exists(_whitelistPath))
            {
                foreach (string line in File.ReadAllLines(_whitelistPath, Encoding.UTF8))
                {
                    string trimmed = line.Trim();
                    if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("#"))
                    {
                        _whitelist.Add(trimmed);
                    }
                }
            }
            else
            {
                // Default protection for current Antigravity workspace
                _whitelist.Add("Antigravity");
                SaveWhitelist();
            }
        }

        private void SaveWhitelist()
        {
            try
            {
                List<string> lines = new List<string>();
                lines.Add("# 任务栏一键清理白名单（每行一个进程名，不含 .exe）");
                foreach (string item in _whitelist.OrderBy(x => x))
                {
                    lines.Add(item);
                }
                File.WriteAllLines(_whitelistPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        private void InitializeWindowStyle()
        {
            Title = "任务栏一键清场";
            Width = 410;
            Height = 560;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;

            string icoPath = System.IO.Path.Combine(_appDir, "app.ico");
            if (File.Exists(icoPath))
            {
                try
                {
                    Icon = new BitmapImage(new Uri(icoPath, UriKind.Absolute));
                }
                catch { }
            }
        }

        private static SolidColorBrush HexBrush(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void BuildUI()
        {
            // Outer container with margin for soft drop shadow
            Border outerCard = new Border
            {
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(18),
                Background = HexBrush("#131722"),
                BorderBrush = HexBrush("#2A324B"),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 22,
                    ShadowDepth = 4,
                    Opacity = 0.55
                }
            };

            Grid rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Big Action Area
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // List Section Header
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // App List
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer Status

            // 1. Header Bar (Draggable)
            Border headerBar = new Border
            {
                Background = HexBrush("#191F2E"),
                CornerRadius = new CornerRadius(18, 18, 0, 0),
                Padding = new Thickness(16, 12, 12, 12),
                BorderBrush = HexBrush("#242C42"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            headerBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                    DragMove();
            };

            DockPanel headerDock = new DockPanel { LastChildFill = false };

            // Left title + icon badge
            StackPanel titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBadge = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 10, 0),
                Background = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString("#3B82F6"),
                    (Color)ColorConverter.ConvertFromString("#7C3AED"),
                    45.0)
            };
            logoBadge.Child = new TextBlock
            {
                Text = "⚡",
                Foreground = Brushes.White,
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleStack.Children.Add(logoBadge);

            TextBlock titleText = new TextBlock
            {
                Text = "任务栏一键清场",
                Foreground = HexBrush("#F8FAFC"),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleStack.Children.Add(titleText);

            Border countPill = new Border
            {
                Background = HexBrush("#26314D"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _badgeText = new TextBlock
            {
                Text = "扫描中...",
                Foreground = HexBrush("#93C5FD"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold
            };
            countPill.Child = _badgeText;
            titleStack.Children.Add(countPill);

            DockPanel.SetDock(titleStack, Dock.Left);
            headerDock.Children.Add(titleStack);

            // Right window controls
            StackPanel ctrlStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _pinBtn = CreateHeaderIconButton("📌", "始终置顶悬浮（当前已开启）");
            _pinBtn.IsChecked = true;
            _pinBtn.Click += delegate
            {
                Topmost = _pinBtn.IsChecked == true;
                _pinBtn.ToolTip = Topmost ? "始终置顶悬浮（当前已开启）" : "点击开启窗口置顶";
                _pinBtn.Opacity = Topmost ? 1.0 : 0.45;
            };
            ctrlStack.Children.Add(_pinBtn);

            Button minBtn = CreateSimpleHeaderBtn("—", "最小化窗口", "#94A3B8", "#334155");
            minBtn.Click += delegate { WindowState = WindowState.Minimized; };
            ctrlStack.Children.Add(minBtn);

            Button closeBtn = CreateSimpleHeaderBtn("✕", "关闭小程序", "#94A3B8", "#DC2626");
            closeBtn.Click += delegate { Close(); };
            ctrlStack.Children.Add(closeBtn);

            DockPanel.SetDock(ctrlStack, Dock.Right);
            headerDock.Children.Add(ctrlStack);
            headerBar.Child = headerDock;
            Grid.SetRow(headerBar, 0);
            rootGrid.Children.Add(headerBar);

            // 2. Primary Action Area
            StackPanel actionPanel = new StackPanel { Margin = new Thickness(16, 14, 16, 10) };

            _cleanBtn = new Button
            {
                Cursor = Cursors.Hand,
                Height = 62,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };

            _cleanBtnTitle = new TextBlock
            {
                Text = "⚡ 一键清除任务栏运行软件",
                Foreground = Brushes.White,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _cleanBtnSub = new TextBlock
            {
                Text = "优雅关闭所有未勾选「保留」的应用窗口",
                Foreground = HexBrush("#DBEAFE"),
                FontSize = 11.5,
                Margin = new Thickness(0, 3, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            StackPanel mainBtnContent = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mainBtnContent.Children.Add(_cleanBtnTitle);
            mainBtnContent.Children.Add(_cleanBtnSub);

            _cleanBtn.Template = CreateGradientButtonTemplate("#2563EB", "#7C3AED", "#3B82F6", "#8B5CF6", 14);
            _cleanBtn.Content = mainBtnContent;
            _cleanBtn.Click += async delegate { await ExecuteCleanAsync(false); };
            actionPanel.Children.Add(_cleanBtn);

            // Secondary Quick Action Row
            Grid subActionGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            subActionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subActionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            subActionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _forceBtn = CreateSecondaryActionBtn("🔥 强制秒关未保留项", "#2A1C24", "#F87171", "#4C1D24");
            _forceBtn.ToolTip = "遇到卡死或未退出的软件时，直接强制结束进程（自动保护系统核心与白名单）";
            _forceBtn.Click += async delegate { await ExecuteCleanAsync(true); };
            Grid.SetColumn(_forceBtn, 0);
            subActionGrid.Children.Add(_forceBtn);

            Button minimizeAllBtn = CreateSecondaryActionBtn("🗕 仅最小化全部", "#1E2638", "#CBD5E1", "#2B364F");
            minimizeAllBtn.ToolTip = "不关闭软件，仅将所有未保留窗口最小化收起";
            minimizeAllBtn.Click += delegate { MinimizeUnprotectedWindows(); };
            Grid.SetColumn(minimizeAllBtn, 2);
            subActionGrid.Children.Add(minimizeAllBtn);

            actionPanel.Children.Add(subActionGrid);
            Grid.SetRow(actionPanel, 1);
            rootGrid.Children.Add(actionPanel);

            // 3. List Header Bar
            DockPanel listHeader = new DockPanel { Margin = new Thickness(18, 4, 16, 6) };
            TextBlock listLabel = new TextBlock
            {
                Text = "当前任务栏运行软件（点击右侧「保留」加入白名单）",
                Foreground = HexBrush("#94A3B8"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(listLabel, Dock.Left);
            listHeader.Children.Add(listLabel);

            Button refreshBtn = CreateSecondaryActionBtn("↻ 刷新", "#1E2638", "#93C5FD", "#2B364F");
            refreshBtn.Height = 24;
            refreshBtn.Padding = new Thickness(8, 0, 8, 0);
            refreshBtn.FontSize = 11;
            refreshBtn.HorizontalAlignment = HorizontalAlignment.Right;
            refreshBtn.Click += delegate
            {
                RefreshWindowList();
                SetStatus("已刷新当前任务栏运行软件列表");
            };
            DockPanel.SetDock(refreshBtn, Dock.Right);
            listHeader.Children.Add(refreshBtn);

            Grid.SetRow(listHeader, 2);
            rootGrid.Children.Add(listHeader);

            // 4. Scrollable App List
            Border listBorder = new Border
            {
                Margin = new Thickness(16, 0, 16, 10),
                Background = HexBrush("#0E111A"),
                BorderBrush = HexBrush("#1F263A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6)
            };

            ScrollViewer scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _listContainer = new StackPanel();
            scrollViewer.Content = _listContainer;
            listBorder.Child = scrollViewer;

            Grid.SetRow(listBorder, 3);
            rootGrid.Children.Add(listBorder);

            // 5. Status Footer
            Border footerBar = new Border
            {
                Background = HexBrush("#171C29"),
                CornerRadius = new CornerRadius(0, 0, 18, 18),
                Padding = new Thickness(16, 9, 16, 10),
                BorderBrush = HexBrush("#222A3F"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            _statusText = new TextBlock
            {
                Text = "就绪 · 已自动保护系统核心组件与勾选保留的软件",
                Foreground = HexBrush("#94A3B8"),
                FontSize = 11.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            footerBar.Child = _statusText;
            Grid.SetRow(footerBar, 4);
            rootGrid.Children.Add(footerBar);

            outerCard.Child = rootGrid;
            Content = outerCard;
        }

        private ControlTemplate CreateGradientButtonTemplate(string c1, string c2, string hover1, string hover2, double radius)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "BtnBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));

            LinearGradientBrush normalGrad = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(c1),
                (Color)ColorConverter.ConvertFromString(c2),
                0.0);
            normalGrad.Freeze();

            LinearGradientBrush hoverGrad = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(hover1),
                (Color)ColorConverter.ConvertFromString(hover2),
                0.0);
            hoverGrad.Freeze();

            border.SetValue(Border.BackgroundProperty, normalGrad);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            template.VisualTree = border;

            Trigger hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverGrad, "BtnBorder"));
            template.Triggers.Add(hoverTrigger);

            Trigger pressTrigger = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "BtnBorder"));
            template.Triggers.Add(pressTrigger);

            Trigger disableTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disableTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "BtnBorder"));
            template.Triggers.Add(disableTrigger);

            return template;
        }

        private Button CreateSecondaryActionBtn(string text, string bgHex, string fgHex, string hoverBgHex)
        {
            Button btn = new Button
            {
                Content = text,
                Height = 34,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = HexBrush(fgHex),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 0, 10, 0)
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.BackgroundProperty, HexBrush(bgHex));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetValue(Border.BorderBrushProperty, HexBrush("#2B354E"));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(Border.BackgroundProperty, HexBrush(hoverBgHex), "Bd"));
            tpl.Triggers.Add(trHover);

            Trigger trPress = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            trPress.Setters.Add(new Setter(UIElement.OpacityProperty, 0.82, "Bd"));
            tpl.Triggers.Add(trPress);

            btn.Template = tpl;
            return btn;
        }

        private ToggleButton CreateHeaderIconButton(string symbol, string tooltip)
        {
            ToggleButton btn = new ToggleButton
            {
                Content = symbol,
                ToolTip = tooltip,
                Width = 28,
                Height = 28,
                Margin = new Thickness(2, 0, 2, 0),
                FontSize = 13,
                Foreground = HexBrush("#E2E8F0"),
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(Border.BackgroundProperty, HexBrush("#2A344D"), "Bd"));
            tpl.Triggers.Add(trHover);

            btn.Template = tpl;
            return btn;
        }

        private Button CreateSimpleHeaderBtn(string symbol, string tooltip, string fgHex, string hoverBgHex)
        {
            Button btn = new Button
            {
                Content = symbol,
                ToolTip = tooltip,
                Width = 28,
                Height = 28,
                Margin = new Thickness(2, 0, 0, 0),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = HexBrush(fgHex),
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "Bd";
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(Border.BackgroundProperty, HexBrush(hoverBgHex), "Bd"));
            trHover.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            tpl.Triggers.Add(trHover);

            btn.Template = tpl;
            return btn;
        }

        public List<TaskbarWindowItem> ScanTaskbarWindows()
        {
            List<TaskbarWindowItem> results = new List<TaskbarWindowItem>();

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hWnd))
                    return true;

                int cloaked = 0;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0)
                {
                    if (cloaked != 0)
                        return true;
                }

                int titleLen = NativeMethods.GetWindowTextLength(hWnd);
                if (titleLen <= 0)
                    return true;

                StringBuilder classSb = new StringBuilder(256);
                NativeMethods.GetClassName(hWnd, classSb, classSb.Capacity);
                string className = classSb.ToString();
                if (IgnoredWindowClasses.Contains(className))
                    return true;

                long exStyle = NativeMethods.GetWindowLongVal(hWnd, NativeMethods.GWL_EXSTYLE);
                bool isAppWindow = (exStyle & NativeMethods.WS_EX_APPWINDOW) != 0;
                bool isToolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;

                if (isToolWindow && !isAppWindow)
                    return true;

                IntPtr owner = NativeMethods.GetWindow(hWnd, NativeMethods.GW_OWNER);
                if (owner != IntPtr.Zero && !isAppWindow)
                    return true;

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || pid == _selfPid)
                    return true;

                StringBuilder titleSb = new StringBuilder(titleLen + 2);
                NativeMethods.GetWindowText(hWnd, titleSb, titleSb.Capacity);
                string title = titleSb.ToString().Trim();
                if (string.IsNullOrEmpty(title) || title == "Program Manager")
                    return true;

                uint realPid = pid;
                string procName = GetSafeProcessName(pid);

                // Resolve real UWP child process inside ApplicationFrameHost
                if (string.Equals(procName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                {
                    uint childPidFound = 0;
                    NativeMethods.EnumChildWindows(hWnd, delegate(IntPtr childHwnd, IntPtr lp)
                    {
                        uint cPid = 0;
                        NativeMethods.GetWindowThreadProcessId(childHwnd, out cPid);
                        if (cPid != 0 && cPid != pid)
                        {
                            childPidFound = cPid;
                            return false;
                        }
                        return true;
                    }, IntPtr.Zero);

                    if (childPidFound != 0)
                    {
                        realPid = childPidFound;
                        string resolved = GetSafeProcessName(childPidFound);
                        if (!string.IsNullOrEmpty(resolved))
                            procName = resolved;
                    }
                }

                if (string.IsNullOrEmpty(procName))
                    return true;

                // Filter background shell hosts that occasionally have invisible titles
                if (string.Equals(procName, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(procName, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(procName, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(procName, "SearchHost", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                bool isExplorerFolder = string.Equals(procName, "explorer", StringComparison.OrdinalIgnoreCase);

                TaskbarWindowItem item = new TaskbarWindowItem
                {
                    Handle = hWnd,
                    ProcessId = pid,
                    RealProcessId = realPid,
                    ProcessName = procName,
                    WindowTitle = title,
                    ClassName = className,
                    IsWhitelisted = _whitelist.Contains(procName),
                    IsExplorerWindow = isExplorerFolder,
                    Icon = ExtractWindowOrProcessIcon(hWnd, realPid, procName)
                };
                results.Add(item);
                return true;
            }, IntPtr.Zero);

            // Sort: unprotected items first so user clearly sees what will be closed, whitelisted items below
            return results
                .OrderBy(x => x.IsWhitelisted ? 1 : 0)
                .ThenBy(x => x.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.WindowTitle, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string GetSafeProcessName(uint pid)
        {
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private ImageSource ExtractWindowOrProcessIcon(IntPtr hWnd, uint pid, string procName)
        {
            // Try window HICON first for accurate per-window icons (like Explorer folders or UWP apps)
            try
            {
                IntPtr hIcon = NativeMethods.SendMessage(hWnd, NativeMethods.WM_GETICON, new IntPtr(NativeMethods.ICON_BIG), IntPtr.Zero);
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeMethods.SendMessage(hWnd, NativeMethods.WM_GETICON, new IntPtr(NativeMethods.ICON_SMALL2), IntPtr.Zero);
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeMethods.GetClassLongPtrVal(hWnd, NativeMethods.GCL_HICON);
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeMethods.GetClassLongPtrVal(hWnd, NativeMethods.GCL_HICONSM);

                if (hIcon != IntPtr.Zero)
                {
                    ImageSource img = Imaging.CreateBitmapSourceFromHIcon(
                        hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    img.Freeze();
                    return img;
                }
            }
            catch { }

            if (_iconCache.ContainsKey(procName))
                return _iconCache[procName];

            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string exePath = p.MainModule.FileName;
                    if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                    {
                        using (System.Drawing.Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                        {
                            if (ico != null)
                            {
                                ImageSource img = Imaging.CreateBitmapSourceFromHIcon(
                                    ico.Handle,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromWidthAndHeight(32, 32));
                                img.Freeze();
                                _iconCache[procName] = img;
                                return img;
                            }
                        }
                    }
                }
            }
            catch { }

            return null;
        }

        private void RefreshWindowListIfChanged()
        {
            List<TaskbarWindowItem> latest = ScanTaskbarWindows();
            bool same = latest.Count == _currentItems.Count;
            if (same)
            {
                for (int i = 0; i < latest.Count; i++)
                {
                    if (latest[i].Handle != _currentItems[i].Handle ||
                        latest[i].WindowTitle != _currentItems[i].WindowTitle ||
                        latest[i].IsWhitelisted != _currentItems[i].IsWhitelisted)
                    {
                        same = false;
                        break;
                    }
                }
            }
            if (!same)
            {
                _currentItems = latest;
                RenderListUI();
            }
        }

        private void RefreshWindowList()
        {
            _currentItems = ScanTaskbarWindows();
            RenderListUI();
        }

        private void RenderListUI()
        {
            _listContainer.Children.Clear();

            int total = _currentItems.Count;
            int kept = _currentItems.Count(x => x.IsWhitelisted);
            int toClean = total - kept;

            _badgeText.Text = string.Format("待清 {0} · 保留 {1}", toClean, kept);
            _cleanBtnTitle.Text = toClean > 0
                ? string.Format("⚡ 一键清除任务栏软件 ({0} 个)", toClean)
                : "✨ 任务栏已非常清爽 (无需清理)";
            _cleanBtnSub.Text = kept > 0
                ? string.Format("将优雅关闭 {0} 个窗口，自动跳过 {1} 个保留窗口", toClean, kept)
                : "将优雅关闭下方所有任务栏窗口";

            if (_currentItems.Count == 0)
            {
                TextBlock emptyBlock = new TextBlock
                {
                    Text = "🎉 当前任务栏没有任何正在运行的应用窗口",
                    Foreground = HexBrush("#64748B"),
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 56, 0, 56)
                };
                _listContainer.Children.Add(emptyBlock);
                return;
            }

            foreach (TaskbarWindowItem item in _currentItems)
            {
                _listContainer.Children.Add(BuildAppRow(item));
            }
        }

        private UIElement BuildAppRow(TaskbarWindowItem item)
        {
            Border rowBorder = new Border
            {
                Background = item.IsWhitelisted ? HexBrush("#132220") : HexBrush("#161B28"),
                BorderBrush = item.IsWhitelisted ? HexBrush("#1E463B") : HexBrush("#20283C"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 5)
            };

            Grid rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Icon
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Texts
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Whitelist button
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Single Close button

            // Icon
            Border iconWrap = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(6),
                Background = HexBrush("#232B3E"),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (item.Icon != null)
            {
                iconWrap.Child = new Image
                {
                    Source = item.Icon,
                    Width = 20,
                    Height = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            else
            {
                iconWrap.Child = new TextBlock
                {
                    Text = item.IsExplorerWindow ? "📁" : "🗔",
                    Foreground = HexBrush("#93C5FD"),
                    FontSize = 14,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            Grid.SetColumn(iconWrap, 0);
            rowGrid.Children.Add(iconWrap);

            // Title & Process Name
            StackPanel textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            TextBlock winTitle = new TextBlock
            {
                Text = item.WindowTitle,
                Foreground = item.IsWhitelisted ? HexBrush("#A7F3D0") : HexBrush("#F1F5F9"),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = item.WindowTitle
            };
            TextBlock procSub = new TextBlock
            {
                Text = item.IsExplorerWindow ? "资源管理器文件夹 (explorer)" : item.ProcessName,
                Foreground = item.IsWhitelisted ? HexBrush("#6EE7B7") : HexBrush("#64748B"),
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            textStack.Children.Add(winTitle);
            textStack.Children.Add(procSub);
            Grid.SetColumn(textStack, 1);
            rowGrid.Children.Add(textStack);

            // Whitelist Toggle Button
            string keepLabel = item.IsWhitelisted ? "🛡 已保留" : "保留";
            string keepBg = item.IsWhitelisted ? "#065F46" : "#222A3D";
            string keepFg = item.IsWhitelisted ? "#D1FAE5" : "#94A3B8";
            string keepHover = item.IsWhitelisted ? "#047857" : "#334155";

            Button keepBtn = CreateSecondaryActionBtn(keepLabel, keepBg, keepFg, keepHover);
            keepBtn.Height = 26;
            keepBtn.FontSize = 11;
            keepBtn.Padding = new Thickness(9, 0, 9, 0);
            keepBtn.ToolTip = item.IsWhitelisted
                ? string.Format("点击取消保护 [{0}]，下次一键清理时将关闭它", item.ProcessName)
                : string.Format("点击将 [{0}] 加入白名单，一键清理时自动保留", item.ProcessName);

            string capturedProc = item.ProcessName;
            keepBtn.Click += delegate
            {
                ToggleWhitelist(capturedProc);
            };
            Grid.SetColumn(keepBtn, 2);
            rowGrid.Children.Add(keepBtn);

            // Single window close button
            Button singleCloseBtn = CreateSimpleHeaderBtn("✕", "单独关闭此窗口", "#64748B", "#DC2626");
            singleCloseBtn.Width = 24;
            singleCloseBtn.Height = 24;
            singleCloseBtn.Margin = new Thickness(5, 0, 0, 0);
            IntPtr capturedHwnd = item.Handle;
            string capturedTitle = item.WindowTitle;
            singleCloseBtn.Click += async delegate
            {
                NativeMethods.PostMessage(capturedHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                SetStatus("已发送关闭指令: " + capturedTitle);
                await Task.Delay(500);
                RefreshWindowList();
            };
            Grid.SetColumn(singleCloseBtn, 3);
            rowGrid.Children.Add(singleCloseBtn);

            rowBorder.Child = rowGrid;
            return rowBorder;
        }

        private void ToggleWhitelist(string procName)
        {
            if (_whitelist.Contains(procName))
            {
                _whitelist.Remove(procName);
                SetStatus(string.Format("已从保留名单移除: {0}", procName));
            }
            else
            {
                _whitelist.Add(procName);
                SetStatus(string.Format("🛡 已加入白名单永久保留: {0}", procName));
            }
            SaveWhitelist();
            RefreshWindowList();
        }

        public async Task<int> ExecuteCleanAsync(bool forceKill)
        {
            if (_isBusy)
                return 0;

            _isBusy = true;
            _cleanBtn.IsEnabled = false;
            _forceBtn.IsEnabled = false;

            try
            {
                List<TaskbarWindowItem> snapshot = ScanTaskbarWindows();
                List<TaskbarWindowItem> targets = snapshot.Where(x => !x.IsWhitelisted).ToList();

                if (targets.Count == 0)
                {
                    SetStatus("✨ 当前没有需要清理的窗口（其余均在保留名单中）");
                    RefreshWindowList();
                    return 0;
                }

                SetStatus(forceKill
                    ? string.Format("🔥 正在强制结束 {0} 个未保留窗口...", targets.Count)
                    : string.Format("⚡ 正在优雅关闭 {0} 个任务栏窗口...", targets.Count));

                // Step 1: Always post graceful WM_CLOSE to all target windows (safely closes explorer folders & UWP too)
                foreach (TaskbarWindowItem t in targets)
                {
                    if (NativeMethods.IsWindow(t.Handle))
                    {
                        NativeMethods.PostMessage(t.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                }

                if (!forceKill)
                {
                    await Task.Delay(1300);
                }
                else
                {
                    await Task.Delay(350);
                    HashSet<uint> killedPids = new HashSet<uint>();
                    foreach (TaskbarWindowItem t in targets)
                    {
                        uint targetPid = t.RealProcessId != 0 ? t.RealProcessId : t.ProcessId;
                        if (targetPid == 0 || targetPid == _selfPid || killedPids.Contains(targetPid))
                            continue;

                        // Never kill Explorer shell or core Windows host processes!
                        if (ProtectedSystemProcesses.Contains(t.ProcessName))
                            continue;

                        try
                        {
                            using (Process p = Process.GetProcessById((int)targetPid))
                            {
                                if (!ProtectedSystemProcesses.Contains(p.ProcessName))
                                {
                                    p.Kill();
                                    killedPids.Add(targetPid);
                                }
                            }
                        }
                        catch { }
                    }
                    await Task.Delay(500);
                }

                RefreshWindowList();
                int remaining = _currentItems.Count(x => !x.IsWhitelisted);
                int closedCount = Math.Max(0, targets.Count - remaining);

                if (remaining == 0)
                {
                    SetStatus(string.Format("✅ 清理完成！已关闭 {0} 个窗口，任务栏已清空", closedCount));
                }
                else
                {
                    SetStatus(string.Format("已关闭 {0} 个窗口；仍有 {1} 个待确认保存（可点『强制秒关』）", closedCount, remaining));
                }
                return closedCount;
            }
            finally
            {
                _cleanBtn.IsEnabled = true;
                _forceBtn.IsEnabled = true;
                _isBusy = false;
            }
        }

        private void MinimizeUnprotectedWindows()
        {
            List<TaskbarWindowItem> targets = ScanTaskbarWindows().Where(x => !x.IsWhitelisted).ToList();
            int count = 0;
            foreach (TaskbarWindowItem t in targets)
            {
                if (NativeMethods.IsWindow(t.Handle))
                {
                    NativeMethods.ShowWindow(t.Handle, NativeMethods.SW_MINIMIZE);
                    count++;
                }
            }
            SetStatus(string.Format("🗕 已将 {0} 个窗口最小化收起（后台仍保持运行）", count));
        }

        private void SetStatus(string msg)
        {
            if (_statusText != null)
            {
                _statusText.Text = msg;
            }
        }
    }

    public class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application app = new Application();
            MainWindow win = new MainWindow();

            // Optional CLI flag: --clean or --force for instant one-click shortcut mode if ever desired
            if (args != null && args.Any(a => string.Equals(a, "--clean", StringComparison.OrdinalIgnoreCase) ||
                                              string.Equals(a, "--force", StringComparison.OrdinalIgnoreCase)))
            {
                bool force = args.Any(a => string.Equals(a, "--force", StringComparison.OrdinalIgnoreCase));
                win.Loaded += async delegate
                {
                    await win.ExecuteCleanAsync(force);
                    await Task.Delay(900);
                    app.Shutdown();
                };
            }

            app.Run(win);
        }
    }
}
