using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>Baza osób organizatora. PESEL i numery dokumentów tylko przez /secret (na żądanie „Pokaż”).</summary>
public static class PeopleEndpoints
{
    public static void MapPeopleEndpoints(this WebApplication app)
    {
        var people = app.MapGroup("/api/people");

        people.MapGet("/", async (Db db) => await List(db));

        people.MapGet("/{id:guid}/secret", async (Guid id, Db db) =>
            await db.People.FindAsync(id) is { } p
                ? Results.Ok(new PersonSecretDto(p.Pesel, p.Documents.Select(d => new DocumentSecretDto(d.Id, d.Number))))
                : Validation.NotFound("osoba"));

        people.MapPost("/", async (PersonInput n, Db db) =>
        {
            if (n.Id is { } id && await db.People.FindAsync(id) is not null) return Results.Ok(await List(db));   // powtórzenie
            var p = new Person { Id = n.Id ?? Guid.NewGuid() };
            PanelEndpoints.Renew(p);                                             // link do panelu od razu
            var v = Validate(n, p);
            if (!v.IsValid) return v.Problem();
            Apply(p, n);
            db.People.Add(p);
            await db.SaveChangesAsync();
            return Results.Ok(await List(db));
        });

        people.MapPut("/{id:guid}", async (Guid id, PersonInput n, Db db) =>
        {
            if (await db.People.FindAsync(id) is not { } p) return Validation.NotFound("osoba");
            var v = Validate(n, p);
            if (!v.IsValid) return v.Problem();
            Apply(p, n);
            // Kopia imienia i nazwiska na wyjazdach.
            foreach (var x in await db.Set<Participant>().Where(x => x.PersonId == id).ToListAsync()) x.FullName = p.FullName;
            await db.SaveChangesAsync();
            return Results.Ok(await List(db));
        });

        // Usunięcie osoby razem z jej danymi (RODO) – tylko gdy nie jest na żadnym wyjeździe.
        people.MapDelete("/{id:guid}", async (Guid id, Db db) =>
        {
            if (await db.People.FindAsync(id) is not { } p) return Validation.NotFound("osoba");
            var trips = await db.Trips.Where(t => t.Participants.Any(x => x.PersonId == id)).Select(t => t.Name).ToListAsync();
            if (trips.Count > 0)
                return new Validation().Error("id", $"Osoba jest uczestnikiem: {string.Join(", ", trips)}. Najpierw usuń ją z tych wyjazdów.").Problem();
            db.People.Remove(p);
            await db.SaveChangesAsync();
            return Results.Ok(await List(db));
        });
    }

    internal static async Task<List<PersonDto>> List(Db db)
    {
        var all = await db.People.AsNoTracking().ToListAsync();
        var trips = await db.Trips.AsNoTracking().WithEverything().ToListAsync();
        var today = db.Today;
        return People.Sorted(all).Select(p => new PersonDto(p.Id, p.FirstName, p.LastName, p.FullName, p.BirthDate, p.Phone, p.Note,
            p.Pesel.Length > 0,
            p.Documents.OrderBy(d => d.Kind).Select(d => new DocumentDto(d.Id, d.Kind == DocumentKind.Passport ? "passport" : "idCard",
                d.ExpiresOn, d.Number.Length > 0)),
            trips.Where(t => t.Participants.Any(x => x.PersonId == p.Id))
                .Select(t => (t, Period: TripPeriod.Of(t, today)))
                .OrderByDescending(x => x.Period.Start)
                .Select(x => new PersonTripDto(x.t.Id, x.t.Name, PeriodDto.From(x.Period))))).ToList();
    }

    static Validation Validate(PersonInput n, Person self)
    {
        var v = new Validation();
        if (string.IsNullOrWhiteSpace(n.FirstName)) v.Error("firstName", "Podaj imię.");
        else if (n.FirstName.Trim().Length > 100) v.Error("firstName", "Imię może mieć najwyżej 100 znaków.");
        if (n.LastName?.Trim().Length > 100) v.Error("lastName", "Nazwisko może mieć najwyżej 100 znaków.");
        if (n.Phone?.Trim().Length > 30) v.Error("phone", "Telefon może mieć najwyżej 30 znaków.");
        if (n.Note?.Trim().Length > 500) v.Error("note", "Notatka może mieć najwyżej 500 znaków.");
        var pesel = n.Pesel?.Trim();
        if (!string.IsNullOrEmpty(pesel))
        {
            if (!Pesel.IsValid(pesel)) v.Error("pesel", "Niepoprawny PESEL (11 cyfr, sprawdź cyfrę kontrolną).");
            else if (n.BirthDate is { } b && Pesel.BirthDate(pesel) != b)
                v.Error("birthDate", $"Data urodzenia nie zgadza się z PESEL-em ({Pesel.BirthDate(pesel):dd.MM.yyyy}).");
        }
        var docs = n.Documents ?? [];
        if (docs.Length > 10) v.Error("documents", "Najwyżej 10 dokumentów.");
        foreach (var d in docs)
        {
            if (d.Kind is not ("idCard" or "passport")) v.Error("documents", "Rodzaj dokumentu: dowód osobisty albo paszport.");
            if (d.Number?.Trim().Length > 30) v.Error("documents", "Numer dokumentu może mieć najwyżej 30 znaków.");
            if (d.Id is { } id && self.Documents.All(x => x.Id != id) && d.Number is null)
                v.Error("documents", "Nie znaleziono dokumentu do zmiany.");
        }
        return v;
    }

    static void Apply(Person p, PersonInput n)
    {
        p.FirstName = n.FirstName!.Trim();
        p.LastName = n.LastName?.Trim() ?? "";
        p.Phone = n.Phone?.Trim() ?? "";
        p.Note = n.Note?.Trim() ?? "";
        if (n.Pesel is not null) p.Pesel = n.Pesel.Trim();                  // null – bez zmian (pole nie było odsłonięte)
        p.BirthDate = n.BirthDate ?? (Pesel.IsValid(p.Pesel) ? Pesel.BirthDate(p.Pesel) : null);
        var old = p.Documents.ToDictionary(d => d.Id);
        p.Documents = (n.Documents ?? []).Select(d =>
        {
            var id = d.Id ?? Guid.NewGuid();
            var number = d.Number is null ? old.GetValueOrDefault(id)?.Number ?? "" : d.Number.Trim().ToUpperInvariant();
            return new PersonDocument
            {
                Id = id, Kind = d.Kind == "passport" ? DocumentKind.Passport : DocumentKind.IdCard, Number = number, ExpiresOn = d.ExpiresOn,
            };
        }).ToList();
    }
}
