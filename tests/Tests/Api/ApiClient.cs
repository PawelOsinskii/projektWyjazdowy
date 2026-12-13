using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Domain;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Tests.Api;

/// <summary>Skróty do wywołań API w testach.</summary>
public static class ApiClient
{
    public static readonly Guid Flights = CostCategory.Defaults[0].Id;      // „Loty”
    public static readonly Guid Lodging = CostCategory.Defaults[1].Id;      // „Nocleg”
    public static readonly Guid Other = CostCategory.OtherId;               // „Inne”

    public static async Task<T> Ok<T>(this Task<HttpResponseMessage> call, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var r = await call;
        Assert.True(r.StatusCode == expected, $"Oczekiwano {expected}, jest {r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    /// <summary>Sprawdza 400 z błędem walidacji dla pola i zwraca komunikat.</summary>
    public static async Task<string> Invalid(this Task<HttpResponseMessage> call, string field)
    {
        var r = await call;
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        var problem = await r.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.True(problem!.Errors.ContainsKey(field), $"Brak błędu dla pola '{field}': {string.Join(", ", problem.Errors.Keys)}");
        return problem.Errors[field][0];
    }

    /// <summary>Sprawdza kod błędu i zwraca tytuł problemu.</summary>
    public static async Task<string> Fails(this Task<HttpResponseMessage> call, HttpStatusCode expected)
    {
        var r = await call;
        Assert.Equal(expected, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<ProblemDetails>())!.Title!;
    }

    public static Task<TripDetails> CreateTrip(this HttpClient c, bool organized = true, int payers = 8, int organizers = 2,
        decimal price = 700, string? name = null) =>
        c.PostAsJsonAsync("/api/trips", new TripInput(name ?? "Test " + Guid.NewGuid(), organized, payers, organizers, PricePerPerson: price))
            .Ok<TripDetails>(HttpStatusCode.Created);

    public static Task<TripDetails> AddCost(this HttpClient c, Guid tripId, decimal amount, Guid? category = null,
        string? name = null, bool inEur = false, bool perPerson = false) =>
        c.PostAsJsonAsync($"/api/trips/{tripId}/costs", new CostInput(category ?? Other, name, amount, inEur, perPerson)).Ok<TripDetails>();

    public static Task<TripDetails> AddParticipant(this HttpClient c, Guid tripId, string fullName, decimal? amountDue = null) =>
        c.PostAsJsonAsync($"/api/trips/{tripId}/participants", new ParticipantInput(fullName, amountDue)).Ok<TripDetails>();

    public static Task<TripDetails> AddPayment(this HttpClient c, Guid tripId, Guid participantId, decimal amount, DateOnly? on = null) =>
        c.PostAsJsonAsync($"/api/trips/{tripId}/participants/{participantId}/payments", new PaymentInput(amount, on)).Ok<TripDetails>();
}
