using System;
using Avalonia;
using Avalonia.Controls;

namespace DietNet.Views;

public partial class MainWindow : Window
{
    // Preferred size on a large display; clamped to the screen work area at startup.
    private const double PreferredWidth = 1240;
    private const double PreferredHeight = 820;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        // Keep the root layout constrained to the client area so content can never
        // overflow the window horizontally (defensive against unconstrained measure).
        ClientSizeProperty.Changed.AddClassHandler<MainWindow>((w, _) => w.ConstrainRoot());
    }

    private void ConstrainRoot()
    {
        if (RootLayout is not null)
        {
            RootLayout.MaxWidth = ClientSize.Width;
            RootLayout.MaxHeight = ClientSize.Height;
        }
    }

    /// <summary>
    /// Size the window to fit the current monitor's work area regardless of DPI
    /// scaling, then centre it. This prevents the window (and its caption buttons)
    /// from overflowing smaller or high-DPI screens.
    /// </summary>
    private void OnOpened(object? sender, EventArgs e)
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
            return;

        var scaling = screen.Scaling <= 0 ? 1.0 : screen.Scaling;

        // WorkingArea is in physical pixels; convert to logical (DIP) units.
        var workAreaWidthDip = screen.WorkingArea.Width / scaling;
        var workAreaHeightDip = screen.WorkingArea.Height / scaling;

        // Leave a small margin so the window never touches the screen edges.
        var width = Math.Min(PreferredWidth, workAreaWidthDip - 24);
        var height = Math.Min(PreferredHeight, workAreaHeightDip - 24);

        Width = Math.Max(MinWidth, width);
        Height = Math.Max(MinHeight, height);

        // Re-centre on the work area after resizing.
        var xDip = screen.WorkingArea.X / scaling + (workAreaWidthDip - Width) / 2;
        var yDip = screen.WorkingArea.Y / scaling + (workAreaHeightDip - Height) / 2;
        Position = new PixelPoint(
            (int)Math.Round(xDip * scaling),
            (int)Math.Round(Math.Max(0, yDip) * scaling));

        ConstrainRoot();
    }
}
