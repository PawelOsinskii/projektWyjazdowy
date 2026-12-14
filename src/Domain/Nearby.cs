using System.Globalization;

namespace Domain;

/// <summary>Rodzaje atrakcji do wyszukiwania w pobliżu.</summary>
public enum NearbyKind
{
    Sights, Museums, Viewpoints, Nature, Kids, Restaurants, Cafes, Shopping, Baths, Ski, Wineries, Stadiums,
}

/// <summary>Punkt, od którego szukamy (hotel, punkt planu albo wpisane miejsce).</summary>
public record NearbyOrigin(string Label, double Latitude, double Longitude, string Source);

/// <summary>Miejsce znalezione w pobliżu (z usługi zewnętrznej).</summary>
public record NearbyPlace(string Name, string Address, double Latitude, double Longitude,
    IReadOnlyList<string> Categories, string? Website = null, string? OpeningHours = null,
    string? Wikidata = null, string? Wikipedia = null);

public static class Nearby
{
    public static readonly int[] RadiusesKm = [1, 5, 15, 50];

    /// <summary>Nazwy rodzajów w interfejsie.</summary>
    public static string Label(NearbyKind k) => k switch
    {
        NearbyKind.Sights => "Zabytki i atrakcje",
        NearbyKind.Museums => "Muzea",
        NearbyKind.Viewpoints => "Punkty widokowe",
        NearbyKind.Nature => "Przyroda i parki",
        NearbyKind.Kids => "Dla dzieci",
        NearbyKind.Restaurants => "Restauracje",
        NearbyKind.Cafes => "Kawiarnie",
        NearbyKind.Shopping => "Zakupy",
        NearbyKind.Baths => "Termy i baseny",
        NearbyKind.Ski => "Stoki i wyciągi",
        NearbyKind.Wineries => "Winiarnie",
        NearbyKind.Stadiums => "Stadiony",
        _ => k.ToString(),
    };

    /// <summary>Kategorie Geoapify (OpenStreetMap) dla rodzaju.</summary>
    public static IReadOnlyList<string> Categories(NearbyKind k) => k switch
    {
        // Bez drobnych tablic pamięci (np. tysiące „Stolpersteine” w Salzburgu), kapliczek przydrożnych, rzeźb i fontann.
        NearbyKind.Sights =>
        [
            "heritage", "tourism.sights.archaeological_site", "tourism.sights.battlefield", "tourism.sights.bridge",
            "tourism.sights.castle", "tourism.sights.city_gate", "tourism.sights.city_hall", "tourism.sights.fort",
            "tourism.sights.lighthouse", "tourism.sights.manor", "tourism.sights.memorial.monument", "tourism.sights.monastery",
            "tourism.sights.place_of_worship.cathedral", "tourism.sights.place_of_worship.church",
            "tourism.sights.place_of_worship.mosque", "tourism.sights.place_of_worship.synagogue",
            "tourism.sights.place_of_worship.temple", "tourism.sights.ruines", "tourism.sights.tower",
        ],
        NearbyKind.Museums => ["entertainment.museum"],
        NearbyKind.Viewpoints => ["tourism.attraction.viewpoint"],
        NearbyKind.Nature => ["leisure.park", "national_park", "natural.protected_area"],
        NearbyKind.Kids => ["leisure.playground", "entertainment.zoo", "entertainment.activity_park", "entertainment.theme_park"],
        NearbyKind.Restaurants => ["catering.restaurant"],
        NearbyKind.Cafes => ["catering.cafe"],
        NearbyKind.Shopping => ["commercial.shopping_mall", "commercial.department_store"],
        NearbyKind.Baths => ["leisure.spa.public_bath", "sport.swimming_pool", "entertainment.water_park"],
        NearbyKind.Ski => ["ski", "ski.lift"],
        NearbyKind.Wineries => ["production.winery"],
        NearbyKind.Stadiums => ["sport.stadium"],
        _ => [],
    };

    /// <summary>
    /// Do którego z szukanych rodzajów należy miejsce (pierwszy pasujący; kategoria „a.b.c” pasuje do „a.b”).
    /// Viewpoints i Museums sprawdzane przed ogólnymi „Zabytkami”, żeby punkt widokowy nie był zwykłą atrakcją.
    /// </summary>
    public static NearbyKind? KindOf(NearbyPlace p, IEnumerable<NearbyKind> searched)
    {
        var order = searched.Distinct().OrderBy(k => k == NearbyKind.Sights ? 1 : 0).ThenBy(k => k);
        foreach (var k in order)
            if (p.Categories.Any(c => Categories(k).Any(x => c == x || c.StartsWith(x + ".", StringComparison.Ordinal))))
                return k;
        return null;
    }

