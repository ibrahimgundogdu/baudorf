using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Shared.Eingang;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.Crm.Services;

/// <summary>POST /api/eingang: einzige Schnittstelle der Websites zum CRM. Sie kann nur anlegen, nichts lesen.</summary>
public static class EingangApi
{
    public const string Schema = "EingangApi";

    public static void MapEingangApi(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/eingang", async ([FromBody] EingangDaten daten, ClaimsPrincipal client, EingangService eingang,
                ILogger<EingangService> logger, CancellationToken ct) =>
            {
                var clientId = client.FindFirstValue("client_id");
                if (EingangQuellen.AusClient(clientId) is not string quelle)
                {
                    logger.LogWarning("Eingang abgewiesen: Anwendung {Client} ist nicht freigegeben.", clientId);
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }
                if (EingangService.Pruefen(daten) is string grund)
                {
                    logger.LogError("Eingang {Schluessel} von {Client} ungültig: {Grund}", daten.Schluessel, clientId, grund);
                    return Results.BadRequest(new { grund });
                }
                await eingang.AnnehmenAsync(daten, quelle, ct);
                return Results.NoContent();
            })
            .RequireAuthorization(Schema)
            .WithMetadata(new RequestSizeLimitAttribute(128 * 1024));
}
