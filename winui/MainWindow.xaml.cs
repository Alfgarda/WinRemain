using System.Diagnostics;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
namespace WinRemain;
public sealed partial class MainWindow : Window
{
    private readonly AppConfig _cfg;
    private readonly List<NodeVm> _rootVms = new();
    private readonly Dictionary<NodeVm, TreeViewNode> _map = new();
    private readonly Dictionary<NodeVm, Task> _loading = new();
    private CancellationTokenSource? _cts;
    private StreamWriter? _logWriter;
    private Task? _appsTask;
    private Task? _networkTask;
    private bool _busy;
    private bool _restoreBusy;
    private bool _settingsReady;
    private readonly List<RestoreItem> _restoreItems = new();
    public MainWindow()
    {
        _cfg = AppConfig.Load();
        Loc.Set(_cfg.Language);
        InitializeComponent();
        Title = "WinRemain";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        TrySetIcon();
        RootGrid.Loaded += (_, _) => CenterWindow();
        DestBox.Text = _cfg.Destination;
        RetryBox.Value = _cfg.Retry;
        BackupModeCheck.IsChecked = _cfg.UseBackupMode;
        ApplyTheme();
        ApplyBackdrop();
        BuildTree();
        Nav.SelectedItem = Nav.MenuItems[0];
        ApplyLanguage();
        UpdateFreeText();
        Closed += OnClosed;
        _ = ScanSizesAsync();
        _appsTask = LoadAppsAtStartupAsync();
        _networkTask = LoadNetworkAtStartupAsync();
    }
    private async Task LoadNetworkAtStartupAsync()
    {
        var net = _rootVms.FirstOrDefault(v => v.RelPath == "Network");
        if (net == null || net.Loaded) return;
        net.Loaded = true;
        var kids = await Task.Run(() => LoadNetworks(net));
        if (!_map.TryGetValue(net, out var node)) return;
        node.HasUnrealizedChildren = false;
        foreach (var c in kids)
        {
            net.Children.Add(c);
            node.Children.Add(CreateNode(c));
        }
    }
    private void TrySetIcon()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico");
            if (File.Exists(path)) AppWindow.SetIcon(path);
        }
        catch { }
    }
    private void ApplyTheme()
    {
        RootGrid.RequestedTheme = _cfg.Theme == 1 ? ElementTheme.Light : _cfg.Theme == 2 ? ElementTheme.Dark : ElementTheme.Default;
    }
    private void ApplyBackdrop()
    {
        try
        {
            if (!MicaController.IsSupported()) return;
            SystemBackdrop = new MicaBackdrop();
            RootGrid.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        catch { }
    }
    private void ApplyLanguage()
    {
        BackupNavItem.Content = Loc.T("备份");
        RestoreNavItem.Content = Loc.T("备份识别");
        if (Nav.SettingsItem is NavigationViewItem settingsItem) settingsItem.Content = Loc.T("设置");
        ScopeTitle.Text = Loc.T("备份范围");
        ScopeHint.Text = Loc.T("展开子目录并勾选需要备份的内容");
        DestTitle.Text = Loc.T("备份目标");
        DestBox.PlaceholderText = Loc.T("选择备份保存位置");
        BrowseButton.Content = Loc.T("浏览...");
        RetryLabel.Text = Loc.T("失败重试次数");
        BackupModeCheck.Content = Loc.T("提高权限");
        BackupModeHint.Text = Loc.T("以 TrustedInstaller 权限执行，能保证大部分文件备份成功，但是备份较慢");
        BackupModeHint.Visibility = BackupModeCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        StartButton.Content = Loc.T("开始备份");
        CancelButton.Content = Loc.T("取消");
        OpenButton.Content = Loc.T("打开目标目录");
        RefreshButton.Content = Loc.T("刷新列表");
        if (StartButton.IsEnabled) StatusText.Text = Loc.T("就绪");
        RestoreTitle.Text = Loc.T("备份识别");
        RestoreHint.Text = Loc.T("选择备份文件夹，将备份内容写回系统");
        RestoreFolderTitle.Text = Loc.T("备份文件夹");
        RestoreFolderBox.PlaceholderText = Loc.T("选择包含备份内容的文件夹");
        RestoreBrowseButton.Content = Loc.T("浏览...");
        RestoreListTitle.Text = Loc.T("识别到的内容");
        RestoreStartButton.Content = Loc.T("写入系统");
        RestoreOpenButton.Content = Loc.T("打开文件夹");
        if (RestoreStartButton.IsEnabled) RestoreStatus.Text = Loc.T("就绪");
        SettingsTitle.Text = Loc.T("设置");
        AppearanceTitle.Text = Loc.T("外观");
        ThemeLabel.Text = Loc.T("主题模式");
        LanguageTitle.Text = Loc.T("语言");
        LanguageLabel.Text = Loc.T("语言");
        _settingsReady = false;
        ThemeCombo.Items.Clear();
        ThemeCombo.Items.Add(Loc.T("跟随系统"));
        ThemeCombo.Items.Add(Loc.T("浅色"));
        ThemeCombo.Items.Add(Loc.T("深色"));
        ThemeCombo.SelectedIndex = Math.Clamp(_cfg.Theme, 0, 2);
        LanguageCombo.Items.Clear();
        LanguageCombo.Items.Add(Loc.T("跟随系统"));
        LanguageCombo.Items.Add("简体中文");
        LanguageCombo.Items.Add("English");
        LanguageCombo.SelectedIndex = _cfg.Language == "zh-Hans" ? 1 : _cfg.Language == "en-US" ? 2 : 0;
        _settingsReady = true;
    }
    private void BackupModeCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (BackupModeHint == null) return;
        BackupModeHint.Visibility = BackupModeCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }
    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_settingsReady) return;
        _cfg.Theme = ThemeCombo.SelectedIndex;
        _cfg.Save();
        ApplyTheme();
    }
    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_settingsReady) return;
        _cfg.Language = LanguageCombo.SelectedIndex == 1 ? "zh-Hans" : LanguageCombo.SelectedIndex == 2 ? "en-US" : "";
        _cfg.Save();
        Loc.Set(_cfg.Language);
        ApplyLanguage();
        RefreshTree();
        UpdateFreeText();
    }
    private void CenterWindow()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = RootGrid.XamlRoot?.RasterizationScale ?? 0;
        if (scale <= 0) scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        if (scale <= 0) scale = 1.0;
        int w = Math.Min((int)(1080 * scale), area.Width - (int)(48 * scale));
        int h = Math.Min((int)(860 * scale), area.Height - (int)(64 * scale));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(900 * scale);
            presenter.PreferredMinimumHeight = (int)(640 * scale);
        }
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    private void OnClosed(object sender, WindowEventArgs args)
    {
        SaveCfgFromUi();
        _cfg.Save();
        _cts?.Cancel();
        try { _logWriter?.Dispose(); } catch { }
    }
    private void BuildTree()
    {
        var apps = new NodeVm { Label = Loc.T("应用列表"), Kind = NodeKind.Root, CanExpand = true, RelPath = "Applications", IsChecked = _cfg.RootApplications };
        AddRoot(apps);
        var startMenu = new NodeVm { Label = Loc.T("开始菜单"), Kind = NodeKind.Root, CanExpand = true, RelPath = "StartMenu", IsChecked = _cfg.RootStartMenu };
        AddRoot(startMenu);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var usersRoot = Path.Combine(Path.GetPathRoot(profile) ?? @"C:\", "Users");
        AddRoot(new NodeVm { Label = Loc.T("用户文件夹"), Detail = usersRoot, FullPath = usersRoot, Kind = NodeKind.Root, CanExpand = true, RelPath = "UserProfile", IsChecked = _cfg.RootUserProfile });
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        AddRoot(new NodeVm { Label = "Program Files", Detail = pf, FullPath = pf, Kind = NodeKind.Root, CanExpand = true, RelPath = "ProgramFiles", IsChecked = _cfg.RootProgramFiles });
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrEmpty(pf86)) AddRoot(new NodeVm { Label = "Program Files (x86)", Detail = pf86, FullPath = pf86, Kind = NodeKind.Root, CanExpand = true, RelPath = "ProgramFilesX86", IsChecked = _cfg.RootProgramFilesX86 });
        var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        AddRoot(new NodeVm { Label = "ProgramData", Detail = pd, FullPath = pd, Kind = NodeKind.Root, CanExpand = true, RelPath = "ProgramData", IsChecked = _cfg.RootProgramData });
        var fonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        AddRoot(new NodeVm { Label = Loc.T("字体备份"), Detail = fonts, FullPath = fonts, Kind = NodeKind.Root, CanExpand = true, RelPath = "Fonts", IsChecked = _cfg.RootFonts });
        var themes = ThemeCatalog.Dir;
        AddRoot(new NodeVm { Label = Loc.T("主题备份"), Detail = themes, FullPath = themes, Kind = NodeKind.Root, CanExpand = true, RelPath = "Themes", IsChecked = _cfg.RootThemes });
        AddRoot(new NodeVm { Label = Loc.T("驱动备份"), Detail = Loc.T("已安装的第三方驱动"), Kind = NodeKind.Root, CanExpand = true, RelPath = "Drivers", IsChecked = _cfg.RootDrivers });
        AddRoot(new NodeVm { Label = Loc.T("开机启动项"), Detail = Loc.T("用户启动项与系统启动项"), Kind = NodeKind.Root, CanExpand = true, RelPath = "Startup", IsChecked = _cfg.RootStartup });
        AddRoot(new NodeVm { Label = Loc.T("打开方式"), Detail = Loc.T("已设置的文件打开方式"), Kind = NodeKind.Root, CanExpand = true, RelPath = "OpenWith", IsChecked = _cfg.RootOpenWith });
        AddRoot(new NodeVm { Label = Loc.T("右键菜单"), Detail = Loc.T("非系统自带的右键菜单"), Kind = NodeKind.Root, CanExpand = true, RelPath = "ContextMenu", IsChecked = _cfg.RootContextMenu });
        AddRoot(new NodeVm { Label = Loc.T("环境变量"), Detail = Loc.T("用户与系统的非默认环境变量"), Kind = NodeKind.Root, CanExpand = true, RelPath = "Environment", IsChecked = _cfg.RootEnvironment });
        AddRoot(new NodeVm { Label = Loc.T("网络列表"), Detail = Loc.T("已保存的无线网络"), Kind = NodeKind.Root, CanExpand = true, RelPath = "Network", IsChecked = _cfg.RootNetwork });
    }
    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (!StartButton.IsEnabled) return;
        RefreshTree();
        _ = ScanSizesAsync();
        UpdateFreeText();
    }
    private void RefreshTree()
    {
        var states = _rootVms.Where(r => r.IsChecked.HasValue).ToDictionary(r => r.RelPath, r => r.IsChecked);
        ScopeTree.RootNodes.Clear();
        _rootVms.Clear();
        _map.Clear();
        _loading.Clear();
        BuildTree();
        foreach (var root in _rootVms)
            if (states.TryGetValue(root.RelPath, out var state)) root.IsChecked = state;
        _appsTask = LoadAppsAtStartupAsync();
        _networkTask = LoadNetworkAtStartupAsync();
    }
    private void AddRoot(NodeVm vm)
    {
        if (vm.FullPath.Length > 0 && !Directory.Exists(vm.FullPath)) return;
        _rootVms.Add(vm);
        ScopeTree.RootNodes.Add(CreateNode(vm));
    }
    private TreeViewNode CreateNode(NodeVm vm)
    {
        var node = new TreeViewNode { Content = vm, HasUnrealizedChildren = vm.CanExpand };
        _map[vm] = node;
        foreach (var c in vm.Children) node.Children.Add(CreateNode(c));
        return node;
    }
    private void ScopeTree_DoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
    }
    private async void ScopeTree_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Node.Content is not NodeVm vm) return;
        await LoadChildrenAsync(vm);
    }
    private Task LoadChildrenAsync(NodeVm vm)
    {
        if (_loading.TryGetValue(vm, out var running)) return running;
        if (vm.Loaded) return Task.CompletedTask;
        vm.Loaded = true;
        var task = LoadChildrenCoreAsync(vm);
        _loading[vm] = task;
        return task;
    }
    private async Task LoadChildrenCoreAsync(NodeVm vm)
    {
        var kids = await Task.Run(() => vm.RelPath == "Fonts" ? LoadFonts(vm)
            : vm.RelPath == "Themes" ? LoadThemes(vm)
            : vm.RelPath == "Drivers" ? LoadDrivers(vm)
            : vm.RelPath == "OpenWith" ? LoadOpenWith(vm)
            : vm.RelPath == "ContextMenu" ? LoadContextMenus(vm)
            : vm.RelPath.StartsWith("ContextMenu/", StringComparison.Ordinal) ? LoadContextMenuGroup(vm)
            : vm.RelPath == "Network" ? LoadNetworks(vm)
            : vm.RelPath == "Environment" ? LoadEnvironmentGroups(vm)
            : vm.RelPath.StartsWith("Environment/", StringComparison.Ordinal) ? LoadEnvNode(vm)
            : vm.RelPath == "Startup" ? LoadStartupGroups(vm)
            : vm.RelPath.StartsWith("Startup/", StringComparison.Ordinal) ? LoadStartupGroup(vm)
            : vm.FullPath.Length > 0 ? LoadDirs(vm)
            : vm.RelPath == "StartMenu" ? LoadStartMenu(vm)
            : vm.RelPath == "Applications" ? LoadApps(vm)
            : new List<NodeVm>());
        foreach (var c in kids)
        {
            vm.Children.Add(c);
            if (_map.TryGetValue(vm, out var parentNode)) parentNode.Children.Add(CreateNode(c));
        }
        if (_map.TryGetValue(vm, out var loadedNode)) loadedNode.HasUnrealizedChildren = false;
        DispatcherQueue.TryEnqueue(() => ScopeTree.UpdateLayout());
        foreach (var c in kids)
        {
            if (c.IconPng.Length > 0) LoadIconPng(c);
            else if (c.IconPath.Length > 0) _ = LoadIconAsync(c);
        }
        if (vm.IsChecked.HasValue) vm.RefreshFromChildren();
        else SyncAncestors(vm.Parent);
    }
    private static List<NodeVm> LoadDirs(NodeVm parent)
    {
        var list = new List<NodeVm>();
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
            var dirs = Directory.EnumerateDirectories(parent.FullPath, "*", options)
                .OrderBy(d => Path.GetFileName(d), StringComparer.CurrentCultureIgnoreCase);
            foreach (var dir in dirs)
            {
                var name = Path.GetFileName(dir);
                var rel = parent.RelPath.Length == 0 ? name : parent.RelPath + "\\" + name;
                list.Add(new NodeVm { Label = name, FullPath = dir, RelPath = rel, Kind = NodeKind.Dir, Parent = parent, CanExpand = HasSubDir(dir) || HasFile(dir), IsChecked = parent.IsChecked == true });
            }
            bool userRoot = parent.RelPath == "UserProfile" || parent.RelPath.StartsWith("UserProfile\\", StringComparison.Ordinal);
            foreach (var file in Directory.EnumerateFiles(parent.FullPath, "*", options))
            {
                var fileName = Path.GetFileName(file);
                if (userRoot && fileName.StartsWith("ntuser.", StringComparison.OrdinalIgnoreCase)) continue;
                var label = fileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? fileName[..^4] : fileName;
                list.Add(new NodeVm { Label = label, FullPath = file, RelPath = parent.RelPath + "\\" + fileName, Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IconPath = fileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? file : "", IsChecked = parent.IsChecked == true });
            }
        }
        catch { }
        return list;
    }
    private static List<NodeVm> LoadApps(NodeVm parent)
    {
        var list = new List<NodeVm>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in AppCatalog.Collect())
        {
            var baseName = Fmt.SafeName(app.Name);
            var rel = baseName;
            int n = 2;
            while (!used.Add(rel)) rel = $"{baseName} ({n++})";
            list.Add(new NodeVm { Label = app.Name, RegistryKey = app.RegistryKey, RelPath = rel, Kind = NodeKind.App, Parent = parent, CanExpand = false, IconPath = app.IconPath, IsChecked = parent.IsChecked == true });
        }
        return list;
    }
    private static List<NodeVm> LoadFonts(NodeVm parent)
    {
        var list = new List<NodeVm>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var font in FontCatalog.List())
        {
            var baseName = Fmt.SafeName(font.Name);
            var rel = baseName;
            int n = 2;
            while (!used.Add(rel)) rel = $"{baseName} ({n++})";
            list.Add(new NodeVm { Label = font.Name, Detail = $"{Path.GetFileName(font.Path)} · {Fmt.Size(font.Size)}", FullPath = font.Path, RelPath = rel, Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IsChecked = parent.IsChecked == true });        }
        return list;
    }
    private static List<NodeVm> LoadThemes(NodeVm parent)
    {
        var list = new List<NodeVm>();
        foreach (var theme in ThemeCatalog.List())
            list.Add(new NodeVm { Label = theme.Name, Detail = $"{Path.GetFileName(theme.Path)} · {Fmt.Size(theme.Size)}", FullPath = theme.Path, RelPath = Fmt.SafeName(theme.Name), Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IsChecked = parent.IsChecked == true });
        return list;
    }
    private async Task LoadIconAsync(NodeVm vm)
    {
        var png = await Task.Run(() => IconExtractor.GetPng(vm.IconPath));
        if (png == null) return;
        vm.Icon = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(png));
        vm.IconVisibility = Visibility.Visible;
    }
    private static void LoadIconPng(NodeVm vm)
    {
        try
        {
            vm.Icon = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(vm.IconPng));
            vm.IconVisibility = Visibility.Visible;
        }
        catch { }
    }
    private static List<NodeVm> LoadOpenWith(NodeVm parent)
    {
        var list = new List<NodeVm>();
        foreach (var entry in OpenWithCatalog.Collect())
            list.Add(new NodeVm { Label = entry.Ext, Detail = entry.Detail, RelPath = parent.RelPath + "\\" + Fmt.SafeName(entry.Ext), Kind = NodeKind.Dir, Parent = parent, CanExpand = false, RegistryKey = entry.Key, IconPath = entry.IconPath, IconPng = entry.IconPng, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadNetworks(NodeVm parent)
    {
        var list = new List<NodeVm>();
        foreach (var name in NetworkCatalog.Profiles())
            list.Add(new NodeVm { Label = name, RelPath = parent.RelPath + "\\" + Fmt.SafeName(name), Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadContextMenus(NodeVm parent)
    {
        var list = new List<NodeVm>();
        foreach (var group in ContextMenuCatalog.CollectGroups())
            list.Add(new NodeVm { Label = Loc.T(group.Scope), Detail = Loc.Count(group.Items.Count), RelPath = parent.RelPath + "/" + group.Scope, Kind = NodeKind.Dir, Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadContextMenuGroup(NodeVm parent)
    {
        var list = new List<NodeVm>();
        var scope = parent.RelPath[(parent.RelPath.LastIndexOf('/') + 1)..];
        var group = ContextMenuCatalog.CollectGroups().FirstOrDefault(g => g.Scope == scope);
        foreach (var entry in group.Items ?? new List<ContextMenuEntry>())
            list.Add(new NodeVm { Label = entry.Name, Detail = entry.Detail, RelPath = parent.RelPath + "\\" + Fmt.SafeName(entry.Name), Kind = NodeKind.Dir, Parent = parent, CanExpand = false, RegistryKey = entry.Key, IconPath = entry.IconPath, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadEnvironmentGroups(NodeVm parent)
    {
        return new List<NodeVm>
        {
            new() { Label = Loc.T("用户环境变量"), Detail = Loc.T("当前用户"), Kind = NodeKind.Dir, RelPath = "Environment/User", Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true },
            new() { Label = Loc.T("系统环境变量"), Detail = Loc.T("所有用户"), Kind = NodeKind.Dir, RelPath = "Environment/System", Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true }
        };
    }
    private static List<NodeVm> LoadEnvironmentGroup(NodeVm parent)
    {
        var list = new List<NodeVm>();
        var entries = parent.RelPath == "Environment/User" ? EnvCatalog.User() : EnvCatalog.System();
        foreach (var entry in entries)
            list.Add(new NodeVm { Label = entry.Name, Detail = entry.Value, RelPath = parent.RelPath + "\\" + Fmt.SafeName(entry.Name), Kind = NodeKind.Dir, Parent = parent, CanExpand = entry.Value.Count(c => c == ';') > 0, RegistryKey = entry.Key, ValueName = entry.Name, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadEnvNode(NodeVm vm) => vm.ValueName.Length > 0 ? LoadEnvSegments(vm) : LoadEnvironmentGroup(vm);
    private static List<NodeVm> LoadEnvSegments(NodeVm parent)
    {
        var list = new List<NodeVm>();
        var value = StartupCatalog.Read(parent.RegistryKey, parent.ValueName);
        var text = value?.Data?.ToString() ?? "";
        foreach (var part in text.Split(';'))
        {
            var segment = part.Trim();
            if (segment.Length == 0) continue;
            list.Add(new NodeVm { Label = segment, RelPath = parent.RelPath + "\\" + segment, Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IsChecked = parent.IsChecked == true });
        }
        return list;
    }
    private static List<NodeVm> LoadDrivers(NodeVm parent)
    {
        var list = new List<NodeVm>();
        foreach (var driver in DriverCatalog.List())
            list.Add(new NodeVm { Label = driver.Desc, Detail = $"{driver.ClassName} · {driver.Provider} {driver.Version}".Trim(), FullPath = driver.Inf, RelPath = Fmt.SafeName(driver.Inf), Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadStartupGroups(NodeVm parent)
    {
        return new List<NodeVm>
        {
            new() { Label = Loc.T("用户启动项"), Detail = Loc.T("当前用户（注册表与启动文件夹）"), Kind = NodeKind.Dir, RelPath = "Startup/User", Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true },
            new() { Label = Loc.T("系统启动项"), Detail = Loc.T("所有用户（注册表与启动文件夹）"), Kind = NodeKind.Dir, RelPath = "Startup/System", Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true }
        };
    }
    private static List<NodeVm> LoadStartupGroup(NodeVm parent)
    {
        var list = new List<NodeVm>();
        var entries = parent.RelPath == "Startup/User" ? StartupCatalog.User() : StartupCatalog.System();
        foreach (var entry in entries)
            list.Add(new NodeVm { Label = entry.Name, Detail = entry.Detail, FullPath = entry.FilePath, RelPath = Fmt.SafeName(entry.Name), RegistryKey = entry.Key, ValueName = entry.ValueName, IconPath = entry.IconPath, Kind = NodeKind.Dir, Parent = parent, CanExpand = false, IsChecked = parent.IsChecked == true });
        return list;
    }
    private static List<NodeVm> LoadStartMenu(NodeVm parent)
    {
        var list = new List<NodeVm>();
        try
        {
            var system = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs");
            if (Directory.Exists(system))
                list.Add(new NodeVm { Label = Loc.T("系统"), Detail = system, FullPath = system, RelPath = "System", Kind = NodeKind.Dir, Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true });
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var usersRoot = Path.Combine(Path.GetPathRoot(profile) ?? @"C:\", "Users");
            if (Directory.Exists(usersRoot))
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "System" };
                foreach (var userDir in Directory.EnumerateDirectories(usersRoot).OrderBy(d => Path.GetFileName(d), StringComparer.CurrentCultureIgnoreCase))
                {
                    var programs = Path.Combine(userDir, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs");
                    if (!Directory.Exists(programs)) continue;
                    var name = Path.GetFileName(userDir);
                    var rel = Fmt.SafeName(name);
                    if (!seen.Add(rel)) continue;
                    list.Add(new NodeVm { Label = name, Detail = programs, FullPath = programs, RelPath = rel, Kind = NodeKind.Dir, Parent = parent, CanExpand = true, IsChecked = parent.IsChecked == true });
                }
            }
        }
        catch { }
        return list;
    }
    private static bool HasSubDir(string path)
    {
        try
        {
            using var e = Directory.EnumerateDirectories(path, "*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).GetEnumerator();
            return e.MoveNext();
        }
        catch { return false; }
    }
    private static bool HasFile(string path)
    {
        try
        {
            using var e = Directory.EnumerateFiles(path, "*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).GetEnumerator();
            return e.MoveNext();
        }
        catch { return false; }
    }
    private static NodeVm? VmOf(object sender)
    {
        if (sender is not FrameworkElement fe) return null;
        return fe.DataContext as NodeVm ?? (fe.DataContext as TreeViewNode)?.Content as NodeVm;
    }
    private void NodeCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        NodeVm? vm = VmOf(box);
        if (vm == null) return;
        bool desired = box.IsChecked == true;
        vm.SetCascade(desired);
        box.IsChecked = desired;
        SyncAncestors(vm.Parent);
    }
    private static void SyncAncestors(NodeVm? node)
    {
        while (node != null)
        {
            node.RefreshFromChildren();
            node = node.Parent;
        }
    }
    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var picked = FolderPickerInterop.Pick(hwnd, DestBox.Text);
            if (!string.IsNullOrEmpty(picked))
            {
                DestBox.Text = picked;
                UpdateFreeText();
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
    }
    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dest = DestBox.Text.Trim();
        if (dest.Length == 0)
        {
            await ShowDialogAsync(Loc.T("请先选择备份目标目录。"));
            return;
        }
        try { Directory.CreateDirectory(dest); }
        catch { await ShowDialogAsync(Loc.T("无法创建备份目标目录，请检查权限。")); return; }
        var jobs = await CollectJobsAsync(dest);
        if (jobs.Count == 0)
        {
            await ShowDialogAsync(Loc.T("请至少勾选一个需要备份的项目。"));
            return;
        }
        string destFull;
        try { destFull = Path.GetFullPath(dest).TrimEnd('\\') + "\\"; } catch { destFull = ""; }
        if (destFull.Length > 0)
        {
            foreach (var job in jobs)
            {
                if (job.Source.Length == 0 || job.Files.Count > 0 || job.Drivers.Count > 0 || job.RegValues.Count > 0 || job.RegistryKeys.Count > 0) continue;
                try
                {
                    var src = Path.GetFullPath(job.Source).TrimEnd('\\') + "\\";
                    if (destFull.StartsWith(src, StringComparison.OrdinalIgnoreCase) && !job.Excludes.Contains(dest)) job.Excludes.Add(dest);
                }
                catch { }
            }
        }
        SaveCfgFromUi();
        _cfg.Save();
        SetBusy(true);
        Bar.Value = 0;
        _cts = new CancellationTokenSource();
        try
        {
            _logWriter = new StreamWriter(Path.Combine(dest, "backup.log"), append: true);
        }
        catch { _logWriter = null; }
        AppendLog("备份目标：" + dest);
        StatusText.Text = Loc.T("正在备份...");
        try
        {
            int retry = double.IsNaN(RetryBox.Value) ? 1 : (int)RetryBox.Value;
            var runner = new BackupRunner(AppendLog,
                text => DispatcherQueue.TryEnqueue(() => StatusText.Text = text),
                value => DispatcherQueue.TryEnqueue(() => Bar.Value = value * 100),
                BackupModeCheck.IsChecked == true,
                AskRetryAsync);
            AppendLog(runner.TrustedInstallerAvailable
                ? "已启用 TrustedInstaller 权限执行备份。"
                : "未获得 TrustedInstaller 权限，将使用当前权限执行备份。");
            int failed = await runner.RunAsync(jobs, dest, retry, BackupModeCheck.IsChecked == true, _cts.Token);
            DispatcherQueue.TryEnqueue(() => Bar.Value = 100);
            StatusText.Text = Loc.T(failed == 0 ? "备份完成" : "备份失败");
            await ShowDialogAsync(Loc.T(failed == 0 ? "备份完成" : "备份失败"));
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = Loc.T("已取消");
            AppendLog(Loc.T("备份已取消。"));
        }
        finally
        {
            try { _logWriter?.Dispose(); } catch { }
            _logWriter = null;
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            UpdateFreeText();
        }
    }
    private async Task LoadAppsAtStartupAsync()
    {
        var apps = _rootVms.FirstOrDefault(v => v.RelPath == "Applications");
        if (apps == null || apps.Loaded) return;
        apps.Loaded = true;
        var kids = await Task.Run(() => LoadApps(apps));
        if (_map.TryGetValue(apps, out var node))
        {
            node.HasUnrealizedChildren = false;
            foreach (var c in kids)
            {
                apps.Children.Add(c);
                node.Children.Add(CreateNode(c));
            }
            foreach (var c in kids)
            {
                if (c.IconPng.Length > 0) LoadIconPng(c);
                else if (c.IconPath.Length > 0) _ = LoadIconAsync(c);
            }
        }
    }
    private async Task<List<BackupJob>> CollectJobsAsync(string dest)
    {
        if (_appsTask != null) await _appsTask;
        var jobs = new List<BackupJob>();
        foreach (var root in _rootVms)
        {
            if (root.RelPath == "StartMenu")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var startTarget = Path.Combine(dest, "StartMenu");
                if (root.IsChecked == true)
                {
                    foreach (var item in root.Children)
                    {
                        if (item.IsChecked == false) continue;
                        var excludes = new List<string>();
                        CollectUnchecked(item, excludes);
                        jobs.Add(new BackupJob { Id = "StartMenu/" + item.RelPath, Name = Loc.T("开始菜单") + "\\" + item.Label, Source = item.FullPath, Target = Path.Combine(startTarget, item.RelPath), Excludes = excludes });
                    }
                }
                else
                {
                    CollectCheckedChildren(root, startTarget, Loc.T("开始菜单"), jobs, new List<string>());
                }
                continue;
            }
            if (root.RelPath == "Applications")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var keys = root.Children
                    .Where(a => root.IsChecked == true || a.IsChecked == true)
                    .Select(a => a.RegistryKey)
                    .Where(k => k.Length > 0)
                    .ToList();
                if (keys.Count > 0)
                    jobs.Add(new BackupJob { Id = "Applications", Name = Loc.T("应用列表"), Source = "注册表", Target = Path.Combine(dest, "Applications.reg"), RegistryKeys = keys });
                continue;
            }
            if (root.RelPath == "Fonts")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var selected = root.Children
                    .Where(f => root.IsChecked == true || f.IsChecked == true)
                    .Select(f => f.FullPath)
                    .Where(f => File.Exists(f))
                    .ToList();
                var userDir = FontCatalog.UserFontDir;
                var systemFiles = selected.Where(f => !f.StartsWith(userDir, StringComparison.OrdinalIgnoreCase)).ToList();
                var userFiles = selected.Where(f => f.StartsWith(userDir, StringComparison.OrdinalIgnoreCase)).ToList();
                if (systemFiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "Fonts", Name = Loc.T("字体备份"), Source = FontCatalog.SystemFontDir, Target = Path.Combine(dest, "Fonts"), Files = systemFiles });
                if (userFiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "UserFonts", Name = Loc.T("字体备份（用户）"), Source = userDir, Target = Path.Combine(dest, "UserFonts"), Files = userFiles });
                continue;
            }
            if (root.RelPath == "Themes")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var files = new List<string>();
                foreach (var theme in root.Children.Where(t => root.IsChecked == true || t.IsChecked == true))
                    files.AddRange(ThemeCatalog.CollectFiles(theme.FullPath));
                files = files.Distinct(StringComparer.OrdinalIgnoreCase).Where(f => File.Exists(f)).ToList();
                var themeFiles = files.Where(f => f.EndsWith(".theme", StringComparison.OrdinalIgnoreCase)).ToList();
                var pictureFiles = files.Where(f => !f.EndsWith(".theme", StringComparison.OrdinalIgnoreCase)).ToList();
                if (themeFiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "Themes", Name = Loc.T("主题备份"), Source = ThemeCatalog.Dir, Target = Path.Combine(dest, "Themes"), Files = themeFiles });
                if (pictureFiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "ThemePictures", Name = Loc.T("主题备份（图片）"), Source = ThemeCatalog.Dir, Target = Path.Combine(dest, "Themes", "Pictures"), Files = pictureFiles });
                continue;
            }
            if (root.RelPath == "Drivers")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var drivers = root.Children
                    .Where(d => root.IsChecked == true || d.IsChecked == true)
                    .Select(d => d.FullPath)
                    .Where(d => d.Length > 0)
                    .ToList();
                if (drivers.Count > 0)
                    jobs.Add(new BackupJob { Id = "Drivers", Name = Loc.T("驱动备份"), Source = "驱动", Target = Path.Combine(dest, "Drivers"), Drivers = drivers });
                continue;
            }
            if (root.RelPath == "OpenWith")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var keys = root.Children
                    .Where(c => root.IsChecked == true || c.IsChecked == true)
                    .Select(c => c.RegistryKey)
                    .Where(k => k.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (keys.Count > 0)
                    jobs.Add(new BackupJob { Id = "OpenWith", Name = Loc.T("打开方式"), Source = "注册表", Target = Path.Combine(dest, "OpenWith", "OpenWith.reg"), RegistryKeys = keys });
                continue;
            }
            if (root.RelPath == "ContextMenu")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                foreach (var group in root.Children)
                    if (group.IsChecked != false) await LoadChildrenAsync(group);
                var keys = root.Children
                    .Where(g => g.IsChecked != false)
                    .SelectMany(g => g.Children.Where(c => g.IsChecked == true || c.IsChecked == true))
                    .Select(c => c.RegistryKey)
                    .Where(k => k.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (keys.Count > 0)
                    jobs.Add(new BackupJob { Id = "ContextMenu", Name = Loc.T("右键菜单"), Source = "注册表", Target = Path.Combine(dest, "ContextMenu", "ContextMenu.reg"), RegistryKeys = keys });
                continue;
            }
            if (root.RelPath == "Environment")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var userValues = new List<RegValueEntry>();
                var systemValues = new List<RegValueEntry>();
                foreach (var group in root.Children)
                {
                    if (group.IsChecked == false) continue;
                    if (!group.Loaded) await LoadChildrenAsync(group);
                    foreach (var item in group.Children.Where(c => group.IsChecked == true || c.IsChecked == true))
                    {
                        var value = StartupCatalog.Read(item.RegistryKey, item.ValueName);
                        if (value == null) continue;
                        if (item.Children.Count > 0)
                        {
                            var selected = item.Children.Where(c => c.IsChecked != false).Select(c => c.Label).ToList();
                            value = new RegValueEntry { Key = value.Key, Name = value.Name, Type = value.Type, Data = string.Join(";", selected) };
                        }
                        if (group.RelPath.EndsWith("/User", StringComparison.Ordinal)) userValues.Add(value);
                        else systemValues.Add(value);
                    }
                }
                if (userValues.Count > 0)
                    jobs.Add(new BackupJob { Id = "EnvUser", Name = Loc.T("环境变量（用户）"), Source = "注册表", Target = Path.Combine(dest, "Environment", "User.reg"), RegValues = userValues });
                if (systemValues.Count > 0)
                    jobs.Add(new BackupJob { Id = "EnvSystem", Name = Loc.T("环境变量（系统）"), Source = "注册表", Target = Path.Combine(dest, "Environment", "System.reg"), RegValues = systemValues });
                continue;
            }
            if (root.RelPath == "Network")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var profiles = root.Children
                    .Where(c => root.IsChecked == true || c.IsChecked == true)
                    .Select(c => c.Label)
                    .Where(n => n.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (profiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "Network", Name = Loc.T("网络列表"), Source = "网络", Target = Path.Combine(dest, "Network"), NetworkProfiles = profiles });
                continue;
            }
            if (root.RelPath == "Startup")
            {
                if (root.IsChecked != false) await LoadChildrenAsync(root);
                var values = new List<RegValueEntry>();
                var userFiles = new List<string>();
                var systemFiles = new List<string>();
                foreach (var group in root.Children)
                {
                    if (group.IsChecked == false) continue;
                    if (!group.Loaded) await LoadChildrenAsync(group);
                    foreach (var item in group.Children.Where(c => group.IsChecked == true || c.IsChecked == true))
                    {
                        if (item.FullPath.Length > 0 && File.Exists(item.FullPath))
                        {
                            if (group.RelPath.EndsWith("/User", StringComparison.Ordinal)) userFiles.Add(item.FullPath);
                            else systemFiles.Add(item.FullPath);
                        }
                        else if (item.RegistryKey.Length > 0)
                        {
                            var value = StartupCatalog.Read(item.RegistryKey, item.ValueName);
                            if (value != null) values.Add(value);
                        }
                    }
                }
                if (values.Count > 0)
                    jobs.Add(new BackupJob { Id = "Startup", Name = Loc.T("开机启动项（注册表）"), Source = "启动项", Target = Path.Combine(dest, "Startup", "Startup.reg"), RegValues = values });
                if (userFiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "StartupUser", Name = Loc.T("开机启动项（用户文件夹）"), Source = StartupCatalog.UserDir, Target = Path.Combine(dest, "Startup", "User"), Files = userFiles });
                if (systemFiles.Count > 0)
                    jobs.Add(new BackupJob { Id = "StartupSystem", Name = Loc.T("开机启动项（系统文件夹）"), Source = StartupCatalog.SystemDir, Target = Path.Combine(dest, "Startup", "System"), Files = systemFiles });
                continue;
            }
            var rootTarget = Path.Combine(dest, root.RelPath);
            var fileExcludes = root.RelPath == "UserProfile" ? new List<string> { "NTUSER.DAT*" } : new List<string>();
            if (root.IsChecked == true)
            {
                var excludes = new List<string>();
                CollectUnchecked(root, excludes);
                jobs.Add(new BackupJob { Id = root.RelPath, Name = root.Label, Source = root.FullPath, Target = rootTarget, Excludes = excludes, ExcludeFiles = fileExcludes });
            }
            else
            {
                CollectCheckedChildren(root, dest, root.Label, jobs, fileExcludes);
            }
        }
        return jobs;
    }
    private static void CollectUnchecked(NodeVm parent, List<string> excludes)
    {
        foreach (var c in parent.Children)
        {
            if (c.IsChecked == false) excludes.Add(c.FullPath);
            else CollectUnchecked(c, excludes);
        }
    }
    private static void CollectCheckedChildren(NodeVm parent, string rootTarget, string prefix, List<BackupJob> jobs, List<string> fileExcludes)
    {
        foreach (var c in parent.Children)
        {
            if (c.IsChecked == true)
            {
                if (File.Exists(c.FullPath))
                {
                    var fileTarget = Path.GetDirectoryName(Path.Combine(rootTarget, c.RelPath)) ?? rootTarget;
                    jobs.Add(new BackupJob { Id = "File/" + c.RelPath, Name = prefix + "\\" + c.Label, Source = Path.GetDirectoryName(c.FullPath) ?? "", Target = fileTarget, Files = new List<string> { c.FullPath } });
                    continue;
                }
                var excludes = new List<string>();
                CollectUnchecked(c, excludes);
                jobs.Add(new BackupJob { Id = c.RelPath, Name = prefix + "\\" + c.Label, Source = c.FullPath, Target = Path.Combine(rootTarget, c.RelPath), Excludes = excludes, ExcludeFiles = fileExcludes });
            }
            else if (c.IsChecked == null)
            {
                CollectCheckedChildren(c, rootTarget, prefix + "\\" + c.Label, jobs, fileExcludes);
            }
        }
    }
    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = Loc.T("正在取消...");
        _cts?.Cancel();
    }
    private void Nav_SelectionChanged(Microsoft.UI.Xaml.Controls.NavigationView sender, Microsoft.UI.Xaml.Controls.NavigationViewSelectionChangedEventArgs args)
    {
        int index = args.IsSettingsSelected ? 2 : args.SelectedItem is Microsoft.UI.Xaml.Controls.NavigationViewItem item && (item.Tag as string) == "restore" ? 1 : 0;
        ShowPage(index);
    }
    private void ShowPage(int index)
    {
        BackupPage.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        RestorePage.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
    }
    private async void RestoreBrowse_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var picked = FolderPickerInterop.Pick(hwnd, RestoreFolderBox.Text);
            if (string.IsNullOrEmpty(picked)) return;
            await RecognizeRestoreAsync(picked);
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
    }
    private async Task RecognizeRestoreAsync(string folder)
    {
        try
        {
            RestoreFolderBox.Text = folder;
            RestoreStatus.Text = Loc.T("正在识别...");
            RestoreStartButton.IsEnabled = false;
            var items = await Task.Run(() => RestoreEngine.Recognize(folder));
            _restoreItems.Clear();
            _restoreItems.AddRange(items);
            RestoreList.ItemsSource = null;
            RestoreList.ItemsSource = _restoreItems;
            RestoreCountText.Text = items.Count == 0 ? Loc.T("未识别到可恢复内容") : Loc.Count(items.Count);
            RestoreBar.Value = 0;
            RestoreStatus.Text = Loc.T("就绪");
            RestoreStartButton.IsEnabled = items.Count > 0;
        }
        catch (Exception ex)
        {
            App.Log(ex);
            RestoreStatus.Text = Loc.T("识别失败");
        }
    }
    private void RestoreCheck_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && box.DataContext is RestoreItem item && box.IsChecked != item.Selected) box.IsChecked = item.Selected;
    }
    private void RestoreCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && box.DataContext is RestoreItem item) item.Selected = box.IsChecked == true;
    }
    private async void RestoreStart_Click(object sender, RoutedEventArgs e)
    {
        if (_restoreBusy) return;
        if (_restoreItems.Count == 0)
        {
            await ShowDialogAsync(Loc.T("请先选择备份文件夹并识别内容。"));
            return;
        }
        int count = _restoreItems.Count(i => i.Selected);
        if (count == 0)
        {
            await ShowDialogAsync(Loc.T("请至少勾选一项需要写入的内容。"));
            return;
        }
        if (!await ConfirmAsync(string.Format(Loc.T("将把选中的 {0} 项内容写回系统，可能覆盖现有文件，是否继续？"), count))) return;
        _restoreBusy = true;
        SetRestoreBusy(true);
        RestoreBar.Value = 0;
        RestoreStatus.Text = Loc.T("正在写入...");
        _cts = new CancellationTokenSource();
        try
        {
            int failed = await RestoreEngine.RunAsync(_restoreItems, RestoreFolderBox.Text.Trim(), value => DispatcherQueue.TryEnqueue(() => RestoreBar.Value = value * 100), text => DispatcherQueue.TryEnqueue(() => RestoreStatus.Text = text), _cts.Token);
            DispatcherQueue.TryEnqueue(() => RestoreBar.Value = 100);
            RestoreStatus.Text = Loc.T(failed == 0 ? "恢复完成" : "恢复失败");
            await ShowDialogAsync(Loc.T(failed == 0 ? "恢复完成" : "恢复失败"));
        }
        catch (OperationCanceledException)
        {
            RestoreStatus.Text = Loc.T("已取消");
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _restoreBusy = false;
            SetRestoreBusy(false);
        }
    }
    private void SetRestoreBusy(bool busy)
    {
        RestoreBrowseButton.IsEnabled = !busy;
        RestoreStartButton.IsEnabled = !busy && _restoreItems.Count > 0;
        RestoreOpenButton.IsEnabled = !busy;
        RestoreList.IsEnabled = !busy;
    }
    private void RestoreOpen_Click(object sender, RoutedEventArgs e)
    {
        var folder = RestoreFolderBox.Text.Trim();
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            _ = ShowDialogAsync(Loc.T("文件夹不存在。"));
            return;
        }
        try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true }); } catch { }
    }
    private async Task<bool> ConfirmAsync(string text)
    {
        var dialog = new ContentDialog { Title = Loc.T("确认"), Content = text, PrimaryButtonText = Loc.T("继续"), CloseButtonText = Loc.T("取消"), DefaultButton = ContentDialogButton.Primary, XamlRoot = RootGrid.XamlRoot };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dest = DestBox.Text.Trim();
        if (dest.Length == 0 || !Directory.Exists(dest))
        {
            _ = ShowDialogAsync(Loc.T("目标目录不存在。"));
            return;
        }
        try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dest + "\"") { UseShellExecute = true }); } catch { }
    }
    private void SaveCfgFromUi()
    {
        _cfg.Destination = DestBox.Text.Trim();
        _cfg.Retry = double.IsNaN(RetryBox.Value) ? 1 : (int)RetryBox.Value;
        _cfg.UseBackupMode = BackupModeCheck.IsChecked == true;
        foreach (var vm in _rootVms)
        {
            if (vm.RelPath == "Applications") _cfg.RootApplications = vm.IsChecked == true;
            else if (vm.RelPath == "StartMenu") _cfg.RootStartMenu = vm.IsChecked == true;
            else if (vm.RelPath == "UserProfile") _cfg.RootUserProfile = vm.IsChecked == true;
            else if (vm.RelPath == "ProgramFiles") _cfg.RootProgramFiles = vm.IsChecked == true;
            else if (vm.RelPath == "ProgramFilesX86") _cfg.RootProgramFilesX86 = vm.IsChecked == true;
            else if (vm.RelPath == "ProgramData") _cfg.RootProgramData = vm.IsChecked == true;
            else if (vm.RelPath == "Fonts") _cfg.RootFonts = vm.IsChecked == true;
            else if (vm.RelPath == "Themes") _cfg.RootThemes = vm.IsChecked == true;
            else if (vm.RelPath == "Drivers") _cfg.RootDrivers = vm.IsChecked == true;
            else if (vm.RelPath == "Startup") _cfg.RootStartup = vm.IsChecked == true;
            else if (vm.RelPath == "OpenWith") _cfg.RootOpenWith = vm.IsChecked == true;
            else if (vm.RelPath == "ContextMenu") _cfg.RootContextMenu = vm.IsChecked == true;
            else if (vm.RelPath == "Environment") _cfg.RootEnvironment = vm.IsChecked == true;
            else if (vm.RelPath == "Network") _cfg.RootNetwork = vm.IsChecked == true;
        }
    }
    private void SetBusy(bool busy)
    {
        _busy = busy;
        StartButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
        BrowseButton.IsEnabled = !busy;
        DestBox.IsEnabled = !busy;
        ScopeTree.IsEnabled = !busy;
        RetryBox.IsEnabled = !busy;
        BackupModeCheck.IsEnabled = !busy;
        if (!busy) Bar.Value = 0;
    }
    private void UpdateFreeText()
    {
        try
        {
            var dest = DestBox.Text.Trim();
            if (dest.Length == 0)
            {
                FreeText.Text = "";
                return;
            }
            var root = Path.GetPathRoot(dest);
            if (string.IsNullOrEmpty(root)) { FreeText.Text = ""; return; }
            var drive = new DriveInfo(root);
            FreeText.Text = drive.IsReady ? Loc.T("可用空间：") + Fmt.Size(drive.AvailableFreeSpace) : "";
        }
        catch { FreeText.Text = ""; }
    }
    private void AppendLog(string text)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {text}";
        try { _logWriter?.WriteLine(line); _logWriter?.Flush(); } catch { }
    }
    private async Task ShowDialogAsync(string text)
    {
        var dialog = new ContentDialog { Title = Loc.T("提示"), Content = text, CloseButtonText = Loc.T("确定"), XamlRoot = RootGrid.XamlRoot };
        await dialog.ShowAsync();
    }
    private Task<bool> AskRetryAsync(BackupJob job, string reason)
    {
        var tcs = new TaskCompletionSource<bool>();
        bool queued = DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                var dialog = new ContentDialog
                {
                    Title = Loc.T("备份项目失败"),
                    Content = $"{job.Name}\r\n{reason}",
                    PrimaryButtonText = Loc.T("重试"),
                    SecondaryButtonText = Loc.T("取消全部"),
                    CloseButtonText = Loc.T("跳过"),
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = RootGrid.XamlRoot
                };
                var result = await dialog.ShowAsync();
                if (result == ContentDialogResult.Secondary)
                {
                    try { _cts?.Cancel(); } catch { }
                    tcs.TrySetResult(false);
                    return;
                }
                tcs.TrySetResult(result == ContentDialogResult.Primary);
            }
            catch (Exception ex)
            {
                AppendLog(ex.Message);
                tcs.TrySetResult(false);
            }
        });
        if (!queued) tcs.TrySetResult(false);
        return tcs.Task;
    }
    private async Task ScanSizesAsync()
    {
        foreach (var vm in _rootVms)
        {
            if (vm.FullPath.Length == 0) continue;
            var path = vm.FullPath;
            var size = await Task.Run(() => DirSize(path));
            if (size >= 0) vm.Detail = $"{path}  ·  {Fmt.Size(size)}";
        }
    }
    private static long DirSize(string path)
    {
        long total = 0;
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var file in Directory.EnumerateFiles(path, "*", options))
            {
                try { total += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        return total;
    }
}
