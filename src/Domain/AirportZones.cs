namespace Domain;

/// <summary>
/// Strefy czasowe lotnisk (godziny lotów są czasem lokalnym lotniska). Popularne lotniska wpisane na stałe;
/// nieznane – null (kalendarz pokaże wtedy godzinę „pływającą”, czyli w strefie telefonu).
/// </summary>
public static class AirportZones
{
    static readonly Dictionary<string, string> Zones = Build(new()
    {
        ["Europe/Warsaw"] = "WAW WMI KRK KTW GDN WRO POZ RZE LUZ SZZ BZG LCJ OSZ IEG RDO SZY",
        ["Europe/Belgrade"] = "BEG INI KVO",
        ["Atlantic/Faroe"] = "FAE",
        ["Europe/Copenhagen"] = "CPH BLL AAL AAR",
        ["Europe/Madrid"] = "MAD BCN VLC AGP ALC PMI IBZ SVQ BIO GRO REU MAH SCQ",
        ["Atlantic/Canary"] = "TFS TFN LPA ACE FUE SPC",
        ["Europe/Lisbon"] = "LIS OPO FAO",
        ["Atlantic/Madeira"] = "FNC PXO",
        ["Atlantic/Azores"] = "PDL TER",
        ["Europe/London"] = "LHR LGW STN LTN LCY SEN MAN EDI GLA BHX BRS LPL NCL EMA LBA ABZ BFS",
        ["Europe/Dublin"] = "DUB ORK SNN",
        ["Europe/Paris"] = "CDG ORY BVA NCE LYS MRS TLS BOD NTE BSL",
        ["Europe/Amsterdam"] = "AMS EIN RTM",
        ["Europe/Brussels"] = "BRU CRL",
        ["Europe/Luxembourg"] = "LUX",
        ["Europe/Berlin"] = "FRA MUC BER DUS HAM CGN STR DTM NUE HAJ LEJ BRE HHN FMM NRN DRS FKB",
        ["Europe/Vienna"] = "VIE SZG INN GRZ LNZ KLU",
        ["Europe/Zurich"] = "ZRH GVA",
        ["Europe/Rome"] = "FCO CIA MXP LIN BGY VCE TSF VRN BLQ NAP PSA FLR CTA PMO BRI TRN GOA OLB CAG AHO SUF BDS TRS RMI",
        ["Europe/Malta"] = "MLA",
        ["Europe/Athens"] = "ATH SKG HER RHO CFU CHQ JTR JMK KGS ZTH",
        ["Europe/Prague"] = "PRG BRQ OSR",
        ["Europe/Bratislava"] = "BTS KSC",
        ["Europe/Budapest"] = "BUD DEB",
        ["Europe/Oslo"] = "OSL TRF RYG BGO TRD SVG TOS",
        ["Europe/Stockholm"] = "ARN NYO GOT BMA MMX",
        ["Europe/Helsinki"] = "HEL RVN",
        ["Europe/Riga"] = "RIX",
        ["Europe/Vilnius"] = "VNO KUN PLQ",
        ["Europe/Tallinn"] = "TLL",
        ["Atlantic/Reykjavik"] = "KEF RKV AEY",
        ["Europe/Istanbul"] = "IST SAW AYT ADB DLM BJV ESB",
        ["Asia/Nicosia"] = "LCA PFO",
        ["Europe/Zagreb"] = "ZAG SPU DBV ZAD PUY RJK",
        ["Europe/Ljubljana"] = "LJU",
        ["Europe/Sarajevo"] = "SJJ TZL",
        ["Europe/Podgorica"] = "TGD TIV",
        ["Europe/Skopje"] = "SKP OHD",
        ["Europe/Tirane"] = "TIA",
        ["Europe/Bucharest"] = "OTP CLJ TSR IAS",
        ["Europe/Sofia"] = "SOF VAR BOJ",
        ["Europe/Chisinau"] = "KIV",
        ["Europe/Kyiv"] = "KBP IEV LWO",
        ["Asia/Jerusalem"] = "TLV",
        ["Asia/Dubai"] = "DXB DWC",
        ["Africa/Cairo"] = "HRG SSH RMF",
        ["Africa/Casablanca"] = "RAK AGA CMN",
        ["Africa/Tunis"] = "TUN NBE DJE",
        ["America/New_York"] = "JFK EWR LGA",
    });

    static Dictionary<string, string> Build(Dictionary<string, string> byZone) =>
        byZone.SelectMany(z => z.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(code => (code, z.Key)))
            .ToDictionary(x => x.code, x => x.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>Strefa IANA lotniska (np. „Europe/Belgrade”) albo null.</summary>
    public static string? Of(string? code) => code is not null && Zones.TryGetValue(code.Trim(), out var z) ? z : null;

    public const string Poland = "Europe/Warsaw";

    /// <summary>UTC → czas lokalny w strefie; null, gdy system nie zna strefy.</summary>
    public static DateTime? FromUtc(DateTime utc, string zone)
    {
        try { return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(zone)); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return null; }
    }

    /// <summary>Czas lokalny w strefie → UTC; null, gdy strefy nie ma albo system jej nie zna.</summary>
    public static DateTime? ToUtc(DateTime local, string? zone)
    {
        if (zone is null) return null;
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(zone);
            return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { return null; }
    }
}
