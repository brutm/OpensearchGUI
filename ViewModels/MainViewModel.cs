using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSearchGUI.Models;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.ViewModels;

public partial class MainViewModel : BaseViewModel
{
    private readonly OpenSearchService _searchService;
    private readonly ConnectionStorage _storage;
    private readonly SettingsStorage _settingsStorage;

    [ObservableProperty] private ObservableCollection<ConnectionInfo> _connections = new();
    [ObservableProperty] private ConnectionInfo? _selectedConnection;
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private ClusterHealth? _clusterHealth;
    [ObservableProperty] private ObservableCollection<IndexInfo> _indices = new();
    [ObservableProperty] private IndexInfo? _selectedIndex;
    [ObservableProperty] private BaseViewModel? _currentDetailViewModel;
    [ObservableProperty] private string _activeView = "welcome";
    [ObservableProperty] private string _indexFilterText = string.Empty;

    public IndexViewModel IndexViewModel { get; }
    public QueryViewModel QueryViewModel { get; }
    public ClusterViewModel ClusterViewModel { get; }

    public MainViewModel()
    {
        _searchService = new OpenSearchService();
        _storage = new ConnectionStorage();
        _settingsStorage = new SettingsStorage();
        IndexViewModel = new IndexViewModel(_searchService);
        QueryViewModel = new QueryViewModel(_searchService);
        ClusterViewModel = new ClusterViewModel(_searchService);

        var saved = _storage.Load();
        foreach (var c in saved)
            Connections.Add(c);
    }

    public System.Collections.Generic.IEnumerable<IndexInfo> FavoriteIndices
    {
        get
        {
            var query = Indices.Where(i => i.IsFavorite);
            if (!string.IsNullOrWhiteSpace(IndexFilterText))
                query = query.Where(i => i.Name.Contains(IndexFilterText, StringComparison.OrdinalIgnoreCase));
            return query.OrderBy(i => i.Name);
        }
    }

    public System.Collections.Generic.IEnumerable<IndexInfo> NormalIndices
    {
        get
        {
            var query = Indices.Where(i => !i.IsFavorite);
            if (!string.IsNullOrWhiteSpace(IndexFilterText))
                query = query.Where(i => i.Name.Contains(IndexFilterText, StringComparison.OrdinalIgnoreCase));
            return query.OrderBy(i => i.Name);
        }
    }

    [RelayCommand]
    private void ToggleFavorite(IndexInfo? index)
    {
        if (index == null || SelectedConnection == null) return;
        index.IsFavorite = !index.IsFavorite;

        if (index.IsFavorite)
        {
            if (!SelectedConnection.FavoriteIndices.Contains(index.Name))
                SelectedConnection.FavoriteIndices.Add(index.Name);
        }
        else
        {
            SelectedConnection.FavoriteIndices.Remove(index.Name);
        }

        _storage.Save(Connections);
        OnPropertyChanged(nameof(FavoriteIndices));
        OnPropertyChanged(nameof(NormalIndices));
    }

    partial void OnIndexFilterTextChanged(string value)
    {
        OnPropertyChanged(nameof(FavoriteIndices));
        OnPropertyChanged(nameof(NormalIndices));
    }

    private string _previousView = "cluster";

    [RelayCommand]
    private void GoBack()
    {
        ActiveView = _previousView;
    }

    [RelayCommand]
    private void OpenSettings()
    {
        var settings = _settingsStorage.Load();
        var dialog = new Views.Dialogs.SettingsDialog(settings);
        if (dialog.ShowDialog() == true && dialog.Result != null)
        {
            _settingsStorage.Save(dialog.Result);
            SetStatus("Impostazioni salvate");
        }
    }

    [RelayCommand]
    private void AddConnection()
    {
        var dialog = new Views.Dialogs.ConnectionDialog();
        if (dialog.ShowDialog() == true && dialog.Result != null)
        {
            Connections.Add(dialog.Result);
            _storage.Save(Connections);
        }
    }

    [RelayCommand]
    private void EditConnection(ConnectionInfo? info)
    {
        if (info == null) return;
        var dialog = new Views.Dialogs.ConnectionDialog(info);
        if (dialog.ShowDialog() == true && dialog.Result != null)
        {
            var idx = Connections.IndexOf(info);
            if (idx >= 0) Connections[idx] = dialog.Result;
            _storage.Save(Connections);
        }
    }

