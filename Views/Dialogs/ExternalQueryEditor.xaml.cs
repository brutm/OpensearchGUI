using System.Windows;

namespace OpenSearchGUI.Views.Dialogs;

public partial class ExternalQueryEditor : Window
{
    public string QueryText { get; set; } = string.Empty;

    public ExternalQueryEditor(string initialQuery)
    {
        InitializeComponent();
        TxtQuery.Text = initialQuery;
        TxtQuery.Focus();
        if (TxtQuery.Text.Length > 0)
        {
            TxtQuery.CaretIndex = TxtQuery.Text.Length;
        }
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        QueryText = TxtQuery.Text;
        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
