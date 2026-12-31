using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ClassIsland.Core.Controls;
using ClassIsland.Services;
using ClassIsland.Shared;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Views;

/// <summary>
/// 本地设置密码对话框的工作模式。
/// </summary>
public enum SettingsPasswordDialogMode
{
    /// <summary>
    /// 打开设置前验证本地设置密码。
    /// </summary>
    Verify,

    /// <summary>
    /// 首次设置本地设置密码。
    /// </summary>
    Create,

    /// <summary>
    /// 验证当前密码后修改本地设置密码。
    /// </summary>
    Change,

    /// <summary>
    /// 验证当前密码后移除本地设置密码。
    /// </summary>
    Remove
}

/// <summary>
/// 用于验证、设置、修改和移除本地设置密码的对话框。
/// </summary>
public partial class SettingsPasswordDialog : MyWindow
{
    private readonly ISettingsSecurityService _settingsSecurityService;
    private readonly SettingsPasswordDialogMode _mode;
    private readonly ILogger<SettingsPasswordDialog> _logger = IAppHost.GetService<ILogger<SettingsPasswordDialog>>();

    private bool _isBusy;
    private bool _isClosed;
    private bool _completed;

    /// <summary>
    /// 对话框是否已成功完成其操作。取消或直接关闭时为 false。
    /// </summary>
    public bool DialogResult { get; private set; }

    public SettingsPasswordDialog(
        ISettingsSecurityService settingsSecurityService,
        SettingsPasswordDialogMode mode)
    {
        _settingsSecurityService = settingsSecurityService;
        _mode = mode;
        InitializeComponent();
        ConfigureForMode();
    }

