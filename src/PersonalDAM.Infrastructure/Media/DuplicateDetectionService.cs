using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Infrastructure.Persistence;

namespace PersonalDAM.Infrastructure.Media;

public sealed class DuplicateDetectionService(IDbContextFactory<PersonalDamDbContext> factory) : IDuplicateDetectionService
{
    public async Task<IReadOnlyList<DuplicateGroup>> FindDuplicatesAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        await using var readDb = await factory.CreateDbContextAsync(cancellationToken);
        var possible = readDb.ActiveAssets.AsNoTracking().Where(x => x.FileSize > 0 && x.Availability == Core.Enums.MediaAvailability.Available);
        var sizes = possible.GroupBy(x => x.FileSize).Where(group => group.Count() > 1).Select(group => group.Key);
        var candidates = await possible.Where(x => sizes.Contains(x.FileSize))
            .Select(x => new { x.Id, x.FilePath, x.FileSize, x.ContentHash, x.FileModifiedUtc }).ToListAsync(cancellationToken);
        var results = new List<DuplicateCandidate>();
        for (var index = 0; index < candidates.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = candidates[index];
            var info = new FileInfo(candidate.FilePath);
            if (!info.Exists || info.Length != candidate.FileSize || info.LastWriteTimeUtc != candidate.FileModifiedUtc.UtcDateTime) continue;
            var hash = candidate.ContentHash;
            if (string.IsNullOrEmpty(hash))
            {
                try
                {
                    await using var stream = new FileStream(candidate.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024,
                        FileOptions.Asynchronous | FileOptions.SequentialScan);
                    hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                await using var writeDb = await factory.CreateDbContextAsync(cancellationToken);
                await writeDb.MediaAssets.Where(x => x.Id == candidate.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ContentHash, hash), cancellationToken);
            }
            results.Add(new DuplicateCandidate(candidate.Id, candidate.FilePath, candidate.FileSize, hash));
            progress?.Report(candidates.Count == 0 ? 1 : (index + 1d) / candidates.Count);
        }
        return results.GroupBy(x => new { x.FileSize, x.Hash }).Where(group => group.Count() > 1)
            .Select(group => new DuplicateGroup(group.Key.Hash, group.Key.FileSize, group.OrderBy(x => x.FilePath).ToArray()))
            .OrderByDescending(x => x.FileSize * x.Files.Count).ToArray();
    }
}
