using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Controls.Ruleset;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Services;
using ClassIsland.Shared;
using ClassIsland.ViewModels.SettingsPages;

namespace ClassIsland.Views.SettingPages;

/// <summary>
/// GeneralSettingsPage.xaml 的交互逻辑
/// </summary>
[Group("classisland.general")]
[SettingsPageInfo("general", "基本", SettingsPageCategory.Internal)]
public partial class GeneralSettingsPage : SettingsPageBase
{
    public static List<FilePickerFileType> ImageFileTypes { get; } = [FilePickerFileTypes.ImageAll];

    public GeneralSettingsViewModel ViewModel { get; } = IAppHost.GetService<GeneralSettingsViewModel>();

    public GeneralSettingsPage()
    {
        InitializeComponent();
        DataContext = this;
        ((RulesetControl)this.FindResource("RulesetControl")).Ruleset = this.ViewModel.SettingsService.Settings.HideRules;
    }

    private int _settingsPasswordRefreshVersion;

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.Settings.IsWaitForTransientDisabled) 
            or nameof(SettingsService.Settings.AnimationLevel))
        {
            RequestRestart();
        }
    }

    private void ButtonCloseMigrationTip_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SettingsService.Settings.ShowComponentsMigrateTip = false;
    }

    private void ButtonWeekOffsetSettingsButtons_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.IsWeekOffsetSettingsOpen = false;
    }

    private void ButtonWeekOffsetSettingsOpen_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.IsWeekOffsetSettingsOpen = true;
    }

    private void ButtonCloseSellingAnnouncementBanner_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SettingsService.Settings.ShowSellingAnnouncement = false;
    }
    
    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        
    }

    private async void GeneralSettingsPage_OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.SettingsService.Settings.PropertyChanged += SettingsOnPropertyChanged;
        ViewModel.PropertyChanged += ViewModelOnPropertyChanged;
        SettingsSecurityService.StateChanged += SettingsSecurityService_OnStateChanged;
        await RefreshSettingsPasswordStateAsync();
    }
    
    private void GeneralSettingsPage_OnUnloaded(object sender, RoutedEventArgs e)
    {
        _settingsPasswordRefreshVersion++;
        SettingsSecurityService.StateChanged -= SettingsSecurityService_OnStateChanged;
        ViewModel.SettingsService.Settings.PropertyChanged -= SettingsOnPropertyChanged;
        ViewModel.PropertyChanged -= ViewModelOnPropertyChanged;
    }

    private void SettingsSecurityService_OnStateChanged(object? sender, EventArgs e)
    {
        // 成功提交可能在后台线程上完成，同时设置窗口隐藏时页面也未必会再次触发 Loaded，
        // 因此由服务主动通知，并统一切回 UI 线程重新读取权威状态。
        Dispatcher.UIThread.Post(() => _ = RefreshSettingsPasswordStateAsync());
    }

    private async void SettingsExpanderItemPreviewSplash_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.IsSplashPreviewing = true;
        try
        {
            IAppHost.GetService<ISplashService>().ResetSplashText();
            var splash = IAppHost.GetService<ISplashProvider>();
            await splash.StartSplash();
            await Task.Delay(5000);
            await splash.EndSplash();
        }
        finally
        {
            ViewModel.IsSplashPreviewing = false;
        }
    }

    private ISettingsSecurityService SettingsSecurityService => IAppHost.GetService<ISettingsSecurityService>();

    private async Task<SettingsSecurityStatus?> RefreshSettingsPasswordStateAsync()
    {
        var refreshVersion = ++_settingsPasswordRefreshVersion;
        try
        {
            var status = await SettingsSecurityService.GetStatusAsync();
            if (refreshVersion != _settingsPasswordRefreshVersion)
            {
                // 已经有更新的刷新请求，丢弃这次过期结果，避免旧状态覆盖新状态。
                return status;
            }

            switch (status.State)
            {
                case SettingsSecurityState.Disabled:
                    TextBlockSettingsPasswordStatus.Text = "未启用";
                    ButtonSettingsPasswordManage.Content = "设置密码";
                    ButtonSettingsPasswordManage.IsEnabled = true;
                    ButtonSettingsPasswordRemove.IsVisible = false;
                    break;
                case SettingsSecurityState.Enabled:
                    TextBlockSettingsPasswordStatus.Text = "已启用";
                    ButtonSettingsPasswordManage.Content = "修改密码";
                    ButtonSettingsPasswordManage.IsEnabled = true;
                    ButtonSettingsPasswordRemove.IsVisible = true;
                    break;
                case SettingsSecurityState.Unavailable:
                    TextBlockSettingsPasswordStatus.Text = "系统安全存储不可用";
                    ButtonSettingsPasswordManage.Content = "设置密码";
                    ButtonSettingsPasswordManage.IsEnabled = false;
                    ButtonSettingsPasswordRemove.IsVisible = false;
                    break;
                case SettingsSecurityState.Corrupted:
                    TextBlockSettingsPasswordStatus.Text = "保护数据异常";
                    ButtonSettingsPasswordManage.Content = "设置密码";
                    ButtonSettingsPasswordManage.IsEnabled = false;
                    ButtonSettingsPasswordRemove.IsVisible = false;
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            return status;
        }
        catch (Exception ex)
        {
            if (refreshVersion != _settingsPasswordRefreshVersion)
            {
                return null;
            }

            TextBlockSettingsPasswordStatus.Text = "无法读取保护状态";
            ButtonSettingsPasswordManage.Content = "设置密码";
            ButtonSettingsPasswordManage.IsEnabled = false;
            ButtonSettingsPasswordRemove.IsVisible = false;
            this.ShowErrorToast("无法读取本地设置密码保护状态", ex);
            return null;
        }
    }

    private async void ButtonSettingsPasswordManage_OnClick(object? sender, RoutedEventArgs e)
    {
        var status = await RefreshSettingsPasswordStateAsync();
        if (status == null)
        {
            return;
        }

        if (status.State is not (SettingsSecurityState.Disabled or SettingsSecurityState.Enabled))
        {
            this.ShowErrorToast(status.ErrorMessage ?? "系统安全存储不可用，暂时无法管理本地设置密码。");
            return;
        }

        await ShowSettingsPasswordDialogAsync(
            status.State == SettingsSecurityState.Enabled
                ? SettingsPasswordDialogMode.Change
                : SettingsPasswordDialogMode.Create);
    }

    private async void ButtonSettingsPasswordRemove_OnClick(object? sender, RoutedEventArgs e)
    {
        var status = await RefreshSettingsPasswordStateAsync();
        if (status == null)
        {
            return;
        }

        if (status.State != SettingsSecurityState.Enabled)
        {
            this.ShowErrorToast(status.ErrorMessage ?? "当前没有已启用的本地设置密码。");
            return;
        }

        await ShowSettingsPasswordDialogAsync(SettingsPasswordDialogMode.Remove);
    }

    private async Task ShowSettingsPasswordDialogAsync(SettingsPasswordDialogMode mode)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        try
        {
            var dialog = new SettingsPasswordDialog(SettingsSecurityService, mode);
            await dialog.ShowDialog(owner);
            if (dialog.DialogResult)
            {
                if (mode == SettingsPasswordDialogMode.Remove && owner is SettingsWindowNew settingsWindow)
                {
                    // 密码已移除且下次打开需要重新创建，不能继续停留在已解锁的设置界面中。
                    settingsWindow.Close();
                    return;
                }

                var message = mode switch
                {
                    SettingsPasswordDialogMode.Create => "已设置本地设置密码，下次打开设置时需要验证。",
                    SettingsPasswordDialogMode.Change => "已修改本地设置密码，下次打开设置时需要使用新密码。",
                    SettingsPasswordDialogMode.Remove => "已移除本地设置密码，下次打开设置时需要重新创建。",
                    _ => "操作已完成。"
                };
                this.ShowSuccessToast(message);
            }
        }
        catch (Exception ex)
        {
            this.ShowErrorToast("无法完成本地设置密码操作", ex);
        }
        finally
        {
            await RefreshSettingsPasswordStateAsync();
        }
    }
}