    [RelayCommand]
    private void RemoveConnection(ConnectionInfo? info)
    {
        if (info == null) return;
        if (MessageBox.Show($"Rimuovere la connessione '{info.Name}'?", "Conferma",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            if (_searchService.CurrentConnection?.Id == info.Id)
                DisconnectCommand.Execute(null);
            Connections.Remove(info);
            _storage.Save(Connections);
        }
    }

    [RelayCommand]
    private async Task ConnectAsync(ConnectionInfo? info)
    {
        if (info == null) return;
        IsBusy = true;
        SetStatus("Connessione in corso...");
        var (success, message) = await _searchService.ConnectAsync(info);
        IsBusy = false;
        if (success)
        {
            IsConnected = true;
            SetStatus($"Connesso a {info.Name}");
            SelectedConnection = info;
            await RefreshIndicesAsync();
            await LoadClusterHealthAsync();
            ShowClusterView();
        }
        else
        {
            IsConnected = false;
            SetStatus($"Errore: {message}", true);
        }
    }

    [RelayCommand]
    private void Disconnect()
    {
        _searchService.Disconnect();
        IsConnected = false;
        SelectedConnection = null;
        Indices.Clear();
        ClusterHealth = null;
        ActiveView = "welcome";
        SetStatus("Disconnesso");
    }

    [RelayCommand]
    private async Task RefreshIndicesAsync()
    {
        if (!_searchService.IsConnected || SelectedConnection == null) return;
        IsBusy = true;
        try
        {
            var list = await _searchService.GetIndicesAsync();
            foreach (var i in list)
            {
                if (SelectedConnection.FavoriteIndices.Contains(i.Name))
                    i.IsFavorite = true;
            }
            Indices.Clear();
            foreach (var i in list) Indices.Add(i);
            OnPropertyChanged(nameof(FavoriteIndices));
            OnPropertyChanged(nameof(NormalIndices));
            SetStatus($"{list.Count} indici trovati");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
        finally { IsBusy = false; }
    }

    private async Task LoadClusterHealthAsync()
    {
        try { ClusterHealth = await _searchService.GetClusterHealthAsync(); }
        catch { /* non bloccante */ }
    }

    [RelayCommand]
    private async Task OpenIndexAsync(IndexInfo? index)
    {
        if (index == null) return;
        SelectedIndex = index;
        ActiveView = "index";
        await IndexViewModel.LoadAsync(index.Name, index.DocsCount, index.StoreSizeDisplay);
    }

    [RelayCommand]
    private void ShowClusterView()
    {
        _previousView = ActiveView;
        ActiveView = "cluster";
        _ = ClusterViewModel.LoadAsync();
    }

    [RelayCommand]
    private void ShowQueryView()
    {
        _previousView = ActiveView;
        ActiveView = "query";
        QueryViewModel.IndexName = SelectedIndex?.Name ?? string.Empty;
    }

    [RelayCommand]
    private async Task CreateIndexAsync()
    {
        var dialog = new Views.Dialogs.CreateIndexDialog();
        if (dialog.ShowDialog() == true)
        {
            IsBusy = true;
            try
            {
                await _searchService.CreateIndexAsync(dialog.IndexName, dialog.Shards, dialog.Replicas);
                await RefreshIndicesAsync();
                SetStatus($"Indice '{dialog.IndexName}' creato con successo");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, true);
            }
            finally { IsBusy = false; }
        }
    }

    [RelayCommand]
    private async Task DeleteIndexAsync(IndexInfo? index)
    {
        if (index == null) return;
        if (MessageBox.Show($"Eliminare definitivamente l'indice '{index.Name}'?\nQuesta operazione non può essere annullata.",
            "Conferma eliminazione", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        IsBusy = true;
        try
        {
            await _searchService.DeleteIndexAsync(index.Name);
            await RefreshIndicesAsync();
            if (SelectedIndex?.Name == index.Name) { SelectedIndex = null; ActiveView = "cluster"; }
            SetStatus($"Indice '{index.Name}' eliminato");
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }
}
