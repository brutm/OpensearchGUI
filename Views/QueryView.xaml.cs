using System.Windows;
using System.Windows.Controls;
using OpenSearchGUI.ViewModels;

namespace OpenSearchGUI.Views;

public partial class QueryView : UserControl
{
    public QueryView()
    {
        InitializeComponent();
    }

    private void OnOpenFavorites(object sender, RoutedEventArgs e)
    {
        if (DataContext is QueryViewModel vm)
        {
            var dialog = new Dialogs.FavoriteQueriesDialog(vm.Favorites);
            if (dialog.ShowDialog() == true)
            {
                if (dialog.SelectedFavorite != null)
                {
                    vm.LoadFavoriteCommand.Execute(dialog.SelectedFavorite);
                }
                else if (dialog.FavoriteToDelete != null)
                {
                    vm.DeleteFavoriteCommand.Execute(dialog.FavoriteToDelete);
                    // Riapri il dialog dopo l'eliminazione per permettere altre operazioni
                    OnOpenFavorites(sender, e);
                }
                else if (dialog.SaveRequest.HasValue)
                {
                    vm.NewFavoriteName = dialog.SaveRequest.Value.Name;
                    vm.IsGlobalFavorite = dialog.SaveRequest.Value.IsGlobal;
                    vm.SaveFavoriteCommand.Execute(null);
                    OnOpenFavorites(sender, e);
                }
            }
        }
    }
}
