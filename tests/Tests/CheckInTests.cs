using Domain;
using Xunit;

/// <summary>Odprawa: godziny otwarcia wg linii, checklista, przypomnienia, karty pokładowe (rodzaj pliku, termin usunięcia).</summary>
public class CheckInTests
{
    static Flight Fl(string n, DateOnly d, string dep, string arr, DateOnly? arrDate = null) =>
        new() { Number = n, FromCode = "WAW", ToCode = "MAD", FromCity = "Warszawa", ToCity = "Madryt", DepartureDate = d,
            DepartureTime = TimeOnly.Parse(dep), ArrivalTime = TimeOnly.Parse(arr), ArrivalDate = arrDate };

    static readonly DateOnly Day = new(2027, 2, 19);

    static Trip TwoFlights(out Participant ala, out Participant bob, out Flight there, out Flight back)
    {
        there = Fl("FR 1063", Day, "16:25", "20:10");
        back = Fl("W6 1062", Day.AddDays(3), "20:35", "00:05", Day.AddDays(4));
        ala = new Participant { FullName = "Ala Nowak", Flights = [there, back] };
        bob = new Participant { FullName = "Bob Kowalski", Flights = [there] };
        return new Trip { Name = "Madryt", Flights = [there, back], Participants = [ala, bob] };
    }

    [Theory]
    [InlineData("FR 1063", 72)]
    [InlineData("RK1234", 72)]
    [InlineData("W6 1062", 24)]
    [InlineData("w4 5", 24)]
    [InlineData("W9 100", 24)]
    [InlineData("LO 481", 36)]
    [InlineData("SK 2751", 36)]
    [InlineData("", 36)]
    public void Opens_hours_before_departure_by_airline(string number, int hours) =>
        Assert.Equal(hours, CheckIns.OpensBeforeHours(new Flight { Number = number }));

    [Fact]
    public void State_is_not_yet_then_open_then_departed()
    {
        var f = Fl("FR 1063", Day, "16:25", "20:10");
        Assert.Equal(new DateTime(2027, 2, 16, 16, 25, 0), CheckIns.OpensAt(f));
        Assert.Equal(CheckInState.NotYet, CheckIns.State(f, new DateTime(2027, 2, 16, 16, 24, 0)));
        Assert.Equal(CheckInState.Open, CheckIns.State(f, new DateTime(2027, 2, 16, 16, 25, 0)));
        Assert.Equal(CheckInState.Open, CheckIns.State(f, new DateTime(2027, 2, 19, 16, 24, 0)));
        Assert.Equal(CheckInState.Departed, CheckIns.State(f, new DateTime(2027, 2, 19, 16, 25, 0)));
    }

    [Fact]
    public void Mark_is_idempotent_undo_removes_and_only_passengers_can_be_marked()
    {
        var t = TwoFlights(out var ala, out var bob, out var there, out var back);
        var at = new DateTimeOffset(2027, 2, 17, 10, 0, 0, TimeSpan.Zero);
        var c = CheckIns.Mark(ala, there, CheckInBy.Participant, at);
        Assert.Same(c, CheckIns.Mark(ala, there, CheckInBy.Organizer, at.AddHours(1)));   // drugi raz – bez zmian
        Assert.Equal(CheckInBy.Participant, CheckIns.Of(ala, there)!.DoneBy);
        Assert.Throws<InvalidOperationException>(() => CheckIns.Mark(bob, back, CheckInBy.Organizer, at));   // Bob nie leci powrotnym
        Assert.Same(c, CheckIns.Undo(ala, there));
        Assert.Null(CheckIns.Of(ala, there));
        Assert.Null(CheckIns.Undo(ala, there));
    }

    [Fact]
    public void Prune_removes_check_ins_of_flights_the_person_no_longer_takes()
    {
        TwoFlights(out var ala, out _, out var there, out var back);
        var at = DateTimeOffset.UnixEpoch;
        CheckIns.Mark(ala, there, CheckInBy.Organizer, at);
        CheckIns.Mark(ala, back, CheckInBy.Organizer, at);
        ala.Flights.Remove(back);
        var removed = CheckIns.Prune(ala);
        Assert.Equal(back.Id, Assert.Single(removed).FlightId);
        Assert.Equal(there.Id, Assert.Single(ala.CheckIns).FlightId);
    }

    [Fact]
    public void Checklist_lists_passengers_per_flight_with_pending_count()
    {
        var t = TwoFlights(out var ala, out var bob, out var there, out var back);
        CheckIns.Mark(bob, there, CheckInBy.Organizer, DateTimeOffset.UnixEpoch);
        var list = CheckIns.Checklist(t, new DateTime(2027, 2, 17, 12, 0, 0));
        Assert.Equal(["FR 1063", "W6 1062"], list.Select(x => x.Flight.Number));
        Assert.Equal(["Ala Nowak", "Bob Kowalski"], list[0].People.Select(p => p.Participant.FullName));
        Assert.Equal(1, list[0].Pending);
        Assert.Equal(CheckInState.Open, list[0].State);
        Assert.Equal(72, list[0].OpensBeforeHours);
        Assert.Equal(["Ala Nowak"], list[1].People.Select(p => p.Participant.FullName));
        Assert.Equal(CheckInState.NotYet, list[1].State);
        Assert.Equal("Odprawa od 21.02, 20:35 – za 4 dni (Wizz Air: 24 h przed wylotem)", list[1].StatusText);
        Assert.Equal("Odprawa otwarta – do wylotu 2 dni", list[0].StatusText);
    }

