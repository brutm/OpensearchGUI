using System.Windows;

namespace OpenSearchGUI.Views.Dialogs;

public partial class CreateIndexDialog : Window
{
    public string IndexName { get; private set; } = string.Empty;
    public int Shards { get; private set; } = 1;
    public int Replicas { get; private set; } = 1;

    public CreateIndexDialog()
    {
        InitializeComponent();
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        TxtError.Visibility = Visibility.Collapsed;

        var name = TxtIndexName.Text.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(name))
        { ShowError("Il nome dell'indice è obbligatorio."); return; }

        if (name.StartsWith('-') || name.StartsWith('_') || name.StartsWith('+'))
        { ShowError("Il nome non può iniziare con -, _ o +."); return; }

        if (!int.TryParse(TxtShards.Text, out var shards) || shards < 1)
        { ShowError("Numero di shard non valido (min 1)."); return; }

        if (!int.TryParse(TxtReplicas.Text, out var replicas) || replicas < 0)
        { ShowError("Numero di repliche non valido (min 0)."); return; }

        IndexName = name;
        Shards = shards;
        Replicas = replicas;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        TxtError.Text = message;
        TxtError.Visibility = Visibility.Visible;
    }
}
