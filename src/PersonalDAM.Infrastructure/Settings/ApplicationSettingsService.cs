using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Infrastructure.Persistence;

namespace PersonalDAM.Infrastructure.Settings;

public sealed class ApplicationSettingsService(IDbContextFactory<PersonalDamDbContext> factory) : IApplicationSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General);

    public async Task<T> GetAsync<T>(string key, T defaultValue, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var value = await db.ApplicationSettings.AsNoTracking().Where(x => x.Key == key).Select(x => x.Value).FirstOrDefaultAsync(cancellationToken);
        if (value is null) return defaultValue;
        try { return JsonSerializer.Deserialize<T>(value, JsonOptions) ?? defaultValue; }
        catch (JsonException) { return defaultValue; }
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var serialized = JsonSerializer.Serialize(value, JsonOptions);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var setting = await db.ApplicationSettings.FindAsync([key], cancellationToken);
        if (setting is null) db.ApplicationSettings.Add(new ApplicationSetting { Key = key, Value = serialized, UpdatedUtc = DateTimeOffset.UtcNow });
        else { setting.Value = serialized; setting.UpdatedUtc = DateTimeOffset.UtcNow; }
        await db.SaveChangesAsync(cancellationToken);
    }
}
