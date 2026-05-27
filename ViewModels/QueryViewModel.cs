using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSearchGUI.Models;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.ViewModels;

public partial class QueryViewModel : BaseViewModel
{
    private readonly OpenSearchService _service;
    private readonly SettingsStorage _settingsStorage;
    private readonly ConnectionStorage _connectionStorage;

    [ObservableProperty] private string _indexName = string.Empty;
    [ObservableProperty] private string _queryJson = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
    [ObservableProperty] private string _resultJson = string.Empty;
    
    [ObservableProperty] private ObservableCollection<FavoriteQuery> _favorites = new();
    [ObservableProperty] private string _newFavoriteName = string.Empty;
    [ObservableProperty] private bool _isGlobalFavorite;

    public QueryViewModel(OpenSearchService service)
    {
        _service = service;
        _settingsStorage = new SettingsStorage();
        _connectionStorage = new ConnectionStorage();
    }

    public void LoadFavorites()
    {
        Favorites.Clear();
        
        // Carica globali
        var settings = _settingsStorage.Load();
        foreach (var q in settings.GlobalFavoriteQueries)
            Favorites.Add(q);

        // Carica per connessione/indice attuale
        if (_service.CurrentConnection != null)
        {
            var favs = _service.CurrentConnection.FavoriteQueries;
            foreach (var q in favs)
            {
                if (string.IsNullOrEmpty(q.IndexName) || q.IndexName == IndexName)
                {
                    if (!Favorites.Any(f => f.Id == q.Id))
                        Favorites.Add(q);
                }
            }
        }
    }

    [RelayCommand]
    private async Task ExecuteQueryAsync()
    {
        if (string.IsNullOrWhiteSpace(IndexName))
        {
            SetStatus(GetStr("StrSelectIndexFirst"), true);
            return;
        }
        IsBusy = true;
        ResultJson = string.Empty;
        try
        {
            ResultJson = await _service.ExecuteRawQueryAsync(IndexName, QueryJson);
            SetStatus(GetStr("StrQueryExecuted"));
        }
        catch (Exception ex)
        {
            ResultJson = ex.Message;
            SetStatus(ex.Message, true);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void FormatQuery()
    {
        try
        {
            var jObj = Newtonsoft.Json.Linq.JToken.Parse(QueryJson);
            QueryJson = jObj.ToString(Newtonsoft.Json.Formatting.Indented);
        }
        catch { /* lascia invariato */ }
    }

    [RelayCommand]
    private void ClearQuery()
    {
        QueryJson = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
        ResultJson = string.Empty;
    }

    [RelayCommand]
    private void SaveFavorite()
    {
        if (string.IsNullOrWhiteSpace(NewFavoriteName))
        {
            SetStatus(GetStr("StrEnterFavoriteName"), true);
            return;
        }

        var fav = new FavoriteQuery
        {
            Name = NewFavoriteName,
            QueryJson = QueryJson,
            IsGlobal = IsGlobalFavorite,
            IndexName = IsGlobalFavorite ? string.Empty : IndexName
        };

        if (IsGlobalFavorite)
        {
            var settings = _settingsStorage.Load();
            settings.GlobalFavoriteQueries.Add(fav);
            _settingsStorage.Save(settings);
        }
        else if (_service.CurrentConnection != null)
        {
            var connections = _connectionStorage.Load();
            var current = connections.FirstOrDefault(c => c.Id == _service.CurrentConnection.Id);
            if (current != null)
            {
                current.FavoriteQueries.Add(fav);
                _connectionStorage.Save(connections);
                // Aggiorna l'istanza corrente nel servizio
                _service.CurrentConnection.FavoriteQueries.Add(fav);
            }
        }

        NewFavoriteName = string.Empty;
        LoadFavorites();
        SetStatus(GetStr("StrFavoriteSaved"));
    }

    [RelayCommand]
    private void LoadFavorite(FavoriteQuery? fav)
    {
        if (fav == null) return;
        QueryJson = fav.QueryJson;
        SetStatus(string.Format(GetStr("StrFavoriteLoaded"), fav.Name));
    }

    [RelayCommand]
    private void OpenFavorites()
    {
        // Gestito nel code-behind
    }

    [RelayCommand]
    private void DeleteFavorite(FavoriteQuery? fav)
    {
        if (fav == null) return;

        if (fav.IsGlobal)
        {
            var settings = _settingsStorage.Load();
            var toRemove = settings.GlobalFavoriteQueries.FirstOrDefault(q => q.Id == fav.Id);
            if (toRemove != null)
            {
                settings.GlobalFavoriteQueries.Remove(toRemove);
                _settingsStorage.Save(settings);
            }
        }
        else if (_service.CurrentConnection != null)
        {
            var connections = _connectionStorage.Load();
            var current = connections.FirstOrDefault(c => c.Id == _service.CurrentConnection.Id);
            if (current != null)
            {
                var toRemove = current.FavoriteQueries.FirstOrDefault(q => q.Id == fav.Id);
                if (toRemove != null)
                {
                    current.FavoriteQueries.Remove(toRemove);
                    _connectionStorage.Save(connections);
                    // Rimuove anche dall'istanza corrente
                    var currentToRemove = _service.CurrentConnection.FavoriteQueries.FirstOrDefault(q => q.Id == fav.Id);
                    if (currentToRemove != null) _service.CurrentConnection.FavoriteQueries.Remove(currentToRemove);
                }
            }
        }

        LoadFavorites();
        SetStatus(GetStr("StrFavoriteRemoved"));
    }

    private string GetStr(string key) => System.Windows.Application.Current.FindResource(key) as string ?? key;
}
