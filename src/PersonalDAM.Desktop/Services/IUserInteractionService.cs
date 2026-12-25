using PersonalDAM.Core.Entities;

namespace PersonalDAM.Desktop.Services;

public interface IUserInteractionService
{
    Task ShowErrorAsync(string message);
    Task ShowMessageAsync(string title, string message);
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
    Task<string?> PromptAsync(string title, string message, string accept, string cancel, string? initialValue = null);
    Task<string?> PickDatabaseFileAsync();
    Task ShowMediaAsync(MediaAsset asset, CancellationToken cancellationToken = default);
    Task ShowMusicNotesAsync(MediaAsset asset);
    void ApplyCulture(string cultureName);
    void ApplyTheme(AppTheme theme);
}
