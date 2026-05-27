using System.Collections.ObjectModel;
using System.Windows;
using OpenSearchGUI.Models;

namespace OpenSearchGUI.Views.Dialogs;

public partial class FavoriteQueriesDialog : Window
{
    public FavoriteQuery? SelectedFavorite { get; private set; }
    public FavoriteQuery? FavoriteToDelete { get; private set; }
    public (string Name, bool IsGlobal)? SaveRequest { get; private set; }

    public FavoriteQueriesDialog(ObservableCollection<FavoriteQuery> favorites)
    {
        InitializeComponent();
        DataContext = new { Favorites = favorites };
    }

    private void OnLoad(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FavoriteQuery fav)
        {
            SelectedFavorite = fav;
            DialogResult = true;
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FavoriteQuery fav)
        {
            if (MessageBox.Show($"Eliminare il preferito '{fav.Name}'?", "Conferma", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                FavoriteToDelete = fav;
                DialogResult = true; // Chiudiamo per far gestire la cancellazione al VM
            }
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtNewName.Text))
        {
            MessageBox.Show("Inserisci un nome per il preferito.", "Avviso", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SaveRequest = (TxtNewName.Text, ChkIsGlobal.IsChecked ?? false);
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
