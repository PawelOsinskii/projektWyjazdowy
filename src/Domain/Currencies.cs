using System.Globalization;

namespace Domain;

/// <summary>Waluta z tabeli kursów NBP (Popular – na górze listy wyboru).</summary>
public record CurrencyInfo(string Code, string Name, string Symbol, bool Popular = false);

/// <summary>Kurs waluty w wyjeździe: ile złotych za 1 jednostkę; z NBP (z datą tabeli) albo wpisany ręcznie.</summary>
public class CurrencyRate
{
    public string Code { get; set; } = "";
    public decimal Rate { get; set; }
    /// <summary>Data tabeli NBP; null – kurs wpisany ręcznie.</summary>
    public DateOnly? NbpDate { get; set; }
}

/// <summary>Waluty kosztów: złoty i waluty z tabeli A NBP (kursy średnie).</summary>
public static class Currencies
{
    public const string Pln = "PLN";
    static readonly CultureInfo Pl = new("pl-PL");

    public static readonly IReadOnlyList<CurrencyInfo> All =
    [
        new("PLN", "złoty", "zł", true),
        new("EUR", "euro", "€", true),
        new("USD", "dolar amerykański", "$", true),
        new("GBP", "funt brytyjski", "£", true),
        new("CHF", "frank szwajcarski", "CHF", true),
        new("CZK", "korona czeska", "Kč", true),
        new("DKK", "korona duńska (też Wyspy Owcze i Grenlandia)", "DKK", true),
        new("NOK", "korona norweska", "NOK", true),
        new("SEK", "korona szwedzka", "SEK", true),
        new("HUF", "forint węgierski", "Ft", true),
        new("AUD", "dolar australijski", "AUD"),
        new("BGN", "lew bułgarski", "BGN"),
        new("BRL", "real brazylijski", "BRL"),
        new("CAD", "dolar kanadyjski", "CAD"),
        new("CLP", "peso chilijskie", "CLP"),
        new("CNY", "yuan renminbi (Chiny)", "CNY"),
        new("HKD", "dolar Hongkongu", "HKD"),
        new("IDR", "rupia indonezyjska", "IDR"),
        new("ILS", "nowy izraelski szekel", "ILS"),
        new("INR", "rupia indyjska", "INR"),
        new("ISK", "korona islandzka", "ISK"),
        new("JPY", "jen (Japonia)", "JPY"),
        new("KRW", "won południowokoreański", "KRW"),
        new("MXN", "peso meksykańskie", "MXN"),
        new("MYR", "ringgit (Malezja)", "MYR"),
        new("NZD", "dolar nowozelandzki", "NZD"),
        new("PHP", "peso filipińskie", "PHP"),
        new("RON", "lej rumuński", "RON"),
        new("SGD", "dolar singapurski", "SGD"),
        new("THB", "bat (Tajlandia)", "THB"),
        new("TRY", "lira turecka", "TRY"),
        new("UAH", "hrywna (Ukraina)", "UAH"),
        new("ZAR", "rand (RPA)", "ZAR"),
    ];

    public static bool IsKnown(string? code) => code is not null && All.Any(c => c.Code == code);

    /// <summary>Kod waluty zapisany wielkimi literami (null/pusty → PLN).</summary>
    public static string Normalize(string? code) => string.IsNullOrWhiteSpace(code) ? Pln : code.Trim().ToUpperInvariant();

    public static string Symbol(string code) => All.FirstOrDefault(c => c.Code == code)?.Symbol ?? code;

    /// <summary>„1 234,50 zł”, „953,40 €”, „1 200,00 DKK”.</summary>
    public static string Format(decimal amount, string code) => amount.ToString("N2", Pl) + " " + Symbol(code);

    /// <summary>Kurs waluty w wyjeździe (PLN = 1); null – brak kursu.</summary>
    public static decimal? RateOf(Trip t, string code) =>
        code == Pln ? 1 : t.Rates.FirstOrDefault(r => r.Code == code)?.Rate;

    /// <summary>Waluty użyte w kosztach (bez złotego), w kolejności listy.</summary>
    public static IReadOnlyList<string> Used(Trip t)
    {
        var used = t.Costs.Select(c => c.Currency).Where(c => c != Pln).ToHashSet();
        return All.Select(c => c.Code).Where(used.Contains).Concat(used.Where(c => !IsKnown(c)).Order()).ToList();
    }

    /// <summary>Waluty użyte w kosztach, które nie mają kursu (koszty w nich liczą się jako 0 zł).</summary>
    public static IReadOnlyList<string> Missing(Trip t) => Used(t).Where(c => RateOf(t, c) is null).ToList();

    /// <summary>Ustawia kurs (dodaje walutę, jeśli jej nie było).</summary>
    public static void SetRate(Trip t, string code, decimal rate, DateOnly? nbpDate)
    {
        var r = t.Rates.FirstOrDefault(x => x.Code == code);
        if (r is null) t.Rates.Add(r = new CurrencyRate { Code = code });
        r.Rate = rate;
        r.NbpDate = nbpDate;
    }

    /// <summary>
    /// Kursy do codziennego odświeżenia z NBP: tylko pobrane z NBP (wpisane ręcznie zostają) i tylko w wyjazdach,
    /// które się jeszcze nie skończyły. Zmiana kursu zmienia wyłącznie nieopłaconą część kosztów.
    /// </summary>
    public static IReadOnlyList<CurrencyRate> ToRefresh(Trip t, DateOnly today) =>
        TripPeriod.Of(t, today).Status == TripStatus.Past ? [] : t.Rates.Where(r => r.NbpDate is not null).ToList();
}
