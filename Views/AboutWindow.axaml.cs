using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;

namespace conhost.Views;

public partial class AboutWindow : Window
{
    private const string GitHubUrl = "https://github.com/LargeHardTech";

    public AboutWindow()
    {
        InitializeComponent();
        OkButton.Click += (_, _) => Close();

        AuthorLink.PointerPressed += (_, e) =>
        {
            OpenBrowser(GitHubUrl);
            e.Handled = true;
        };
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // 无法打开浏览器则忽略
        }
    }
}
