using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Formatting;

namespace ZerkiWatch;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = "ZerkiWatch " + AppInfo.Version;
        AppWindow.Resize(new SizeInt32(900, 640));
        InfoText.Text = "ZerkiWatch " + AppInfo.Version + " - version C# (WinUI 3)\n"
            + RuntimeInformation.FrameworkDescription + "\n"
            + "Exemple de format : " + Units.FormatAppRate(0.00085);
    }
}
