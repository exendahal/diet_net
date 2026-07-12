using Avalonia.Controls;
using Avalonia.Interactivity;
using DietNet.Services;

namespace DietNet.Views;

public partial class ConfirmDialog : Window
{
    // Parameterless ctor for the XAML designer/loader.
    public ConfirmDialog()
    {
        InitializeComponent();
    }

    public ConfirmDialog(ConfirmRequest request) : this()
    {
        Title = request.Title;
        DataContext = request;
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
