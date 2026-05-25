using System;
using System.Windows;
using System.Windows.Media;
using OpenSearchGUI.Models;
using OpenSearchGUI.Services;

namespace OpenSearchGUI.Views.Dialogs;

public partial class ConnectionDialog : Window
{
    public ConnectionInfo? Result { get; private set; }

    public ConnectionDialog(ConnectionInfo? existing = null)
    {
        InitializeComponent();

        if (existing != null)
        {
            TxtName.Text = existing.Name;
            TxtHost.Text = existing.Host;
            TxtPort.Text = existing.Port.ToString();
            TxtBasePath.Text = existing.BasePath ?? string.Empty;
            ChkSsl.IsChecked = existing.UseSsl;
            ChkVerifySsl.IsChecked = existing.VerifySsl;
            TxtUsername.Text = existing.Username;
            TxtPassword.Password = existing.Password ?? string.Empty;
            Result = new ConnectionInfo { Id = existing.Id };
        }
        else
        {
            TxtHost.Text = "localhost";
            TxtPort.Text = "9200";
            ChkVerifySsl.IsChecked = true;
        }

        UpdatePreviewUrl();
    }

    // Auto-parse se l'utente incolla una URL completa nel campo Host
    private void TxtHost_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var text = TxtHost.Text.Trim();
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(text, UriKind.Absolute, out var parsed))
            {
                TxtHost.TextChanged -= TxtHost_TextChanged;
                TxtHost.Text = parsed.Host;
                TxtPort.Text = parsed.Port > 0 ? parsed.Port.ToString() : (parsed.Scheme == "https" ? "443" : "80");
                ChkSsl.IsChecked = parsed.Scheme == "https";
                var path = parsed.AbsolutePath.Trim('/');
                TxtBasePath.Text = path;
                TxtHost.TextChanged += TxtHost_TextChanged;
            }
        }
        UpdatePreviewUrl();
    }

    private void OnFieldChanged(object sender, EventArgs e) => UpdatePreviewUrl();

    private void UpdatePreviewUrl()
    {
        var scheme = ChkSsl.IsChecked == true ? "https" : "http";
        var host = TxtHost.Text.Trim();
        var portOk = int.TryParse(TxtPort.Text, out var port);
        var path = TxtBasePath.Text.Trim().Trim('/');
        var pathStr = string.IsNullOrEmpty(path) ? "" : $"/{path}";
        TxtPreviewUrl.Text = portOk && !string.IsNullOrEmpty(host)
            ? $"{scheme}://{host}:{port}{pathStr}"
            : "(URL non valida)";
    }

    private async void OnTestConnection(object sender, RoutedEventArgs e)
    {
        HideStatus();
        if (!BuildTempInfo(out var info, out var err)) { ShowError(err); return; }

        BtnTest.IsEnabled = false;
        BtnTest.Content = "⏳ Test in corso...";
        try
        {
            var svc = new OpenSearchService();
            var (success, message) = await svc.TestConnectionAsync(info!);
            if (success)
                ShowSuccess(message);
            else
                ShowError(message);
        }
        finally
        {
            BtnTest.IsEnabled = true;
            BtnTest.Content = "⚡ Testa connessione";
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        HideStatus();
        if (!BuildTempInfo(out var info, out var err)) { ShowError(err); return; }

        Result ??= new ConnectionInfo();
        Result.Name = info!.Name;
        Result.Host = info.Host;
        Result.Port = info.Port;
        Result.BasePath = info.BasePath;
        Result.UseSsl = info.UseSsl;
        Result.VerifySsl = info.VerifySsl;
        Result.Username = info.Username;
        Result.Password = info.Password;

        DialogResult = true;
    }

    private bool BuildTempInfo(out ConnectionInfo? info, out string error)
    {
        info = null;
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        { error = "Il nome connessione è obbligatorio."; return false; }
        if (string.IsNullOrWhiteSpace(TxtHost.Text))
        { error = "L'host è obbligatorio."; return false; }
        if (!int.TryParse(TxtPort.Text, out var port) || port < 1 || port > 65535)
        { error = "Porta non valida (1–65535)."; return false; }

        error = string.Empty;
        info = new ConnectionInfo
        {
            Name = TxtName.Text.Trim(),
            Host = TxtHost.Text.Trim(),
            Port = port,
            BasePath = string.IsNullOrWhiteSpace(TxtBasePath.Text) ? null : TxtBasePath.Text.Trim().Trim('/'),
            UseSsl = ChkSsl.IsChecked == true,
            VerifySsl = ChkVerifySsl.IsChecked == true,
            Username = string.IsNullOrWhiteSpace(TxtUsername.Text) ? null : TxtUsername.Text.Trim(),
            Password = string.IsNullOrWhiteSpace(TxtPassword.Password) ? null : TxtPassword.Password
        };
        return true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        TxtStatus.Text = "✖  " + message;
        TxtStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(231, 76, 60));
        TxtStatus.Visibility = Visibility.Visible;
    }

    private void ShowSuccess(string message)
    {
        TxtStatus.Text = "✔  " + message;
        TxtStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(39, 174, 96));
        TxtStatus.Visibility = Visibility.Visible;
    }

    private void HideStatus() => TxtStatus.Visibility = Visibility.Collapsed;
}
