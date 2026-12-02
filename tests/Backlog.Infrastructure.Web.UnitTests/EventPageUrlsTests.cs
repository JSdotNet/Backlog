using Backlog.Infrastructure.Web.Html;

namespace Backlog.Infrastructure.Web.UnitTests;

/// <summary>
/// What an event page's URL says on its own: the listing number an Eventbrite
/// URL carries, and the page id the other editions are known by.
/// </summary>
public sealed class EventPageUrlsTests
{
    [Theory]
    [InlineData("https://www.eventbrite.nl/e/registratie-dotnetfriday-meetup-27-november-2026-2003121143262?aff=eduard", "2003121143262")]
    [InlineData("https://www.eventbrite.com/e/1234567/", "1234567")]
    [InlineData("https://www.eventbrite.co.uk/o/organiser-17154920697", null)]
    [InlineData("https://example.org/e/meetup-2003121143262", null)]
    public void An_eventbrite_listing_is_known_by_the_number_its_path_ends_in(string url, string? id)
    {
        Assert.Equal(id, EventPageUrls.ListingIdOf(new Uri(url)));
    }

    [Theory]
    [InlineData("https://www.eventbrite.nl/e/x-1", true)]
    [InlineData("https://EVENTBRITE.com/", true)]
    [InlineData("https://www.eventbrite.co.uk/o/organiser-1", true)]
    [InlineData("https://eventbrite-fan.example.org/", false)]
    [InlineData("https://dotnetfriday.nl/", false)]
    public void Eventbrite_is_any_host_with_eventbrite_dot_in_it(string url, bool isEventbrite)
    {
        Assert.Equal(isEventbrite, EventPageUrls.IsEventbrite(new Uri(url)));
    }

    [Theory]
    [InlineData("https://Techorama.NL", "https://techorama.nl/")]
    [InlineData("https://example.org/events/#next", "https://example.org/events/")]
    [InlineData("https://example.org/events?year=2026", "https://example.org/events?year=2026")]
    [InlineData("https://example.org:443/events", "https://example.org/events")]
    public void The_page_id_is_the_url_without_its_fragment_and_its_host_in_lower_case(string url, string id)
    {
        Assert.Equal(id, EventPageUrls.PageId(new Uri(url)));
    }
}
