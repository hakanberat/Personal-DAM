using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Desktop.Localization;
using PersonalDAM.Desktop.Views;

namespace PersonalDAM.Desktop.Services;

public sealed class UserInteractionService(IServiceProvider services, IMediaCatalog catalog) : IUserInteractionService
{
    private static Page CurrentPage => Application.Current is { Windows.Count: > 0 } app
        ? app.Windows[0].Page ?? throw new InvalidOperationException("Etkin sayfa bulunamadı.")
        : throw new InvalidOperationException("Etkin pencere bulunamadı.");

    public Task ShowErrorAsync(string message) => CurrentPage.DisplayAlertAsync(AppResources.Get("Error"), message, AppResources.Get("Close"));
    public Task ShowMessageAsync(string title, string message) => CurrentPage.DisplayAlertAsync(title, message, AppResources.Get("Close"));
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) => CurrentPage.DisplayAlertAsync(title, message, accept, cancel);
    public Task<string?> PromptAsync(string title, string message, string accept, string cancel, string? initialValue = null) =>
        CurrentPage.DisplayPromptAsync(title, message, accept, cancel, initialValue: initialValue, maxLength: 200, keyboard: Keyboard.Text);

    public async Task<string?> PickDatabaseFileAsync()
    {
        var result = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = AppResources.Get("Restore"),
            FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.WinUI] = [".db"] })
        });
        return result?.FullPath;
    }

    public async Task ShowMediaAsync(MediaAsset asset, CancellationToken cancellationToken = default)
    {
        Page page = asset.MediaType switch
        {
            MediaType.Photo => services.GetRequiredService<PhotoViewerPage>().Initialize(asset),
            MediaType.Video => services.GetRequiredService<VideoPlayerPage>().Initialize(asset),
            _ => throw new InvalidOperationException("Bu medya ayrı bir görüntüleyicide açılamıyor.")
        };
        await CurrentPage.Navigation.PushModalAsync(page);
    }

    public async Task ShowMusicNotesAsync(MediaAsset asset)
    {
        if (asset.MusicDetails is not { } details) return;
        var fields = new VerticalStackLayout { Padding = 24, Spacing = 8, MaximumWidthRequest = 850 };
        fields.Add(new Label { Text = details.Title ?? asset.FileName, FontSize = 25, FontAttributes = FontAttributes.Bold });
        Editor Field(string key, string? value)
        {
            fields.Add(new Label { Text = AppResources.Get(key) });
            var editor = new Editor { Text = value, AutoSize = EditorAutoSizeOption.TextChanges, MaxLength = 20000, MinimumHeightRequest = 42 };
            fields.Add(editor);
            return editor;
        }
        var prompt = Field("Prompt", details.AiPrompt);
        var negative = Field("NegativePrompt", details.NegativePrompt);
        var lyrics = Field("Lyrics", details.Lyrics);
        var model = Field("MusicModel", details.AiModel);
        var genre = Field("Genre", details.Genre);
        var version = Field("MusicVersion", details.VersionNumber);
        var notes = Field("Description", details.CreationNotes);
        var published = new CheckBox { IsChecked = details.IsPublished };
        fields.Add(new HorizontalStackLayout { Children = { published, new Label { Text = AppResources.Get("Published"), VerticalTextAlignment = TextAlignment.Center } } });
        var save = new Button { Text = AppResources.Get("Save") };
        var cancel = new Button { Text = AppResources.Get("Cancel") };
        fields.Add(new HorizontalStackLayout { Spacing = 10, Children = { save, cancel } });
        var page = new ContentPage { Content = new ScrollView { Content = fields } };
        cancel.Clicked += async (_, _) => await page.Navigation.PopModalAsync();
        save.Clicked += async (_, _) =>
        {
            save.IsEnabled = false;
            try
            {
                await catalog.UpdateMusicNotesAsync(asset.Id, new MusicNotes(prompt.Text, negative.Text, lyrics.Text, model.Text, genre.Text, version.Text, notes.Text, published.IsChecked));
                await page.Navigation.PopModalAsync();
            }
            catch (Exception ex) { await page.DisplayAlertAsync(AppResources.Get("Error"), ex.Message, AppResources.Get("Close")); }
            finally { save.IsEnabled = true; }
        };
        await CurrentPage.Navigation.PushModalAsync(page);
    }

    public void ApplyCulture(string cultureName) => ((App?)Application.Current)?.ReloadForCulture(cultureName);
    public void ApplyTheme(AppTheme theme) { if (Application.Current is not null) Application.Current.UserAppTheme = theme; }
}
