namespace Domain;

/// <summary>Cena hotelu, pokoje i koszt hotelu w budżecie.</summary>
public static class Hotels
{
    /// <summary>Cena całkowita: suma cen pokoi, gdy hotel ma pokoje; inaczej cena wpisana ręcznie. 0 / brak – null.</summary>
    public static decimal? Total(Hotel h)
    {
        var total = h.Rooms.Count > 0 ? h.Rooms.Sum(r => r.Price ?? 0) : h.Price ?? 0;
        return total > 0 ? total : null;
    }

    public static IEnumerable<Room> SortedRooms(Hotel h) => h.Rooms.OrderBy(r => r.SortOrder);

    /// <summary>Uczestnicy bez pokoju w tym hotelu (tylko informacja – nie każdy musi mieć pokój).</summary>
    public static IEnumerable<Participant> WithoutRoom(Trip t, Hotel h) =>
        h.Rooms.Count == 0 ? [] : t.Participants.Where(p => h.Rooms.All(r => !r.Participants.Contains(p))).OrderBy(p => p.FullName);

    /// <summary>Problemy z pokojami: za dużo osób w pokoju, ta sama osoba w dwóch pokojach jednego hotelu.</summary>
    public static IReadOnlyList<string> RoomIssues(Hotel h)
    {
        var issues = new List<string>();
        foreach (var r in SortedRooms(h).Where(r => r.Participants.Count > r.Beds))
            issues.Add($"{r.Name}: {r.Participants.Count} os. na {r.Beds} miejsc");
        foreach (var g in h.Rooms.SelectMany(r => r.Participants.Select(p => (p, r))).GroupBy(x => x.p).Where(g => g.Count() > 1))
            issues.Add($"{g.Key.FullName} jest w kilku pokojach: {string.Join(", ", g.Select(x => x.r.Name))}");
        return issues;
    }

    /// <summary>
    /// Koszt hotelu w budżecie (rodzaj „Nocleg”, za grupę) zgodny z ceną hotelu: tworzy, aktualizuje albo usuwa.
    /// Zwraca błąd, gdy zmiana skasowałaby wpłaty (usunięcie ceny / zmiana waluty przy kosztach z wpłatami).
    /// </summary>
    public static string? SyncCost(Trip t, Hotel h)
    {
        var cost = t.Costs.FirstOrDefault(c => c.HotelId == h.Id);
        var total = Total(h);
        if (total is null)
        {
            if (cost is null) return null;
            if (cost.Payments.Count > 0) return "Koszt hotelu ma już wpłaty – usuń je w zakładce Koszty, zanim usuniesz cenę.";
            t.Costs.Remove(cost);
            return null;
        }
        if (cost is null)
        {
            cost = new Cost { HotelId = h.Id, CategoryId = CostCategory.NightsId };
            t.Costs.Add(cost);
        }
        else if (cost.Currency != h.Currency && cost.Payments.Count > 0)
            return $"Koszt hotelu ma już wpłaty w {cost.Currency} – waluty nie można zmienić.";
        cost.Name = h.Name;
        cost.Amount = total.Value;
        cost.Currency = h.Currency;
        cost.PerPerson = false;
        return null;
    }

    /// <summary>Usunięcie hotelu usuwa jego koszt – chyba że koszt ma wpłaty.</summary>
    public static string? RemoveCost(Trip t, Hotel h)
    {
        if (t.Costs.FirstOrDefault(c => c.HotelId == h.Id) is not { } cost) return null;
        if (cost.Payments.Count > 0) return "Koszt hotelu ma już wpłaty – usuń je w zakładce Koszty, zanim usuniesz hotel.";
        t.Costs.Remove(cost);
        return null;
    }
}
