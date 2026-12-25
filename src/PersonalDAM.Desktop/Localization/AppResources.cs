using System.Globalization;
using System.Resources;

namespace PersonalDAM.Desktop.Localization;

public static class AppResources
{
    private static readonly ResourceManager ResourceManager = new("PersonalDAM.Desktop.Resources.Localization.AppResources", typeof(AppResources).Assembly);
    public static string Get(string key) => ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
