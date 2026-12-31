using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenMeteo.Weather.Ensemble.Options;
using OpenMeteo.Weather.Ensemble.ResponseModel;

namespace OpenMeteoTests.Weather.Ensemble;

/// <summary>
/// Times must come from the response's own UTC offset, never the machine's time zone.
/// The offsets are compared as well as the instants, so that these fail on a UTC machine such as CI too.
/// </summary>
[TestClass]
public class WeatherEnsembleTimeZoneTests
{
    private readonly WeatherEnsembleResponseParser _parser = new(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

    [DataTestMethod]
    [DataRow("GMT", 0)]
    [DataRow("America/Vancouver", -25200)]
    [DataRow("Asia/Kolkata", 19800)]
    [DataRow("auto", 3600)]
    public async Task DeserializeJsonAsync_HourlyTimes_UseTheResponsesUtcOffset(string timezone, int utcOffsetSeconds)
    {
        var json = $$"""
            {
                "utc_offset_seconds": {{utcOffsetSeconds}},
                "hourly": { "time": ["2026-12-31T00:00", "2026-12-31T01:00"], "temperature_2m": [0.9, 0.7] }
            }
            """;
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
        var options = new WeatherEnsembleOptions
        {
            Timezone = timezone,
            Hourly = new WeatherEnsembleHourlyOptions([WeatherEnsembleHourlyOptionsParameter.temperature_2m])
        };

        var ensemble = await _parser.DeserializeJsonAsync(response, options);

        var offset = TimeSpan.FromSeconds(utcOffsetSeconds);
        AssertTime(new DateTimeOffset(2026, 12, 31, 0, 0, 0, offset), ensemble!.Hourly!.Time![0]);
        AssertTime(new DateTimeOffset(2026, 12, 31, 1, 0, 0, offset), ensemble.Hourly.Time[1]);
    }

    [TestMethod]
    public async Task ConvertFlatBuffersAsync_GmtResponse_HourlyTimesAreUtc()
    {
        var ensemble = await ConvertFlatBuffersAsync("Gem_GEPS_Whistler_20251214", "GMT");

        AssertTime(new DateTimeOffset(2025, 12, 15, 0, 0, 0, TimeSpan.Zero), ensemble.Hourly!.Time![0]);
    }

    // The days start at 23:00 UTC the day before, so reading them in UTC gives the wrong date
    [TestMethod]
    public async Task ConvertFlatBuffersAsync_NonGmtResponse_TimesAndDatesAreLocal()
    {
        var ensemble = await ConvertFlatBuffersAsync("ICON_EPS_Berlin_20261231", "Europe/Berlin");

        AssertTime(new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.FromHours(1)), ensemble.Hourly!.Time![0]);
        CollectionAssert.AreEqual(new[] { new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1) }, ensemble.Daily!.Time);
    }

    private async Task<WeatherEnsemble> ConvertFlatBuffersAsync(string fileName, string timezone)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine("Weather", "Ensemble", "ExampleResponses", fileName));
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        var options = new WeatherEnsembleOptions
        {
            Timezone = timezone,
            Hourly = new WeatherEnsembleHourlyOptions([WeatherEnsembleHourlyOptionsParameter.temperature_2m]),
            Daily = new WeatherEnsembleDailyOptions([WeatherEnsembleDailyOptionsParameter.temperature_2m_max])
        };
        return (await _parser.ConvertFlatBuffersAsync(response, options))!;
    }

    private static void AssertTime(DateTimeOffset expected, DateTimeOffset actual)
    {
        Assert.AreEqual(expected, actual);
        Assert.AreEqual(expected.Offset, actual.Offset);
    }
}
