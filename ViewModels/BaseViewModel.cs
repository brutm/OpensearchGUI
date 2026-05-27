using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace OpenSearchGUI.ViewModels;

public abstract partial class BaseViewModel : ObservableObject
{
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private bool _isErrorDialogVisible;
    [ObservableProperty] private bool _isConfirmVisible;
    [ObservableProperty] private string _confirmMessage = string.Empty;

    protected Func<Task>? PendingConfirmAction;
    protected Action? PendingCancelAction;

    [RelayCommand]
    private void CloseErrorDialog()
    {
        IsErrorDialogVisible = false;
    }

    [RelayCommand]
    protected async Task ExecuteConfirmActionAsync()
    {
        if (PendingConfirmAction != null)
        {
            var action = PendingConfirmAction;
            PendingConfirmAction = null;
            PendingCancelAction = null;
            IsConfirmVisible = false;
            await action();
        }
    }

    [RelayCommand]
    protected void CancelConfirm()
    {
        var cancelAction = PendingCancelAction;
        PendingConfirmAction = null;
        PendingCancelAction = null;
        IsConfirmVisible = false;
        cancelAction?.Invoke();
    }

    protected void SetStatus(string message, bool isError = false)
    {
        StatusMessage = message;
        HasError = isError;
        if (isError) IsErrorDialogVisible = true;
    }
}
