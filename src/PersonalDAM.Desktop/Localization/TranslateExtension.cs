using Microsoft.Maui.Controls.Xaml;

namespace PersonalDAM.Desktop.Localization;

[ContentProperty(nameof(Key))]
public sealed class TranslateExtension : IMarkupExtension<string>
{
    public required string Key { get; set; }
    public string ProvideValue(IServiceProvider serviceProvider) => AppResources.Get(Key);
    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
