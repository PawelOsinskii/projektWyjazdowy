using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Domain;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class CategoryApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    Task<List<CategoryDto>> Add(string name) =>
        c.PostAsJsonAsync("/api/cost-categories", new CategoryInput(name)).Ok<List<CategoryDto>>(HttpStatusCode.Created);

    [Fact]
    public async Task Built_in_categories_are_listed_in_order_with_other_last()
    {
        var list = await c.GetAsync("/api/cost-categories").Ok<List<CategoryDto>>();
        Assert.Equal(CostCategory.Defaults.Select(x => x.Name).Take(7), list.Where(x => x.BuiltIn).Select(x => x.Name).Take(7));
        Assert.Equal("Inne", list[^1].Name);
    }

    [Fact]
    public async Task Custom_category_is_added_before_other()
    {
        var name = "Sprzęt " + Guid.NewGuid();
        var list = await Add(name);
        var added = list.Single(x => x.Name == name);
        Assert.False(added.BuiltIn);
        Assert.False(added.InUse);
        Assert.Equal("Inne", list[^1].Name);
    }

    [Fact]
    public async Task Duplicate_name_is_rejected_ignoring_case()
    {
        Assert.Equal("Taki rodzaj już istnieje.",
            await c.PostAsJsonAsync("/api/cost-categories", new CategoryInput("loty")).Invalid("name"));
    }

    [Fact]
    public async Task Empty_name_is_rejected() =>
        await c.PostAsJsonAsync("/api/cost-categories", new CategoryInput(" ")).Invalid("name");

    [Fact]
    public async Task Unused_custom_category_can_be_deleted()
    {
        var name = "Do usunięcia " + Guid.NewGuid();
        var id = (await Add(name)).Single(x => x.Name == name).Id;
        var list = await c.DeleteAsync($"/api/cost-categories/{id}").Ok<List<CategoryDto>>();
        Assert.DoesNotContain(list, x => x.Id == id);
    }

    [Fact]
    public async Task Used_category_cannot_be_deleted()
    {
        var name = "Używany " + Guid.NewGuid();
        var id = (await Add(name)).Single(x => x.Name == name).Id;
        var t = await c.CreateTrip();
        await c.AddCost(t.Id, 10, id);

        var list = await c.GetAsync("/api/cost-categories").Ok<List<CategoryDto>>();
        Assert.True(list.Single(x => x.Id == id).InUse);
        Assert.Contains("używany", await c.DeleteAsync($"/api/cost-categories/{id}").Fails(HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Built_in_category_cannot_be_deleted() =>
        await c.DeleteAsync($"/api/cost-categories/{ApiClient.Lodging}").Fails(HttpStatusCode.Conflict);
}
