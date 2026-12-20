using System.Text.RegularExpressions;

namespace Sorter.UiTests;

public class DetailsTests(BrowserFixture browser) : UiTest(browser)
{
    [Fact]
    public async Task Photo_ShowsItsCameraExposureAndLocation()
    {
        await Expect(CurrentFileName).ToHaveTextAsync(SampleFiles.Photo);

        await Expect(DetailsSummary).ToHaveTextAsync(new Regex(@"^1200×800 · [\d.]+ KB$"));
        await Expect(Details).ToContainTextAsync("Taken 2026-07-12 10:15");
        await Expect(Details).ToContainTextAsync("Canon EOS R6");
        await Expect(Details).ToContainTextAsync("RF24-105mm F4 L IS USM");
        await Expect(Details).ToContainTextAsync("f/4 · 1/250 s · ISO 200 · 50 mm");
        var map = Details.GetByRole(AriaRole.Link);
        await Expect(map).ToHaveTextAsync("54.34853, 18.65328");
        await Expect(map).ToHaveAttributeAsync("href", new Regex(@"^https://www\.openstreetmap\.org/\?mlat=54\.34853&mlon=18\.65328"));
    }

    [Fact]
    public async Task Video_ShowsItsSizeAsShownAndItsLength()
    {
        await GoToFileAsync(SampleFiles.Video);

        // recorded as 160x90 and turned by the phone
        await Expect(DetailsSummary).ToHaveTextAsync(new Regex(@"^90×160 · 0:0[12] · [\d.]+ KB$"));
        await Expect(Details.GetByRole(AriaRole.Link)).ToHaveCountAsync(0);
    }
}