    /// <summary>Rodzaj punktu planu dla atrakcji.</summary>
    public static PlanItemKind PlanKind(NearbyKind k) => k switch
    {
        NearbyKind.Restaurants or NearbyKind.Cafes or NearbyKind.Wineries => PlanItemKind.Food,
        NearbyKind.Nature or NearbyKind.Kids or NearbyKind.Baths or NearbyKind.Ski or NearbyKind.Stadiums => PlanItemKind.Activity,
        NearbyKind.Shopping => PlanItemKind.Other,
        _ => PlanItemKind.Sightseeing,
    };

    /// <summary>Odległość w linii prostej (wzór haversine), w km.</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0088;
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>„350 m” poniżej kilometra (do 10 m), „1,2 km” do 10 km, dalej „23 km”.</summary>
    public static string DistanceText(double km) =>
        km < 1 ? $"{Math.Max(10, Math.Round(km * 100) * 10):0} m"
        : km < 10 ? Math.Round(km, 1).ToString("0.0", new CultureInfo("pl-PL")) + " km"
        : $"{Math.Round(km):0} km";

    /// <summary>
    /// Hotel na dany dzień: ten, w którym się nocuje (zameldowanie ≤ dzień &lt; wymeldowanie); w dniu wymeldowania – ten,
    /// z którego się wyjeżdża; inaczej pierwszy hotel. Tylko hotele z pinezką.
    /// </summary>
    public static Hotel? HotelOn(Trip t, DateOnly? day)
    {
        var hotels = TripPlan.SortedHotels(t).Where(h => h.Latitude is not null && h.Longitude is not null).ToList();
        if (day is { } d)
        {
            if (hotels.FirstOrDefault(h => h.CheckIn <= d && d < h.CheckOut) is { } staying) return staying;
            if (hotels.FirstOrDefault(h => h.CheckOut == d) is { } leaving) return leaving;
        }
        return hotels.FirstOrDefault();
    }

    /// <summary>
    /// Punkty, od których można szukać: najpierw hotel na dany dzień, potem pozostałe hotele i punkty planu tego dnia,
    /// na końcu reszta punktów planu (tylko z pinezką, bez powtórzeń).
    /// </summary>
    public static IReadOnlyList<NearbyOrigin> Origins(Trip t, DateOnly? day)
    {
        var list = new List<NearbyOrigin>();
        void Add(string label, double? lat, double? lon, string source)
        {
            if (lat is not { } la || lon is not { } lo) return;
            if (list.Any(o => DistanceKm(o.Latitude, o.Longitude, la, lo) < 0.05 && o.Label == label)) return;
            list.Add(new(label, la, lo, source));
        }
        var main = HotelOn(t, day);
        if (main is not null) Add(main.Name, main.Latitude, main.Longitude, "hotel");
        foreach (var h in TripPlan.SortedHotels(t)) Add(h.Name, h.Latitude, h.Longitude, "hotel");
        var items = t.PlanItems.Where(i => i.Latitude is not null)
            .OrderBy(i => i.Date == day ? 0 : 1).ThenBy(i => i.Date ?? DateOnly.MaxValue).ThenBy(i => i.Order);
        foreach (var i in items) Add(string.IsNullOrWhiteSpace(i.PlaceName) ? i.Title : i.PlaceName, i.Latitude, i.Longitude, "plan");
        return list;
    }

    /// <summary>
    /// Czy atrakcja już jest w planie: ta sama nazwa (tytuł albo miejsce punktu, bez wielkości liter) albo pinezka do 25 m
    /// (dalej to zwykle inne miejsce w sąsiedztwie, np. tablica obok hotelu).
    /// </summary>
    public static bool InPlan(Trip t, NearbyPlace p) =>
        t.PlanItems.Any(i =>
            (i.Latitude is { } la && i.Longitude is { } lo && DistanceKm(la, lo, p.Latitude, p.Longitude) <= 0.025) ||
            string.Equals(i.Title.Trim(), p.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
            string.Equals(i.PlaceName.Trim(), p.Name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    public record Result(NearbyPlace Place, NearbyKind Kind, double DistanceKm, bool InPlan);

    /// <summary>Wyniki: tylko z nazwą, w promieniu, bez powtórzeń (ta sama nazwa do 100 m), od najbliższych.</summary>
    public static IReadOnlyList<Result> Results(Trip t, double lat, double lon, int radiusKm,
        IReadOnlyCollection<NearbyKind> kinds, IEnumerable<NearbyPlace> found)
    {
        var list = new List<Result>();
        foreach (var p in found)
        {
            if (string.IsNullOrWhiteSpace(p.Name)) continue;
            if (KindOf(p, kinds) is not { } kind) continue;
            var km = DistanceKm(lat, lon, p.Latitude, p.Longitude);
            if (km > radiusKm) continue;
            if (list.Any(r => r.Place.Name == p.Name && DistanceKm(r.Place.Latitude, r.Place.Longitude, p.Latitude, p.Longitude) < 0.1)) continue;
            list.Add(new(p, kind, km, InPlan(t, p)));
        }
        return list.OrderBy(r => r.DistanceKm).ToList();
    }
}
