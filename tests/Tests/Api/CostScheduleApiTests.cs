using System.Net;
using System.Net.Http.Json;
using System.Text;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class CostScheduleApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly Today = ApiFactory.Today;

    async Task<TripDetails> Trip()
    {
        var t = await c.CreateTrip(organized: false, payers: 3, organizers: 0);
        return await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput(t.Name, false, 3, 0, EurRate: 4.25m)).Ok<TripDetails>();
    }

    Task<TripDetails> Add(TripDetails t, string name, decimal amount, DateOnly? due, bool auto, bool eur = false) =>
        c.PostAsJsonAsync($"/api/trips/{t.Id}/costs",
            new CostInput(ApiClient.Lodging, name, amount, eur, false, DueDate: due, AutoPay: auto)).Ok<TripDetails>();

    [Fact]
    public async Task Due_date_and_auto_pay_are_saved_and_give_state()
    {
        var t = await Trip();
        var d = await Add(t, "Hotel", 1362, Today.AddDays(5), auto: true, eur: true);
        var k = d.Costs.Single();
        Assert.Equal((Today.AddDays(5), true, "autoScheduled"), (k.DueDate, k.AutoPay, k.PayState));
        Assert.Equal((5788.50m, 0m), (d.ToPay.AutoPln, d.ToPay.ManualPln));

        // Edycja: termin minął – czeka na potwierdzenie „Opłatę pobrano”, nie jest oznaczony sam.
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/costs/{k.Id}",
            new CostInput(ApiClient.Lodging, "Hotel", 1362, true, false, DueDate: Today.AddDays(-1), AutoPay: true)).Ok<TripDetails>();
        Assert.Equal("awaitingConfirmation", d.Costs.Single().PayState);
        Assert.Equal(("attention", "Wymaga uwagi"), (d.ToPay.Items.Single().Group, d.ToPay.Items.Single().GroupTitle));

        // „Opłatę pobrano” = opłacone w całości z dniem pobrania.
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs/{k.Id}/payments/rest", new PayRestInput(Today.AddDays(-1), AmountPln: 5900)).Ok<TripDetails>();
        Assert.Equal("paid", d.Costs.Single().PayState);
        Assert.Empty(d.ToPay.Items);
    }

    [Fact]
    public async Task Auto_pay_needs_a_date()
    {
        var t = await Trip();
        var msg = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs",
            new CostInput(ApiClient.Lodging, "Hotel", 100, false, false, AutoPay: true)).Invalid("dueDate");
        Assert.Contains("płatność automatyczna", msg);
    }

    [Fact]
    public async Task To_pay_list_order_and_text()
    {
        var t = await Trip();
        await Add(t, "Bez terminu", 10, null, false);
        await Add(t, "Zaległy", 20, Today.AddDays(-2), false);
        var d = await Add(t, "Za tydzień", 30, Today.AddDays(7), false);
        Assert.Equal(["Zaległy", "Za tydzień", "Bez terminu"],
            d.ToPay.Items.Select(i => d.Costs.Single(k => k.Id == i.CostId).Name));
        Assert.Equal((0m, 60m, 60m), (d.ToPay.AutoPln, d.ToPay.ManualPln, d.ToPay.TotalPln));

        var text = (await c.GetFromJsonAsync<MessageDto>($"/api/trips/{t.Id}/to-pay/text"))!.Text;
        Assert.Contains("po terminie (zapłać do 08.01.2027)", text);
    }

    [Fact]
    public async Task Csv_download_has_bom_and_rows()
    {
        var t = await Trip();
        await Add(t, "Lekcje Zgorky", 1040, Today.AddDays(10), false);
        var r = await c.GetAsync($"/api/trips/{t.Id}/to-pay.csv");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("text/csv", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal("do-oplacenia-2027-01-10.csv", r.Content.Headers.ContentDisposition!.FileName);
        var bytes = await r.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains(";Nocleg;Lekcje Zgorky;PLN;1040,00;0,00;1040,00;1040,00;2027-01-20;nie;", lines[1]);
    }

    [Fact]
    public async Task Unknown_trip_gives_404()
    {
        await c.GetAsync($"/api/trips/{Guid.NewGuid()}/to-pay.csv").Fails(HttpStatusCode.NotFound);
    }
}
