using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSearchGUI.Models;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.ViewModels;

public partial class IndexViewModel : BaseViewModel
{
    private readonly OpenSearchService _service;
    private readonly AiService _aiService;

    [ObservableProperty] private string _indexName = string.Empty;
    [ObservableProperty] private ObservableCollection<DocumentResult> _documents = new();
    [ObservableProperty] private DocumentResult? _selectedDocument;
    [ObservableProperty] private string _selectedDocumentJson = string.Empty;
    [ObservableProperty] private long _totalDocs;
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
    [ObservableProperty] private string _activeTab = "Documenti";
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

    partial void OnActiveTabChanged(string value)
    {
        if (value == "Mapping") _ = LoadMappingAsync();
        else if (value == "Impostazioni") _ = LoadSettingsAsync();
    }

    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editJson = string.Empty;

    public int TotalPages => (int)Math.Ceiling((double)TotalDocs / PageSize);
    public bool CanPrevPage => CurrentPage > 0;
    public bool CanNextPage => (CurrentPage + 1) * PageSize < TotalDocs;

    public IndexViewModel(OpenSearchService service)
    {
        _service = service;
        _aiService = new AiService();
    }

    public async Task LoadAsync(string indexName, long initialCount, string storeSize)
    {
        IndexName = indexName;
        IndexTotalDocs = initialCount;
        StoreSize = storeSize;
        TotalDocs = 0; // Partiamo da 0 finché non carichiamo i documenti reali
        CurrentPage = 0;
        SimpleSearchText = string.Empty;
        AdvancedSearchText = "{\n  \"query\": {\n    \"match_all\": {}\n  }\n}";
        SearchText = string.Empty;
        ActiveTab = "Documenti";
        SelectedDocument = null;
        SelectedDocumentJson = string.Empty;
        ShowAiAssistant = false;
        IsListMaximized = false;
        IsDetailMaximized = false;

        await RefreshDocumentsAsync();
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
            TotalDocs = result.Total;

            Documents.Clear();
            foreach (var d in result.Documents) Documents.Add(d);
            OnPropertyChanged(nameof(TotalPages));
            OnPropertyChanged(nameof(CanPrevPage));
            OnPropertyChanged(nameof(CanNextPage));
            SetStatus($"{TotalDocs:N0} documenti totali — pagina {CurrentPage + 1}/{Math.Max(1, TotalPages)}");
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
        SelectedDocumentJson = doc?.Source ?? string.Empty;
        IsEditing = false;
    }

    [RelayCommand]
    private void StartEdit()
    {
        if (SelectedDocument == null) return;
        EditJson = SelectedDocumentJson;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    [RelayCommand]
    private async Task SaveDocumentAsync()
    {
        if (SelectedDocument == null) return;
        IsBusy = true;
        try
        {
            await _service.UpdateDocumentAsync(IndexName, SelectedDocument.Id, EditJson);
            SelectedDocumentJson = EditJson;
            SelectedDocument.Source = EditJson;
            IsEditing = false;
            SetStatus("Documento aggiornato");
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteDocumentAsync()
    {
        if (SelectedDocument == null) return;
        if (MessageBox.Show($"Eliminare il documento '{SelectedDocument.Id}'?", "Conferma",
            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        IsBusy = true;
        try
        {
            await _service.DeleteDocumentAsync(IndexName, SelectedDocument.Id);
            Documents.Remove(SelectedDocument);
            SelectedDocument = null;
            SelectedDocumentJson = string.Empty;
            TotalDocs--;
            SetStatus("Documento eliminato");
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task LoadMappingAsync()
    {
        ActiveTab = "mapping";
        if (!string.IsNullOrEmpty(MappingJson)) return;
        IsBusy = true;
        try { MappingJson = await _service.GetMappingAsync(IndexName); }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task LoadSettingsAsync()
    {
        ActiveTab = "settings";
        if (!string.IsNullOrEmpty(SettingsJson)) return;
        IsBusy = true;
        try { SettingsJson = await _service.GetIndexSettingsAsync(IndexName); }
        catch (Exception ex) { SetStatus(ex.Message, true); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task GenerateAiQueryAsync()
    {
        if (string.IsNullOrWhiteSpace(AiPrompt)) return;

        IsBusy = true;
        AiError = string.Empty;
        SetStatus("L'IA sta generando la query...");
        try
        {
            // Carica il mapping se non c'è per aiutare l'IA
            if (string.IsNullOrEmpty(MappingJson))
            {
                MappingJson = await _service.GetMappingAsync(IndexName);
            }

            var generated = await _aiService.GenerateQueryAsync(AiPrompt, MappingJson);
            SearchText = generated;
            AdvancedSearchText = generated; // Memorizziamo anche qui
            AiPrompt = string.Empty;
            AiError = string.Empty;
            SetStatus("Query generata con successo");
        }
        catch (Exception ex)
        {
            AiError = ex.Message;
            SetStatus(ex.Message, true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenExternalEditor()
    {
        // Questo verrà implementato nella view code-behind o tramite un servizio
        OnOpenExternalEditorRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? OnOpenExternalEditorRequested;

    private string BuildQuery()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
            return "{\"query\":{\"match_all\":{}}}";

        if (UseAdvancedQuery)
        {
            var trimmed = SearchText.Trim();
            if (trimmed.StartsWith("{")) return trimmed;
            return $"{{\"query\":{trimmed}}}";
        }

        return $"{{\"query\":{{\"query_string\":{{\"query\":\"{SearchText}\"}}}}}}";
    }
}
