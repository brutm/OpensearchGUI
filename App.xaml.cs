using System;
using System.Linq;
using System.Windows;
using OpenSearchGUI.Services;

namespace OpenSearchGUI;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        
        var settings = new SettingsStorage().Load();
        SetLanguage(settings.Language);
    }

    public static void SetLanguage(string langCode)
    {
        var app = (App)Application.Current;
        var existing = app.Resources.MergedDictionaries
            .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("Strings."));

        if (existing != null)
            app.Resources.MergedDictionaries.Remove(existing);

        var newDict = new ResourceDictionary();
        newDict.Source = new Uri($"Resources/Strings.{langCode}.xaml", UriKind.Relative);
        app.Resources.MergedDictionaries.Add(newDict);
    }
}
