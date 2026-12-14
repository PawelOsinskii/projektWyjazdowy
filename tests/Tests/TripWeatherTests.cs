using Domain;
using Xunit;

public class TripWeatherTests
{
    static readonly DateOnly Today = new(2026, 12, 14);

    static Trip Belgrade() => new()
    {
        Name = "Belgrad", StartDate = new(2027, 6, 16), EndDate = new(2027, 6, 20),
        Hotels = [new() { Name = "Nobel", City = "Belgrad", CheckIn = new(2027, 6, 16), CheckOut = new(2027, 6, 20), Latitude = 44.8, Longitude = 20.46 },
                  new() { Name = "Bez pinezki", CheckIn = new(2027, 6, 16) }],
    };

    [Fact]
    public void Places_are_hotels_with_pins_otherwise_first_pinned_plan_item()
    {
        var p = Assert.Single(TripWeather.Places(Belgrade()));
        Assert.Equal(new WeatherPlace("Belgrad", 44.8, 20.46, new(2027, 6, 16), new(2027, 6, 20)), p);

        var noHotel = new Trip { StartDate = new(2027, 2, 1), EndDate = new(2027, 2, 3),
            PlanItems = [new() { Title = "Arena", PlaceName = "Arena di Verona", Latitude = 45.44, Longitude = 10.99, Date = new(2027, 2, 2) }] };
        Assert.Equal("Arena di Verona", Assert.Single(TripWeather.Places(noHotel)).Name);
        Assert.Empty(TripWeather.Places(new Trip { StartDate = new(2027, 2, 1) }));
    }

    [Fact]
    public void Far_trip_uses_climate_near_trip_uses_forecast_clipped_to_15_days()
    {
        var p = TripWeather.Places(Belgrade())[0];
        Assert.Null(TripWeather.ForecastRange(p, Today));
        Assert.Equal((new DateOnly(2017, 6, 16), new DateOnly(2026, 6, 20)), TripWeather.ArchiveRange(p));
        Assert.Equal((new DateOnly(2027, 6, 16), new DateOnly(2027, 6, 20)), TripWeather.ForecastRange(p, new(2027, 6, 5)));
        Assert.Equal((new DateOnly(2027, 6, 16), new DateOnly(2027, 6, 16)), TripWeather.ForecastRange(p, new(2027, 6, 1)));
        Assert.Equal((new DateOnly(2027, 6, 18), new DateOnly(2027, 6, 20)), TripWeather.ForecastRange(p, new(2027, 6, 18)));
        Assert.True(TripWeather.IsPast(p, new(2027, 6, 21)));
    }

    [Fact]
    public void Climate_averages_only_trip_days_of_previous_years()
    {
        var p = new WeatherPlace("Belgrad", 0, 0, new(2027, 6, 16), new(2027, 6, 17));
        var history = new[]
        {
            new DailyWeather(new(2026, 6, 16), 30, 18, 0),
            new DailyWeather(new(2026, 6, 17), 28, 16, 5),     // deszczowy
            new DailyWeather(new(2025, 6, 16), 26, 14, 0.5),
            new DailyWeather(new(2025, 6, 17), 24, 12, 0),
            new DailyWeather(new(2025, 6, 18), 40, 30, 50),    // poza pobytem – pomijany
        };
        var c = TripWeather.Climate(p, history)!;
        Assert.Equal(new ClimateSummary(2, 27, 15, 3, 30, 12), c);
        Assert.Contains("w dzień ok. 27°C, w nocy ok. 15°C, opady (deszcz lub śnieg) w 3 na 10 dni", c.Text);
        Assert.Null(TripWeather.Climate(p, []));
    }

    [Fact]
    public void Forecast_maps_weather_codes()
    {
        var f = TripWeather.Forecast([new(new(2027, 6, 17), 25.6, 14.4, null, 61, 70), new(new(2027, 6, 16), 30.2, 18, null, 0, 5)]);
        Assert.Equal(new ForecastDay(new(2027, 6, 16), "☀️", "słonecznie", 30, 18, 5), f[0]);
        Assert.Equal(("🌧️", "lekki deszcz", 26, 14), (f[1].Icon, f[1].Text, f[1].Max!.Value, f[1].Min!.Value));
    }
}
