using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using OpenSearchGUI.Models;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.ViewModels;

public partial class IndexViewModel : BaseViewModel
{
    private readonly OpenSearchService _service;
    private readonly AiService _aiService;
    private string _previousTab = "Documenti";
    private List<string> _pendingRemovedMappingFields = new();

    /// <summary>Raised when the VM wants to programmatically navigate the TabControl.</summary>
    public event EventHandler<string>? RequestTabNavigation;
    public event EventHandler? OnOpenExternalEditorRequested;

    [ObservableProperty] private string _indexName = string.Empty;
    [ObservableProperty] private ObservableCollection<DocumentResult> _documents = new();
    [ObservableProperty] private DocumentResult? _selectedDocument;
    [ObservableProperty] private string _selectedDocumentJson = string.Empty;
    [ObservableProperty] private long _totalDocs;
    [ObservableProperty] private bool _isBackupRestoreRunning;
    [ObservableProperty] private long _backupRestoreCount;
    public event EventHandler<bool>? RequestBackupFile; // true = save, false = open
    public string? SelectedBackupPath { get; set; }
    [ObservableProperty] private int _currentPage;

    partial void OnCurrentPageChanged(int value)
    {
        if (value < 0) CurrentPage = 0;
        else if (TotalPages > 0 && value >= TotalPages) CurrentPage = TotalPages - 1;
    }

    [ObservableProperty] private int _pageSize = 20;
    [ObservableProperty] private string _simpleSearchText = string.Empty;
    [ObservableProperty] private string _advancedSearchText = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _mappingJson = string.Empty;
    [ObservableProperty] private string _settingsJson = string.Empty;

    private string _activeTab = "Documenti";
    public string ActiveTab
    {
        get => _activeTab;
        private set
        {
            if (SetProperty(ref _activeTab, value))
            {
                _previousTab = value;
                if (value == "Mapping") _ = LoadMappingAsync();
                else if (value == "Impostazioni") _ = LoadSettingsAsync();
                else if (value == "Documenti") _ = RefreshDocumentsAsync();
                RequestTabNavigation?.Invoke(this, value);
            }
        }
    }

    /// <summary>
    /// Called by the view when the user tries to change tab.
    /// Returns true if the switch is allowed immediately, false if a confirmation
    /// popup was shown (the view must revert the tab selection).
    /// </summary>
    public bool TryNavigateToTab(string targetTab)
    {
        if (_activeTab == targetTab) return true;

        if (_activeTab == "Mapping" && IsMappingEditing)
        {
            ConfirmMessage = "Hai modifiche non salvate nel Mapping. Cambiando scheda le modifiche verranno perse. Vuoi procedere?";
            PendingConfirmAction = async () =>
            {
                IsMappingEditing = false;
                ActiveTab = targetTab;
            };
            PendingCancelAction = null; // nessuna azione: la view è già stata ripristinata
            IsConfirmVisible = true;
            return false; // la view deve annullare il cambio visivo
        }

        ActiveTab = targetTab;
        return true;
    }

    [ObservableProperty] private bool _isListMaximized;
    [ObservableProperty] private bool _isDetailMaximized;
    [ObservableProperty] private bool _showAiAssistant;
    [ObservableProperty] private long _indexTotalDocs;
    [ObservableProperty] private string _storeSize = string.Empty;
    [ObservableProperty] private bool _useAdvancedQuery;
    [ObservableProperty] private string _aiPrompt = string.Empty;
    [ObservableProperty] private string _aiError = string.Empty;

    partial void OnAiPromptChanged(string value) => AiError = string.Empty;

    public string QueryModeLabel => UseAdvancedQuery ? "Query" : "TXT";

    [RelayCommand]
    private void ToggleQueryMode()
    {
        // Prima di cambiare modalità, salviamo lo stato attuale del SearchText nel rispettivo buffer
        if (UseAdvancedQuery)
            AdvancedSearchText = SearchText;
        else
            SimpleSearchText = SearchText;

        UseAdvancedQuery = !UseAdvancedQuery;
        AiError = string.Empty;

        // Recuperiamo il valore dal buffer della nuova modalità
        SearchText = UseAdvancedQuery ? AdvancedSearchText : SimpleSearchText;

        OnPropertyChanged(nameof(QueryModeLabel));
    }

    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private bool _isAdding;
    [ObservableProperty] private string _newDocumentId = string.Empty;
    [ObservableProperty] private string _editJson = string.Empty;
    [ObservableProperty] private bool _isMappingEditing;
    [ObservableProperty] private string _editMappingJson = string.Empty;