    private void ConfigureForMode()
    {
        PanelNewPassword.IsVisible = false;
        PanelConfirmPassword.IsVisible = false;
        PanelCurrentPassword.IsVisible = true;

        switch (_mode)
        {
            case SettingsPasswordDialogMode.Verify:
                TextBlockTitle.Text = "验证本地设置密码";
                TextBlockDescription.Text = "要打开应用设置，请先输入本地设置密码。";
                TextBlockCurrentLabel.Text = "密码";
                TextBoxCurrentPassword.Watermark = "本地设置密码";
                ButtonPrimary.Content = "解锁";
                break;
            case SettingsPasswordDialogMode.Create:
                TextBlockTitle.Text = "设置本地设置密码";
                TextBlockDescription.Text =
                    "设置后，每次打开应用设置前都需要输入此密码。密码将使用 Argon2id 哈希，校验记录和事务锚点由系统安全存储保护。";
                PanelCurrentPassword.IsVisible = false;
                PanelNewPassword.IsVisible = true;
                PanelConfirmPassword.IsVisible = true;
                ButtonPrimary.Content = "设置密码";
                break;
            case SettingsPasswordDialogMode.Change:
                TextBlockTitle.Text = "修改本地设置密码";
                TextBlockDescription.Text = "请先输入当前密码，然后设置一个新密码。";
                TextBlockCurrentLabel.Text = "当前密码";
                TextBoxCurrentPassword.Watermark = "当前密码";
                PanelNewPassword.IsVisible = true;
                PanelConfirmPassword.IsVisible = true;
                ButtonPrimary.Content = "修改密码";
                break;
            case SettingsPasswordDialogMode.Remove:
                TextBlockTitle.Text = "移除本地设置密码";
                TextBlockDescription.Text = "移除后，应用设置窗口会立即关闭，下次打开设置时需要重新创建本地设置密码。请输入当前密码以确认。";
                TextBlockCurrentLabel.Text = "当前密码";
                TextBoxCurrentPassword.Watermark = "当前密码";
                ButtonPrimary.Content = "移除密码";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(_mode));
        }
    }

    private void SettingsPasswordDialog_OnOpened(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() => FocusPrimaryInput(false), DispatcherPriority.Input);
    }

    private void SettingsPasswordDialog_OnClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
    }

    private void TextBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_isBusy)
        {
            HideError();
        }
    }

    private async void TextBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await SubmitAsync();
    }

    private async void ButtonPrimary_OnClick(object? sender, RoutedEventArgs e)
    {
        await SubmitAsync();
    }

    private void ButtonCancel_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        DialogResult = false;
        Close();
    }

    private async Task SubmitAsync()
    {
        if (_isBusy || _isClosed)
        {
            return;
        }

        var currentPassword = TextBoxCurrentPassword.Text ?? string.Empty;
        var newPassword = TextBoxNewPassword.Text ?? string.Empty;
        var confirmPassword = TextBoxConfirmPassword.Text ?? string.Empty;

        switch (_mode)
        {
            case SettingsPasswordDialogMode.Verify:
                if (string.IsNullOrEmpty(currentPassword))
                {
                    ShowValidationError("请输入密码。", TextBoxCurrentPassword);
                    return;
                }
                break;
            case SettingsPasswordDialogMode.Create:
                if (string.IsNullOrEmpty(newPassword))
                {
                    ShowValidationError("新密码不能为空。", TextBoxNewPassword);
                    return;
                }

                if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
                {
                    ShowValidationError("两次输入的新密码不一致。", TextBoxConfirmPassword);
                    return;
                }
                break;
            case SettingsPasswordDialogMode.Change:
                if (string.IsNullOrEmpty(currentPassword))
                {
                    ShowValidationError("请输入当前密码。", TextBoxCurrentPassword);
                    return;
                }

                if (string.IsNullOrEmpty(newPassword))
                {
                    ShowValidationError("新密码不能为空。", TextBoxNewPassword);
                    return;
                }

                if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
                {
                    ShowValidationError("两次输入的新密码不一致。", TextBoxConfirmPassword);
                    return;
                }
                break;
            case SettingsPasswordDialogMode.Remove:
                if (string.IsNullOrEmpty(currentPassword))
                {
                    ShowValidationError("请输入当前密码。", TextBoxCurrentPassword);
                    return;
                }
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        _isBusy = true;
        SetControlsEnabled(false);
        HideError();
        try
        {
            switch (_mode)
            {
                case SettingsPasswordDialogMode.Verify:
                    await VerifyAsync(currentPassword);
                    break;
                case SettingsPasswordDialogMode.Create:
                    await HandleOperationAsync(
                        _settingsSecurityService.SetPasswordAsync(newPassword));
                    break;
                case SettingsPasswordDialogMode.Change:
                    await HandleOperationAsync(
                        _settingsSecurityService.ChangePasswordAsync(currentPassword, newPassword));
                    break;
                case SettingsPasswordDialogMode.Remove:
                    await HandleOperationAsync(
                        _settingsSecurityService.RemovePasswordAsync(currentPassword));
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "处理本地设置密码对话框操作时发生异常。");
            ShowError($"操作失败：{ex.Message}");
        }
        finally
        {
            _isBusy = false;
            if (!_isClosed && !_completed)
            {
                SetControlsEnabled(true);
                FocusPrimaryInput(true);
            }
        }
    }

    private async Task VerifyAsync(string password)
    {
        var result = await _settingsSecurityService.VerifyPasswordAsync(password);
        switch (result)
        {
            case SettingsSecurityVerificationResult.Verified:
                CompleteSuccess();
                break;
            case SettingsSecurityVerificationResult.IncorrectPassword:
                await DelayAfterFailureAsync("密码不正确。");
                break;
            case SettingsSecurityVerificationResult.NotConfigured:
                ShowError("尚未设置本地设置密码。");
                break;
            case SettingsSecurityVerificationResult.Unavailable:
                ShowError("无法访问系统安全存储，暂时无法验证密码。请确认系统凭据服务可用并已解锁后重试。");
                break;
            case SettingsSecurityVerificationResult.Corrupted:
                ShowError("本地设置密码的保护数据缺失、损坏或与锚点不一致，已拒绝访问设置。");
                break;
            case SettingsSecurityVerificationResult.Cancelled:
                ShowError("操作已取消。");
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private async Task HandleOperationAsync(Task<SettingsSecurityOperationResult> operation)
    {
        var result = await operation;
        if (result.IsSuccess)
        {
            CompleteSuccess();
            return;
        }

        var message = result.ErrorMessage ?? GetDefaultErrorMessage(result.Result);
        if (result.Result == SettingsSecurityChangeResult.IncorrectPassword)
        {
            await DelayAfterFailureAsync(message);
            return;
        }

        ShowError(message);
    }

    private static string GetDefaultErrorMessage(SettingsSecurityChangeResult result)
    {
        return result switch
        {
            SettingsSecurityChangeResult.IncorrectPassword => "当前密码不正确。",
            SettingsSecurityChangeResult.InvalidPassword => "新密码不能为空。",
            SettingsSecurityChangeResult.AlreadyConfigured => "已经设置了本地设置密码。",
            SettingsSecurityChangeResult.NotConfigured => "尚未设置本地设置密码。",
            SettingsSecurityChangeResult.Unavailable => "系统安全存储暂时不可用，请稍后重试。",
            SettingsSecurityChangeResult.Corrupted => "本地设置密码的保护数据异常，已拒绝操作。",
            SettingsSecurityChangeResult.RecoveryFailed => "设置安全的更改未能提交，事务日志已保留，将在下次验证时自动重试。",
            SettingsSecurityChangeResult.Cancelled => "操作已取消。",
            _ => "操作失败。"
        };
    }

    private void CompleteSuccess()
    {
        _completed = true;
        DialogResult = true;
        Close();
    }

    private async Task DelayAfterFailureAsync(string message)
    {
        ShowError(message);
        await Task.Delay(Random.Shared.Next(1000, 3000));
    }

    private void ShowValidationError(string message, TextBox focusTarget)
    {
        ShowError(message);
        focusTarget.Focus();
    }

    private void ShowError(string message)
    {
        TextBlockError.Text = message;
        TextBlockError.IsVisible = true;
    }

    private void HideError()
    {
        TextBlockError.IsVisible = false;
        TextBlockError.Text = string.Empty;
    }

    private void SetControlsEnabled(bool enabled)
    {
        TextBoxCurrentPassword.IsEnabled = enabled;
        TextBoxNewPassword.IsEnabled = enabled;
        TextBoxConfirmPassword.IsEnabled = enabled;
        ButtonPrimary.IsEnabled = enabled;
        ButtonCancel.IsEnabled = enabled;
    }

    private void FocusPrimaryInput(bool selectAll)
    {
        var target = _mode == SettingsPasswordDialogMode.Create
            ? TextBoxNewPassword
            : TextBoxCurrentPassword;
        target.Focus();
        if (selectAll && !string.IsNullOrEmpty(target.Text))
        {
            target.SelectAll();
        }
    }
}
