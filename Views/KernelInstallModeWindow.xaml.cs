using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using iNKORE.UI.WPF.Modern;
using iNKORE.UI.WPF.Modern.Controls.Helpers;
using iNKORE.UI.WPF.Modern.Controls.Primitives;
using iNKORE.UI.WPF.Modern.Helpers.Styles;
using Microsoft.Extensions.DependencyInjection;
using SteamLuaManager.Services;

namespace SteamLuaManager.Views;

// 内核安装方式：None=取消 / Bundled=内嵌离线安装 / Online=联网下载安装
public enum KernelInstallMode
{
    None,
    Bundled,
    Online
}

// 安装方式选择弹窗：保留原有联网下载流程，同时提供内嵌内核离线安装。
// 样式与 UpdateLogWindow 一致（跟随主题材质、隐藏系统标题栏、自排可拖动标题区）。
public partial class KernelInstallModeWindow : Window
{
    public KernelInstallMode Mode { get; private set; } = KernelInstallMode.None;

    public KernelInstallModeWindow(string? bundledVersion)
    {
        InitializeComponent();
        WindowHelper.SetUseModernWindowStyle(this, true);
        WindowHelper.SetCornerStyle(this, WindowCornerStyle.Round);
        TitleBar.SetHeight(this, 0);
        ApplyBackdrop();

        Title = L.Get("Kernel_InstallModeTitle");
        var ver = string.IsNullOrWhiteSpace(bundledVersion) ? L.Get("Kernel_BundledVersionLabel") : bundledVersion;
        BundledDescText.Text = L.Get("Kernel_InstallModeBundledDesc", ver);
    }

    // 材质跟随设置里的背景选择；浅色/深色分别走不同的 Acrylic 底色，纯色模式直接给实底
    private void ApplyBackdrop()
    {
        try
        {
            var backdropType = App.ServiceProvider?.GetRequiredService<ISettingsService>().Load().SelectedBackdrop
                               ?? "Acrylic10";
            if (!Enum.TryParse<BackdropType>(backdropType, true, out var parsedBackdrop))
                parsedBackdrop = BackdropType.Acrylic10;
            WindowHelper.SetSystemBackdropType(this, parsedBackdrop);
            var isLight = ThemeManager.Current.ActualApplicationTheme == ApplicationTheme.Light;
            if (parsedBackdrop == BackdropType.None)
            {
                Background = isLight
                    ? new SolidColorBrush(Color.FromArgb(0xFF, 0xF5, 0xF5, 0xF5))
                    : new SolidColorBrush(Color.FromArgb(0xFF, 0x1E, 0x1E, 0x1E));
            }
            else
            {
                if (isLight)
                {
                    BackdropHelper.RemoveDarkMode(this);
                    WindowHelper.SetAcrylic10Color(this, Color.FromArgb(0xF0, 0xF5, 0xF5, 0xF5));
                }
                else
                {
                    WindowHelper.SetAcrylic10Color(this, Color.FromArgb(0xCC, 0x1E, 0x1E, 0x1E));
                    BackdropHelper.ApplyDarkMode(this);
                }
                Background = null;
            }
        }
        catch { }
    }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void BundledButton_Click(object sender, RoutedEventArgs e)
    {
        Mode = KernelInstallMode.Bundled;
        Close();
    }

    private void OnlineButton_Click(object sender, RoutedEventArgs e)
    {
        Mode = KernelInstallMode.Online;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();
}
