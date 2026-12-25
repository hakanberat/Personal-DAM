using System.Diagnostics;
using PersonalDAM.Core.Interfaces;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace PersonalDAM.Desktop.Platforms.Windows;

public sealed class WindowsFolderPickerService : IFolderPickerService
{
    public async Task<string?> PickFolderAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        picker.FileTypeFilter.Add("*");
        var platformWindow = Application.Current is { Windows.Count: > 0 } app ? app.Windows[0].Handler?.PlatformView as Microsoft.UI.Xaml.Window : null;
        if (platformWindow is null) throw new InvalidOperationException("Klasör seçici için etkin pencere bulunamadı.");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(platformWindow));
        var folder = await picker.PickSingleFolderAsync();
        cancellationToken.ThrowIfCancellationRequested();
        return folder?.Path;
    }

    public Task OpenFolderAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var folder = File.Exists(path) ? Path.GetDirectoryName(path) : path;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
        var startInfo = new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = false };
        startInfo.ArgumentList.Add(folder);
        Process.Start(startInfo)?.Dispose();
        return Task.CompletedTask;
    }
}