    [ObservableProperty] private bool _showMappingAiAssistant;
    [ObservableProperty] private string _mappingAiPrompt = string.Empty;
    [ObservableProperty] private string _mappingAiError = string.Empty;
    [ObservableProperty] private string _proposedMappingJson = string.Empty;
    [ObservableProperty] private bool _isMappingAiResultVisible;

    partial void OnMappingAiPromptChanged(string value) => MappingAiError = string.Empty;

    // Reindex Progress state
    [ObservableProperty] private bool _isReindexing;
    [ObservableProperty] private bool _isStepBackupDone;
    [ObservableProperty] private bool _isStepDeleteDone;
    [ObservableProperty] private bool _isStepCreateDone;
    [ObservableProperty] private bool _isStepRestoreDone;
    [ObservableProperty] private bool _isStepCleanupDone;
    [ObservableProperty] private string _reindexProgressTitle = "Esecuzione Reindex...";

    [ObservableProperty] private ObservableCollection<FavoriteQuery> _favorites = new();
    [ObservableProperty] private string _newFavoriteName = string.Empty;
    [ObservableProperty] private bool _isGlobalFavorite;

    private readonly SettingsStorage _settingsStorage;
    private readonly ConnectionStorage _connectionStorage;

    public int TotalPages => (int)Math.Ceiling((double)TotalDocs / PageSize);
    public bool CanPrevPage => CurrentPage > 0;
    public bool CanNextPage => (CurrentPage + 1) * PageSize < TotalDocs;

