using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Services;

namespace ClassIsland.Views;

public partial class RandomNumberWindow : Window
{
    // Static, so history survives closing and reopening the window.
    private static StudentNumberPicker? _picker;

    public RandomNumberWindow()
    {
        InitializeComponent();
        if (_picker == null) return;
        FirstBox.Value = _picker.First;
        LastBox.Value = _picker.Last;
        ShowRemaining();
    }

    private void Pick_OnClick(object? sender, RoutedEventArgs e)
    {
        var first = (int)(FirstBox.Value ?? 0);
        var last = (int)(LastBox.Value ?? 0);
        if (first < 1 || last < first)
        {
            StatusText.Text = "请检查学号范围。";
            return;
        }

        // A changed range starts a new round.
        if (_picker == null || _picker.First != first || _picker.Last != last)
        {
            _picker = new StudentNumberPicker(first, last);
        }

        if (_picker.Count == 0) return;
        ResultText.Text = _picker.Next().ToString();
        ShowRemaining();
    }

    private void Reset_OnClick(object? sender, RoutedEventArgs e)
    {
        _picker = null;
        ResultText.Text = "?";
        StatusText.Text = "";
        PickButton.IsEnabled = true;
    }

    private void ShowRemaining()
    {
        var count = _picker!.Count;
        StatusText.Text = count == 0 ? "已全部抽完，请点击“重置”。" : $"剩余 {count} 人";
        PickButton.IsEnabled = count > 0;
    }
}
