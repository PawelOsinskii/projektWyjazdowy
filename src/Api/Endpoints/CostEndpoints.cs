using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

public static class CostEndpoints
{
    public static void MapCostEndpoints(this IEndpointRouteBuilder app)
    {
        var costs = app.MapGroup("/api/trips/{tripId:guid}/costs");

        costs.MapPost("/", async (Guid tripId, CostInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (await db.Retried<Cost>(t, n.Id, t => t.Costs.Any(c => c.Id == n.Id)) is { } retried) return retried;
            var (v, category) = await Validate(n, db);
            if (!v.IsValid) return v.Problem();
            var c = new Cost { Id = n.Id ?? Guid.NewGuid() };
            Apply(c, n, category!);
            t.Costs.Add(c);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        costs.MapPut("/{costId:guid}", async (Guid tripId, Guid costId, CostInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Costs.FirstOrDefault(c => c.Id == costId) is not { } c) return Validation.NotFound("koszt");
            var (v, category) = await Validate(n, db);
            if (!v.IsValid) return v.Problem();
            Apply(c, n, category!);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        costs.MapDelete("/{costId:guid}", async (Guid tripId, Guid costId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Costs.FirstOrDefault(c => c.Id == costId) is not { } c) return Validation.NotFound("koszt");
            t.Costs.Remove(c);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });
    }

    static async Task<(Validation, CostCategory?)> Validate(CostInput n, Db db)
    {
        var v = new Validation().Positive("amount", n.Amount);
        if (n.Name?.Trim().Length > 200) v.Error("name", "Nazwa może mieć najwyżej 200 znaków.");
        var category = await db.CostCategories.FindAsync(n.CategoryId);
        if (category is null) v.Error("categoryId", "Wybierz rodzaj kosztu.");
        return (v, category);
    }

    static void Apply(Cost c, CostInput n, CostCategory category)
    {
        c.CategoryId = category.Id;
        c.Name = string.IsNullOrWhiteSpace(n.Name) ? category.Name : n.Name.Trim();
        c.Amount = n.Amount;
        c.InEur = n.InEur;
        c.PerPerson = n.PerPerson;
    }
}
