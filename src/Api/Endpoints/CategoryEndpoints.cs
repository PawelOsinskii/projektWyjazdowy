using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

public static class CategoryEndpoints
{
    public static void MapCategoryEndpoints(this IEndpointRouteBuilder app)
    {
        var categories = app.MapGroup("/api/cost-categories");

        categories.MapGet("/", async (Db db) => await List(db));

        categories.MapPost("/", async (CategoryInput n, Db db) =>
        {
            if (n.Id is { } id && await db.CostCategories.FindAsync(id) is not null) return Results.Ok(await List(db));
            var v = new Validation().Required("name", n.Name, 100, "Nazwa rodzaju");
            var name = n.Name?.Trim() ?? "";
            if (v.IsValid && await db.CostCategories.AnyAsync(c => c.Name.ToLower() == name.ToLower()))
                v.Error("name", "Taki rodzaj już istnieje.");
            if (!v.IsValid) return v.Problem();
            var category = new CostCategory { Id = n.Id ?? Guid.NewGuid(), Name = name };
            db.Add(category);
            await db.SaveChangesAsync();
            return Results.Created($"/api/cost-categories/{category.Id}", await List(db));
        });

        categories.MapDelete("/{id:guid}", async (Guid id, Db db) =>
        {
            if (await db.CostCategories.FindAsync(id) is not { } category) return Validation.NotFound("rodzaj kosztu");
            if (category.BuiltIn)
                return Results.Problem(statusCode: 409, title: "Wbudowanego rodzaju nie można usunąć.");
            if (await db.Set<Cost>().AnyAsync(c => c.CategoryId == id))
                return Results.Problem(statusCode: 409, title: "Ten rodzaj jest używany w kosztach. Najpierw zmień rodzaj tych kosztów.");
            db.Remove(category);
            await db.SaveChangesAsync();
            return Results.Ok(await List(db));
        });
    }

    static async Task<IEnumerable<CategoryDto>> List(Db db)
    {
        var used = await db.Set<Cost>().Select(c => c.CategoryId).Distinct().ToListAsync();
        return TripCalculator.SortCategories(await db.CostCategories.AsNoTracking().ToListAsync())
            .Select(c => new CategoryDto(c.Id, c.Name, c.BuiltIn, used.Contains(c.Id)));
    }
}
