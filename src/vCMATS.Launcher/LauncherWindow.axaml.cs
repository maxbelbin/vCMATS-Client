using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using vCMATS.Launcher.Updates;

namespace vCMATS.Launcher;

public partial class LauncherWindow : Window
{
    private readonly HttpClient _http = LauncherUpdater.CreateHttpClient();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly CancellationToken _lifetime;
    private readonly LauncherUpdater _updater;
    private ClientInstallation? _client;
    private ClientRelease? _update;
    private bool _busy;

    public LauncherWindow()
    {
        InitializeComponent();
        _lifetime = _shutdown.Token;
        _updater = new LauncherUpdater(_http);
        Opened += async (_, _) => await CheckForUpdatesAsync();
        Closed += (_, _) =>
        {
            _shutdown.Cancel();
            _http.Dispose();
            _shutdown.Dispose();
        };
    }

    private async void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_update is { } update)
        {
            await InstallUpdateAsync(update);
        }
        else
        {
            await CheckForUpdatesAsync();
        }
    }

    private Task CheckForUpdatesAsync() => RunUpdateActionAsync(
        "Checking for updates…",
        "Couldn't check for updates",
        async () =>
        {
            _client = _updater.GetInstalledClient();
            RefreshControls();
            _update = await _updater.CheckForUpdateAsync(_lifetime);
            _lifetime.ThrowIfCancellationRequested();

            if (_update is { } update)
            {
                var detail = _client is null ? "Install this release to start vCMATS."
                    : "Install the update or launch your current version.";
                SetStatus($"vCMATS {update.Version} is available", detail);
            }
            else if (_client is not null)
            {
                SetStatus("Ready to launch", "No newer client release was found.");
            }
            else
            {
                SetStatus("vCMATS needs to be installed", "Run the vCMATS installer to restore the bundled client.");
            }
        });

    private Task InstallUpdateAsync(ClientRelease release) => RunUpdateActionAsync(
        $"Installing vCMATS {release.Version}…",
        "Couldn't install the update",
        async () =>
        {
            var progress = new Progress<UpdateProgress>(value =>
            {
                if (!_busy || _lifetime.IsCancellationRequested) return;
                StatusDetail.Text = value.Message;
                StatusDetail.IsVisible = true;
                UpdateProgressBar.IsIndeterminate = !value.Fraction.HasValue;
                UpdateProgressBar.Value = value.Fraction ?? 0;
            });

            _client = await _updater.InstallAsync(release, progress, _lifetime);
            _lifetime.ThrowIfCancellationRequested();
            _update = null;
            SetStatus("Ready to launch", $"vCMATS {_client.Version} has been installed.");
        });

    private async Task RunUpdateActionAsync(string title, string errorTitle, Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        SetStatus(title);
        RefreshControls();
        try
        {
            await action();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The launcher closed.
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException
            or JsonException or OperationCanceledException or UnauthorizedAccessException)
        {
            if (_lifetime.IsCancellationRequested) return;
            var detail = error is OperationCanceledException ? "The connection timed out." : error.Message;
            SetStatus(errorTitle, detail);
        }
        finally
        {
            _busy = false;
            if (!_lifetime.IsCancellationRequested) RefreshControls();
        }
    }

    private void RefreshControls()
    {
        VersionLabel.Text = _client is { } client ? $"Installed version {client.Version}" : "Client unavailable";
        UpdateButton.Content = _update is null ? "Check for updates" : "Install update";
        UpdateButton.IsEnabled = !_busy;
        LaunchButton.IsEnabled = !_busy && _client is not null;
        UpdateProgressBar.IsVisible = _busy;
    }

    private void SetStatus(string title, string? detail = null)
    {
        StatusTitle.Text = title;
        StatusDetail.Text = detail;
        StatusDetail.IsVisible = detail is not null;
        UpdateProgressBar.IsIndeterminate = true;
        UpdateProgressBar.Value = 0;
    }

    private void OnLaunchClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            _client = _updater.GetInstalledClient();
            if (_client is not { } client)
            {
                SetStatus("vCMATS needs to be installed", "Run the vCMATS installer to restore the bundled client.");
                RefreshControls();
                return;
            }

            using var process = Process.Start(new ProcessStartInfo(client.ExecutablePath)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(client.ExecutablePath)!,
            });
            if (process is null) throw new InvalidOperationException("Windows couldn't start the client.");
            Close();
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException
            or UnauthorizedAccessException)
        {
            SetStatus("Couldn't start vCMATS", error.Message);
        }
    }
}
