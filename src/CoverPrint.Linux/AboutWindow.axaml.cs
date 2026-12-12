using Avalonia.Controls;
using Avalonia.Interactivity;
using CoverPrint.Core;

namespace CoverPrint.Linux;

public sealed partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        Title = Loc.Get("About");
        VersionText.Text = $"{Loc.Get("Version")} {AppInfo.Version}";
        DeveloperText.Text = $"{Loc.Get("Developer")}: {AppInfo.Developer}";
        DescriptionText.Text = Loc.Get("AboutDescription");
        LicenseText.Text = Loc.Get("AboutLicense");
        WebsiteLink.Content = AppInfo.Website;
        CloseButton.Content = Loc.Get("Close");
    }

    private async void OnWebsiteClick(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri(AppInfo.Website));

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