    [Fact]
    public void Reminders_open_first_then_within_48_hours_and_disappear_when_everyone_checked_in()
    {
        var t = TwoFlights(out var ala, out var bob, out var there, out var back);
        // 5 dni przed: Ryanair otworzy się za 2 dni (> 48 h? 16.02 16:25 – 14.02 12:00 = 52 h) → brak przypomnienia
        Assert.Empty(CheckIns.Reminders(t, new DateTime(2027, 2, 14, 12, 0, 0)));
        // 15.02 17:00: Ryanair otwiera się za 23 h
        var r = Assert.Single(CheckIns.Reminders(t, new DateTime(2027, 2, 15, 17, 0, 0)));
        Assert.Equal("odprawa za 23 h", r.ShortText);
        Assert.Equal("Odprawa na FR 1063 (Warszawa (WAW) → Madryt (MAD)) otwiera się za 23 h – bez odprawy: 2 osoby", r.Text);
        // 20.02: Ryanair odleciał, Wizz Air otwarty (od 21.02 20:35) – jeszcze nie; za 32 h 35 min → przypomnienie
        var later = CheckIns.Reminders(t, new DateTime(2027, 2, 20, 12, 0, 0));
        Assert.Equal("W6 1062", Assert.Single(later).Flight.Flight.Number);
        // wszyscy odprawieni → brak przypomnień
        CheckIns.Mark(ala, there, CheckInBy.Organizer, DateTimeOffset.UnixEpoch);
        CheckIns.Mark(bob, there, CheckInBy.Organizer, DateTimeOffset.UnixEpoch);
        Assert.Empty(CheckIns.Reminders(t, new DateTime(2027, 2, 17, 12, 0, 0)));
        var open = Assert.Single(CheckIns.Reminders(t, new DateTime(2027, 2, 22, 12, 0, 0)));
        Assert.Equal("odprawa otwarta (1 osoba)", open.ShortText);
    }

    [Fact]
    public void Passes_expire_36_hours_after_return()
    {
        var t = TwoFlights(out var ala, out _, out var there, out _);
        // powrót: przylot 23.02 00:05; koniec wyjazdu (z lotów) 23.02 → koniec dnia 24.02 00:00 – później
        Assert.Equal(new DateTime(2027, 2, 25, 12, 0, 0), CheckIns.PassesExpireAt(t));
        t.EndDate = new DateOnly(2027, 2, 26);
        Assert.Equal(new DateTime(2027, 2, 28, 12, 0, 0), CheckIns.PassesExpireAt(t));
        Assert.Null(CheckIns.PassesExpireAt(new Trip()));

        var c = CheckIns.Mark(ala, there, CheckInBy.Organizer, DateTimeOffset.UnixEpoch);
        Assert.False(CheckIns.PassAvailable(t, c, new DateTime(2027, 2, 20)));          // bez karty
        c.PassSize = 1000; c.PassContentType = "application/pdf";
        Assert.True(CheckIns.PassAvailable(t, c, new DateTime(2027, 2, 28, 11, 59, 0)));
        Assert.False(CheckIns.PassAvailable(t, c, new DateTime(2027, 2, 28, 12, 0, 0)));
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "application/pdf")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }, "image/png")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x3C, 0x68, 0x74, 0x6D, 0x6C, 0x3E }, null)]   // <html>
    [InlineData(new byte[] { }, null)]
    public void Pass_file_type_is_recognized_by_content(byte[] bytes, string? type) =>
        Assert.Equal(type, BoardingPassFile.ContentType(bytes));

    [Fact]
    public void Pass_file_name_has_no_polish_letters_or_spaces()
    {
        var f = new Flight { Number = "FR 1063" };
        var p = new Participant { FullName = "Łukasz Żółć-Gąsior" };
        Assert.Equal("karta-FR-1063-Lukasz-Zolc-Gasior.pdf", BoardingPassFile.FileName(f, p, "application/pdf"));
    }

    [Theory]
    [InlineData(30, "30 min")]
    [InlineData(60, "1 h")]
    [InlineData(47 * 60 + 59, "47 h")]
    [InlineData(48 * 60, "2 dni")]
    [InlineData(24 * 60 * 5 + 3, "5 dni")]
    public void Time_until_text(int minutes, string text) => Assert.Equal(text, CheckIns.In(TimeSpan.FromMinutes(minutes)));
}
