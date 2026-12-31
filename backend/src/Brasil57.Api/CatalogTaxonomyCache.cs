using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace Brasil57.Api;

internal sealed record CategoryOption(Guid Id, string Name, string Slug, Guid? ParentId);
internal sealed record BrandOption(Guid Id, string Name, string Slug);
internal sealed record PartTypeGroupOption(string Name, string Slug, int Count);
internal sealed record VehicleMakeOption(Guid Id, string Name);
internal sealed record CatalogGroupOption(string Name, string Slug, int Count);
internal sealed record CatalogCategoryOption(string Name, string Slug, string GroupSlug, int Count);
internal sealed record CatalogDiscoveryItem(Guid Id, string Name, string Slug, string Group, string GroupSlug, string Category, string CategorySlug, string? ImageUrl, string Brand);
internal sealed record CatalogDiscoveryPage(List<CatalogDiscoveryItem> Items, int Total, int Page, int PageSize, string? VehicleTypeApplied, string? NextCursor = null);
internal sealed record ProductFacetOption(string Slug, string Name, int Count);
internal sealed record ProductFacetsResult(List<ProductFacetOption> Categories, List<ProductFacetOption> Brands);

internal sealed class CatalogTaxonomyCache(IDistributedCache cache, ILogger<CatalogTaxonomyCache> logger)
{
    internal const string CategoriesKey = "catalog:categories:v1";
    internal const string BrandsKey = "catalog:brands:v1";
    internal const string PartTypeGroupsKey = "catalog:part-type-groups:v1";
    internal const string VehicleMakesKey = "catalog:vehicle-makes:v1";
    internal const string DiscoveryGroupsKey = "catalog:discovery-groups:v1";
    internal const string DiscoveryCategoriesKey = "catalog:discovery-categories:v1";
    internal const string DiscoveryBrandsKey = "catalog:discovery-brands:v1";
    internal const string DiscoveryMakesKey = "catalog:discovery-makes:v1";
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);
    private static readonly SemaphoreSlim[] LockStripes = Enumerable.Range(0, 256).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    internal static string DiscoveryPageKey(string? q, string? group, string? brand, string? make, int page, string? side = null, string? sort = null)
    {
        var raw = $"{q?.Trim().ToLowerInvariant() ?? ""}|{group?.Trim().ToLowerInvariant() ?? ""}|{brand?.Trim().ToLowerInvariant() ?? ""}|{make?.Trim().ToLowerInvariant() ?? ""}|{side?.Trim().ToLowerInvariant() ?? ""}|{sort?.Trim().ToLowerInvariant() ?? ""}|{page}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        return $"catalog:discovery-page:v2:{hash}";
    }

    internal async Task<T> GetOrLoadAsync<T>(string key, Func<Task<T>> load, CancellationToken ct, TimeSpan? ttl = null)
    {
        var (hit, cached, cacheAvailable) = await TryReadAsync<T>(key, ct);
        if (hit) return cached!;
        var stripe = (uint)StringComparer.Ordinal.GetHashCode(key) % (uint)LockStripes.Length;
        var gate = LockStripes[stripe];
        await gate.WaitAsync(ct);
        try
        {
            if (cacheAvailable)
            {
                var (reHit, reCached, reAvailable) = await TryReadAsync<T>(key, ct);
                if (reHit) return reCached!;
                cacheAvailable = reAvailable;
            }
            var loaded = await load();
            if (!cacheAvailable) return loaded;
            try
            {
                await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(loaded), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl ?? Ttl }, ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Não foi possível preencher cache de catálogo.");
            }
            return loaded;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<(bool Hit, T? Value, bool Available)> TryReadAsync<T>(string key, CancellationToken ct)
    {
        try
        {
            var bytes = await cache.GetAsync(key, ct);
            if (bytes is not null)
            {
                var value = JsonSerializer.Deserialize<T>(bytes);
                if (value is not null) return (true, value, true);
            }
            return (false, default, true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Cache de catálogo indisponível; consultando PostgreSQL.");
            return (false, default, false);
        }
    }

    internal async Task InvalidateAsync(string key, CancellationToken ct)
    {
        try { await cache.RemoveAsync(key, ct); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Não foi possível invalidar cache de catálogo; TTL máximo de 60 segundos.");
        }
    }
}
