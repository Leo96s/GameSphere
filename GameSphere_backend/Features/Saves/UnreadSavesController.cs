using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GameSphere_backend.Authorization;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Saves;

public sealed record UnreadGameDto(string Id, int? CatalogGameId, string? Name, string Reason, int Saves, long AverageBytes, DateTime LastAt);

public sealed record UnreadPageDto(IReadOnlyList<UnreadGameDto> Items, int Page, int PageSize, int Total);

public sealed record UnreadSeenRequest(
    [Required, MaxLength(UnreadSeen.MaxGameLength)] string Id,
    [Required, AllowedValues(
        Readers.UnreadReason.Unknown, Readers.UnreadReason.Encrypted, Readers.UnreadReason.Nothing, Readers.UnreadReason.Limit)] string Reason);

/// <summary>
/// The games whose saves no reader knows, for the owner of the site. Only names of the catalog: never who sent a save,
/// a title written by a person, a file name or content.
/// </summary>
[ApiController]
[Route("api/admin/unread-saves")]
[Authorize(Policy = ActiveAdminRequirement.PolicyName)]
public sealed class UnreadSavesController(AppDbContext context, CatalogCache catalog, GameKeys gameKeys, IConfiguration configuration) : ControllerBase
{
    private const int PageSize = 20;

    [HttpGet]
    public async Task<UnreadPageDto> List([FromQuery, Range(1, 100_000)] int page = 1, CancellationToken cancellationToken = default)
    {
        var saves = await context.SaveFiles.AsNoTracking()
            .Where(save => save.ReaderId == null && save.UnreadReason != null)
            .Select(save => new
            {
                save.LibraryEntry!.CatalogGameId,
                save.LibraryEntry.GameKey,
                save.LibraryEntry.Title,
                save.Id,
                save.UnreadReason,
                save.SizeBytes,
                save.UploadedAt,
            })
            .ToListAsync(cancellationToken);
        var seen = await context.UnreadSeen.AsNoTracking().ToDictionaryAsync(item => item.Game, item => item.Reason, cancellationToken);
        // The title only tells games apart here and never leaves.
        var secret = Encoding.UTF8.GetBytes(configuration["JwtSettings:SecretKey"]!);
        string Opaque(string key) => Convert.ToHexStringLower(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes("unread:" + key)));
        var rows = saves.GroupBy(save => save.CatalogGameId is { } catalogId
                ? catalogId.ToString(CultureInfo.InvariantCulture)
                : Opaque(save.GameKey ?? gameKeys.FromTitle(save.Title)))
            .Select(group => new
            {
                Game = group.Key,
                group.First().CatalogGameId,
                Newest = group.MaxBy(save => save.Id)!,
                Saves = group.Count(),
                Average = (long)group.Average(save => save.SizeBytes),
            })
            .Where(row => seen.GetValueOrDefault(row.Game) != row.Newest.UnreadReason)
            .OrderByDescending(row => row.Newest.UploadedAt)
            .ThenBy(row => row.Game)
            .ToList();
        var shown = rows.Skip((page - 1) * PageSize).Take(PageSize).ToList();
        var ids = shown.Select(row => row.CatalogGameId).OfType<int>().ToList();
        IReadOnlyDictionary<int, CatalogGameDetails> names = new Dictionary<int, CatalogGameDetails>();
        try
        {
            names = await catalog.FindManyAsync(ids, cancellationToken);
        }
        catch (CatalogUnavailableException)
        {
            // The page still says what could not be read.
        }

        var items = shown.Select(row => new UnreadGameDto(
            row.Game, row.CatalogGameId, row.CatalogGameId is { } catalogId ? names.GetValueOrDefault(catalogId)?.Title : null, row.Newest.UnreadReason!, row.Saves, row.Average,
            row.Newest.UploadedAt)).ToList();
        return new UnreadPageDto(items, page, PageSize, rows.Count);
    }

    [HttpPost("seen")]
    public async Task<IActionResult> Seen(UnreadSeenRequest request, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "UnreadSeen" ("Game", "Reason") VALUES ({request.Id}, {request.Reason})
            ON CONFLICT ("Game") DO UPDATE SET "Reason" = EXCLUDED."Reason"
            """,
            cancellationToken);
        return NoContent();
    }
}
