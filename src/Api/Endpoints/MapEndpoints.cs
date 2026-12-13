using Api.External;

namespace Api.Endpoints;

public static class MapEndpoints
{
    public static void MapMapEndpoints(this IEndpointRouteBuilder app)
    {
        // Kafelek mapy; przeglądarka (i service worker) trzyma go tydzień, więc oglądane okolice działają też offline.
        app.MapGet("/api/tiles/{z:int}/{x:int}/{y:int}.png", async (int z, int x, int y, IMapTiles tiles, HttpContext http, CancellationToken ct) =>
        {
            if (z is < 0 or > 19 || x < 0 || y < 0 || x >= 1 << z || y >= 1 << z)
                return Results.Problem(statusCode: 400, title: "Niepoprawny kafelek mapy.");
            try
            {
                var png = await tiles.Tile(z, x, y, ct);
                http.Response.Headers.CacheControl = "public, max-age=604800";
                return Results.File(png, "image/png");
            }
            catch (ExternalServiceException e) { return e.ToProblem(); }
        }).AllowAnonymous();   // mapa w panelu uczestnika
    }
}
