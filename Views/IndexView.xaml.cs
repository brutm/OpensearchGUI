using System.Windows;
using System.Windows.Controls;
using OpenSearchGUI.Models;
using OpenSearchGUI.ViewModels;

namespace OpenSearchGUI.Views;

public partial class IndexView : UserControl
{
    private bool _suppressTabChange;

    public IndexView()
    {
        InitializeComponent();
        DataContextChanged += (s, e) =>
        {
            if (e.OldValue is IndexViewModel oldVm)
                oldVm.RequestTabNavigation -= OnRequestTabNavigation;
            if (e.NewValue is IndexViewModel vm)
            {
                vm.OnOpenExternalEditorRequested += Vm_OnOpenExternalEditorRequested;
                vm.RequestTabNavigation += OnRequestTabNavigation;
                vm.RequestBackupFile += Vm_OnRequestBackupFile;
                SyncTabFromViewModel(vm);
            }
        };
    }

    private void Vm_OnRequestBackupFile(object? sender, bool isSave)
    {
        if (DataContext is IndexViewModel vm)
        {
            if (isSave)
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = $"{vm.IndexName}_backup.json",
                    DefaultExt = ".json",
                    Filter = Application.Current.FindResource("StrBackupFilter") as string ?? "JSON Files (*.json)|*.json"
                };
                if (dialog.ShowDialog() == true)
                    vm.SelectedBackupPath = dialog.FileName;
            }
            else
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    DefaultExt = ".json",
                    Filter = Application.Current.FindResource("StrBackupFilter") as string ?? "JSON Files (*.json)|*.json"
                };
                if (dialog.ShowDialog() == true)
                    vm.SelectedBackupPath = dialog.FileName;
            }
        }
    }

    private void SyncTabFromViewModel(IndexViewModel vm)
    {
        _suppressTabChange = true;
        foreach (TabItem item in MainTabControl.Items)
        {
            if (item.Header?.ToString() == vm.ActiveTab)
            {
                MainTabControl.SelectedItem = item;
                break;
            }
        }
        _suppressTabChange = false;
    }

    private void OnRequestTabNavigation(object? sender, string targetTab)
    {
        _suppressTabChange = true;
        foreach (TabItem item in MainTabControl.Items)
        {
            if (item.Header?.ToString() == targetTab)
            {
                MainTabControl.SelectedItem = item;
                break;
            }
        }
        _suppressTabChange = false;
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressTabChange) return;
        if (DataContext is not IndexViewModel vm) return;
        if (MainTabControl.SelectedItem is not TabItem selected) return;

        string targetTab = selected.Header?.ToString() ?? string.Empty;
        if (targetTab == vm.ActiveTab) return;

        // Chiediamo al VM se il cambio è permesso; se no, torniamo al tab corrente
        if (!vm.TryNavigateToTab(targetTab))
        {
            // Annulla visivamente: ritorna al tab attuale
            _suppressTabChange = true;
            foreach (TabItem item in MainTabControl.Items)
            {
                if (item.Header?.ToString() == vm.ActiveTab)
                {
                    MainTabControl.SelectedItem = item;
                    break;
                }
            }
            _suppressTabChange = false;
        }
    }

    private void Vm_OnOpenExternalEditorRequested(object? sender, System.EventArgs e)
    {
        if (DataContext is IndexViewModel vm)
        {
            var editor = new Dialogs.ExternalQueryEditor(vm.AdvancedSearchText);
            editor.Owner = System.Windows.Window.GetWindow(this);
            if (editor.ShowDialog() == true)
            {
                vm.AdvancedSearchText = editor.QueryText;
                if (vm.UseAdvancedQuery)
                {
                    vm.SearchText = editor.QueryText;
                }
            }
        }
    }

    private void OnDocumentSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is IndexViewModel vm && sender is ListBox lb
            && lb.SelectedItem is DocumentResult doc)
        {
            vm.SelectDocumentCommand.Execute(doc);
        }
    }

    private void OnOpenFavorites(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is IndexViewModel vm)
        {
            var dialog = new Dialogs.FavoriteQueriesDialog(vm.Favorites);
            dialog.Owner = System.Windows.Window.GetWindow(this);
            if (dialog.ShowDialog() == true)
            {
                if (dialog.SelectedFavorite != null)
                {
                    vm.LoadFavoriteCommand.Execute(dialog.SelectedFavorite);
                }
                else if (dialog.FavoriteToDelete != null)
                {
                    vm.DeleteFavoriteCommand.Execute(dialog.FavoriteToDelete);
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
