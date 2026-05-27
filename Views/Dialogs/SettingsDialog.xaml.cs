using System.Windows;
using OpenSearchGUI.Models;

namespace OpenSearchGUI.Views.Dialogs;

public partial class SettingsDialog : Window
{
    public AppSettings? Result { get; private set; }

    public SettingsDialog(AppSettings settings)
    {
        InitializeComponent();
        TxtToken.Password = settings.GitHubToken;

        foreach (System.Windows.Controls.ComboBoxItem item in CmbModel.Items)
        {
            if (item.Content.ToString() == settings.AiModel)
            {
                item.IsSelected = true;
                break;
            }
        }

        foreach (System.Windows.Controls.ComboBoxItem item in CmbLanguage.Items)
        {
            if (item.Tag?.ToString() == settings.Language)
            {
                item.IsSelected = true;
                break;
            }
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Result = new AppSettings
        {
            GitHubToken = TxtToken.Password,
            AiModel = (CmbModel.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "gpt-4o-mini",
            Language = (CmbLanguage.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "en"
        };
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