    public IndexViewModel(OpenSearchService service)
    {
        _service = service;
        _aiService = new AiService();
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
            QueryJson = SearchText,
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
        
        SearchText = fav.QueryJson;
        if (UseAdvancedQuery)
            AdvancedSearchText = fav.QueryJson;
        else
            SimpleSearchText = fav.QueryJson;

        SetStatus(string.Format(GetStr("StrFavoriteLoaded"), fav.Name));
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
                    var currentToRemove = _service.CurrentConnection.FavoriteQueries.FirstOrDefault(q => q.Id == fav.Id);
                    if (currentToRemove != null) _service.CurrentConnection.FavoriteQueries.Remove(currentToRemove);
                }
            }
        }

        LoadFavorites();
        SetStatus(GetStr("StrFavoriteRemoved"));
    }

    [RelayCommand]
    private void OpenFavorites()
    {
        // Il comando verrà gestito nel code-behind della View
    }

    public async Task LoadAsync(string indexName, long initialCount, string storeSize)
    {
        IndexName = indexName;
        IndexTotalDocs = initialCount;
        StoreSize = storeSize;
        TotalDocs = 0; // Partiamo da 0 finché non carichiamo i documenti reali
        CurrentPage = 0;

        UseAdvancedQuery = false;
        SimpleSearchText = string.Empty;
        AdvancedSearchText = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
        SearchText = string.Empty;

        ActiveTab = "Documenti";
        SelectedDocument = null;
        SelectedDocumentJson = string.Empty;
        ShowAiAssistant = false;
        IsListMaximized = false;
        IsDetailMaximized = false;

        LoadFavorites();

        IsBusy = true;
        try
        {
            // Avviamo tutte le richieste in parallelo per ottimizzare le prestazioni
            var mappingTask = _service.GetMappingAsync(IndexName);
            var settingsTask = _service.GetIndexSettingsAsync(IndexName);
            var searchTask = _service.SearchAsync(IndexName, BuildQuery(), 0, PageSize);
            var countTask = _service.GetTotalDocsCountAsync(IndexName);

            await Task.WhenAll(mappingTask, settingsTask, searchTask, countTask);

            MappingJson = await mappingTask;
            SettingsJson = await settingsTask;
            IndexTotalDocs = await countTask;

            var result = await searchTask;
            UpdateDocumentsFromSearchResult(result);
        }
        catch (Exception ex)
        {
            // Errori nel caricamento dei dati non sono bloccanti per la navigazione
            // ma li segnaliamo se gravi.
            SetStatus(ex.Message, true);
        }
        finally { IsBusy = false; }
    }

    private void UpdateDocumentsFromSearchResult(SearchResult result)
    {
        TotalDocs = result.Total;
        Documents.Clear();
        foreach (var d in result.Documents) Documents.Add(d);
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(CanPrevPage));
        OnPropertyChanged(nameof(CanNextPage));
        SetStatus($"{TotalDocs:N0} documenti totali — pagina {CurrentPage + 1}/{Math.Max(1, TotalPages)}");
    }

    [RelayCommand]
    private void ToggleListMaximize()
    {
        IsListMaximized = !IsListMaximized;
        if (IsListMaximized) IsDetailMaximized = false;
    }

    [RelayCommand]
    private void ToggleDetailMaximize()
    {
        IsDetailMaximized = !IsDetailMaximized;
        if (IsDetailMaximized) IsListMaximized = false;
    }

    [RelayCommand]
    private void ToggleAiAssistant()
    {
        ShowAiAssistant = !ShowAiAssistant;

        if (ShowAiAssistant)
        {
            // Se apro l'assistente IA e sono ancora in modalità testo (TXT), 
            // passo automaticamente alla modalità Query (JSON)
            if (!UseAdvancedQuery)
            {
                ToggleQueryMode();
            }
        }
        else
        {
            AiError = string.Empty;
        }
    }

    [RelayCommand]
    private async Task RefreshDocumentsAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _service.SearchAsync(IndexName, BuildQuery(), CurrentPage * PageSize, PageSize);

            // Aggiorno anche il totale reale dell'indice per la barra di stato
            IndexTotalDocs = await _service.GetTotalDocsCountAsync(IndexName);

            UpdateDocumentsFromSearchResult(result);
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task PrevPageAsync()
    {
        if (!CanPrevPage) return;
        CurrentPage--;
        await RefreshDocumentsAsync();
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanNextPage) return;
        CurrentPage++;
        await RefreshDocumentsAsync();
    }

    [RelayCommand]
    private void SelectDocument(DocumentResult? doc)
    {
        SelectedDocument = doc;
    }

    partial void OnSelectedDocumentChanged(DocumentResult? value)
    {
        SelectedDocumentJson = value?.Source ?? string.Empty;
        IsEditing = false;
        if (value != null)
            IsListMaximized = false;
    }

    [RelayCommand]
    private void StartEdit()
    {
        if (SelectedDocument == null) return;
        EditJson = SelectedDocumentJson;
        IsEditing = true;
        IsAdding = false;
    }

    [RelayCommand]
    private void AddDocument()
    {
        SelectedDocument = null;
        EditJson = "{\n  \n}";
        NewDocumentId = string.Empty;
        IsEditing = true;
        IsAdding = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditing = false;
        IsAdding = false;
    }

    [RelayCommand]
    private async Task SaveDocumentAsync()
    {
        IsBusy = true;
        try
        {
            if (IsAdding)
            {
                await _service.IndexDocumentAsync(IndexName, EditJson, string.IsNullOrWhiteSpace(NewDocumentId) ? null : NewDocumentId);
                SetStatus(GetStr("StrDocCreated"));
            }
            else if (SelectedDocument != null)
            {
                await _service.UpdateDocumentAsync(IndexName, SelectedDocument.Id, EditJson);
                SelectedDocumentJson = EditJson;
                SelectedDocument.Source = EditJson;
                SetStatus(GetStr("StrDocUpdated"));
            }

            IsEditing = false;
            IsAdding = false;
            await RefreshDocumentsAsync();
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void DeleteDocument()
    {
        if (SelectedDocument == null) return;

        ConfirmMessage = string.Format(GetStr("StrConfirmDeleteDoc"), SelectedDocument.Id);
        PendingConfirmAction = async () => 
        {
            IsBusy = true;
            try
            {
                await _service.DeleteDocumentAsync(IndexName, SelectedDocument.Id);
                SetStatus(GetStr("StrDocDeleted"));
                SelectedDocument = null;
                await RefreshDocumentsAsync();
            }
            catch (Exception ex) { SetStatus(ex.Message, true); }
            finally { IsBusy = false; }
        };
        IsConfirmVisible = true;
    }

    [RelayCommand]
    private async Task LoadMappingAsync()
    {
        ActiveTab = "Mapping";
        IsBusy = true;
        try { MappingJson = await _service.GetMappingAsync(IndexName); }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void StartMappingEdit()
    {
        EditMappingJson = MappingJson;
        IsMappingEditing = true;
        ShowMappingAiAssistant = false;
        IsMappingAiResultVisible = false;
    }

    [RelayCommand]
    private void CancelMappingEdit()
    {
        IsMappingEditing = false;
        ShowMappingAiAssistant = false;
        IsMappingAiResultVisible = false;
    }

    [RelayCommand]
    private void ToggleMappingAiAssistant()
    {
        ShowMappingAiAssistant = !ShowMappingAiAssistant;
        if (!ShowMappingAiAssistant)
        {
            MappingAiError = string.Empty;
        }
    }

    [RelayCommand]
    private async Task GenerateMappingAiProposalAsync()
    {
        if (string.IsNullOrWhiteSpace(MappingAiPrompt)) return;

        IsBusy = true;
        MappingAiError = string.Empty;
        SetStatus(GetStr("StrAiProcessingMapping"));
        try
        {
            var result = await _aiService.GenerateMappingUpdateAsync(MappingAiPrompt, MappingJson);
            ProposedMappingJson = result;
            IsMappingAiResultVisible = true;
            SetStatus(GetStr("StrAiProposalGenerated"));
        }
        catch (Exception ex)
        {
            MappingAiError = ex.Message;
            SetStatus(ex.Message, true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ApplyMappingAiProposal()
    {
        EditMappingJson = ProposedMappingJson;
        IsMappingAiResultVisible = false;
        ShowMappingAiAssistant = false;
        if (!IsMappingEditing) IsMappingEditing = true;
        SetStatus(GetStr("StrAiProposalApplied"));
    }

    [RelayCommand]
    private async Task ExportIndexDataAsync()
    {
        SelectedBackupPath = null;
        RequestBackupFile?.Invoke(this, true);
        if (string.IsNullOrEmpty(SelectedBackupPath)) return;

        IsBusy = true;
        IsBackupRestoreRunning = true;
        BackupRestoreCount = 0;
        try
        {
            using var fs = System.IO.File.Create(SelectedBackupPath);
            await _service.ExportDocumentsAsync(IndexName, fs, count => BackupRestoreCount = count);
            SetStatus(string.Format(GetStr("StrBackupSuccess"), BackupRestoreCount));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
        finally
        {
            IsBusy = false;
            IsBackupRestoreRunning = false;
        }
    }

    [RelayCommand]
    private async Task ImportIndexDataAsync()
    {
        SelectedBackupPath = null;
        RequestBackupFile?.Invoke(this, false);
        if (string.IsNullOrEmpty(SelectedBackupPath)) return;

        IsBusy = true;
        IsBackupRestoreRunning = true;
        BackupRestoreCount = 0;
        try
        {
            using var fs = System.IO.File.OpenRead(SelectedBackupPath);
            await _service.ImportDocumentsAsync(IndexName, fs, count => BackupRestoreCount = count);
            SetStatus(string.Format(GetStr("StrRestoreSuccess"), BackupRestoreCount));
            await RefreshDocumentsAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
        finally
        {
            IsBusy = false;
            IsBackupRestoreRunning = false;
        }
    }

    private string BuildQuery()
    {
        if (UseAdvancedQuery) return SearchText;
        if (string.IsNullOrWhiteSpace(SearchText)) return "{\"query\":{\"match_all\":{}}}";
        // Semplice ricerca testuale multi-field se non in modalità avanzata
        return $"{{\"query\":{{\"multi_match\":{{\"query\":\"{SearchText}\",\"fields\":[\"*\"]}}}}}}";
    }

    private async Task LoadSettingsAsync()
    {
        IsBusy = true;
        try { SettingsJson = await _service.GetIndexSettingsAsync(IndexName); }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    private string GetStr(string key) => Application.Current.FindResource(key) as string ?? key;
}
