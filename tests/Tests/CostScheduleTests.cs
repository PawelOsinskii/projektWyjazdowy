using Domain;
using Xunit;

public class CostScheduleTests
{
    static readonly DateOnly Today = new(2027, 1, 10);

    static (Trip, Cost) One(Cost c)
    {
        var t = new Trip { Name = "Madonna", EurRate = 4.25m, PlannedPayers = 3 };
        t.Costs.Add(c);
        return (t, c);
    }

    [Theory]
    [InlineData(null, false, CostPayState.NoDate)]
    [InlineData(null, true, CostPayState.NoDate)]
    [InlineData(5, true, CostPayState.AutoScheduled)]
    [InlineData(0, true, CostPayState.AwaitingConfirmation)]   // w dniu pobrania czekamy na potwierdzenie
    [InlineData(-3, true, CostPayState.AwaitingConfirmation)]  // nigdy nie oznaczamy sami jako opłaconego
    [InlineData(0, false, CostPayState.Due)]                   // dziś jeszcze nie po terminie
    [InlineData(-1, false, CostPayState.Overdue)]
    public void State_depends_on_due_date_and_auto_pay(int? inDays, bool auto, CostPayState expected)
    {
        var (t, c) = One(new Cost { Amount = 100, DueDate = inDays is { } d ? Today.AddDays(d) : null, AutoPay = auto });
        Assert.Equal(expected, CostSchedule.State(c, t, Today));
    }

    [Fact]
    public void Paid_cost_is_paid_even_after_due_date()
    {
        var (t, c) = One(new Cost { Amount = 100, DueDate = Today.AddDays(-5), Payments = [new() { Amount = 100, PaidOn = Today }] });
        Assert.Equal(CostPayState.Paid, CostSchedule.State(c, t, Today));
        Assert.Empty(CostSchedule.ToPay(t, Today).Items);
    }

    [Fact]
    public void To_pay_list_is_grouped_and_sorted_by_due_date()
    {
        var t = new Trip { EurRate = 4.25m, PlannedPayers = 3 };
        t.Costs.AddRange([
            new Cost { Name = "Bez terminu", Amount = 10 },
            new Cost { Name = "Za 2 miesiące", Amount = 10, DueDate = Today.AddDays(60) },
            new Cost { Name = "Za tydzień", Amount = 10, DueDate = Today.AddDays(7) },
            new Cost { Name = "Za 30 dni", Amount = 10, DueDate = Today.AddDays(30) },
            new Cost { Name = "Karta wczoraj", Amount = 10, DueDate = Today.AddDays(-1), AutoPay = true },
            new Cost { Name = "Zaległy", Amount = 10, DueDate = Today.AddDays(-4) },
            new Cost { Name = "Opłacony", Amount = 10, Payments = [new() { Amount = 10, PaidOn = Today }] },
        ]);
        var items = CostSchedule.ToPay(t, Today).Items;
        Assert.Equal(["Zaległy", "Karta wczoraj", "Za tydzień", "Za 30 dni", "Za 2 miesiące", "Bez terminu"], items.Select(i => i.Cost.Name));
        Assert.Equal([ToPayGroup.Attention, ToPayGroup.Attention, ToPayGroup.Soon, ToPayGroup.Soon, ToPayGroup.Later, ToPayGroup.NoDate],
            items.Select(i => i.Group));
    }

    [Fact]
    public void Totals_split_scheduled_auto_payments_from_the_rest()
    {
        // Hotel 1362 € po zaliczce 408,60 € – karta pobierze resztę (953,40 € = 4051,95 zł).
        var t = new Trip { EurRate = 4.25m, PlannedPayers = 3 };
        t.Costs.AddRange([
            new Cost { Name = "Hotel", Amount = 1362, InEur = true, DueDate = Today.AddDays(5), AutoPay = true,
                Payments = [new() { Amount = 408.60m, PaidOn = Today }] },
            new Cost { Name = "Karnety", Amount = 100, PerPerson = true },                         // 300 zł ręcznie
            new Cost { Name = "Parking", Amount = 50, DueDate = Today.AddDays(-1), AutoPay = true }, // czeka na potwierdzenie
        ]);
        var list = CostSchedule.ToPay(t, Today);
        Assert.Equal((4051.95m, 350m, 4401.95m), (list.AutoPln, list.ManualPln, list.TotalPln));
        Assert.Equal(TripCalculator.Summarize(t).CostsToPay, list.TotalPln);
    }

    [Fact]
    public void Text_for_whatsapp_lists_remaining_amounts_and_dates()
    {
        var (t, _) = One(new Cost { Name = "Hotel Bonapace", Amount = 1362, InEur = true, DueDate = new(2027, 1, 15), AutoPay = true,
            Payments = [new() { Amount = 408.60m, PaidOn = Today }] });
        var text = CostSchedule.Text(t, Today);
        Assert.Contains("*Do opłacenia – Madonna*", text);
        Assert.Contains("*Najbliższe 30 dni*", text);
        Assert.Contains("• Hotel Bonapace: 953,40 € (4 051,95 zł) – karta pobierze 15.01.2027", text.Replace(' ', ' '));
        Assert.Contains("w tym pobierze się automatycznie", text);
    }

    [Fact]
    public void Text_when_everything_is_paid()
    {
        var (t, _) = One(new Cost { Name = "X", Amount = 5, Payments = [new() { Amount = 5, PaidOn = Today }] });
        Assert.EndsWith("Wszystko opłacone ✓", CostSchedule.Text(t, Today));
    }

    [Fact]
    public void Csv_uses_semicolons_polish_decimals_and_quotes()
    {
        var (t, c) = One(new Cost { Name = "Lekcje; \"Zgorky\"", Amount = 1040.5m, DueDate = new(2027, 1, 20), CategoryId = CostCategory.OtherId });
        var lines = CostSchedule.Csv(t, CostCategory.Defaults, Today).Split("\r\n");
        Assert.StartsWith("Grupa;Rodzaj;Nazwa;Waluta;Kwota", lines[0]);
        Assert.Equal("Najbliższe 30 dni;Inne;\"Lekcje; \"\"Zgorky\"\"\";PLN;1040,50;0,00;1040,50;1040,50;2027-01-20;nie;zapłać do 20.01.2027", lines[1]);
    }
}
