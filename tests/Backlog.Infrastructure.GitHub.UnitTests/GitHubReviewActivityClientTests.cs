using System.Text.Json;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// What the review activity client reads off GitHub's answers (local ADR 0081 §6): reviews that
/// say something, comments at their latest edit, bots told apart, and an author's permission
/// by role name where GitHub gives one.
/// </summary>
public sealed class GitHubReviewActivityClientTests
{
    private static JsonElement Json(string text) => JsonElement.Parse(text);

    [Fact]
    public void Only_commented_or_changes_requested_reviews_count()
    {
        var reviews = GitHubReviewActivityClient.ReadReviews(Json("""
            [
              { "state": "APPROVED", "submitted_at": "2026-12-01T10:00:00Z", "user": { "login": "ann", "type": "User" } },
              { "state": "COMMENTED", "submitted_at": "2026-12-01T11:00:00Z", "user": { "login": "bob", "type": "User" } },
              { "state": "CHANGES_REQUESTED", "submitted_at": "2026-12-01T12:00:00Z", "user": { "login": "cat", "type": "User" } },
              { "state": "PENDING", "user": { "login": "dan", "type": "User" } }
            ]
            """)).ToList();

        Assert.Equal(["bob", "cat"], reviews.Select(review => review.Login));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), reviews[1].At);
    }

    [Fact]
    public void A_comment_reads_at_its_latest_edit_and_a_bot_is_marked()
    {
        var comments = GitHubReviewActivityClient.ReadComments(Json("""
            [
              { "created_at": "2026-12-01T10:00:00Z", "updated_at": "2026-12-02T09:00:00Z", "user": { "login": "ann", "type": "User" } },
              { "created_at": "2026-12-01T10:00:00Z", "user": { "login": "github-actions[bot]", "type": "Bot" } },
              { "created_at": "2026-12-01T10:00:00Z", "user": { "login": "copilot[bot]" } },
              { "created_at": "2026-12-01T10:00:00Z" }
            ]
            """)).ToList();

        Assert.Equal(3, comments.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero), comments[0].At);
        Assert.False(comments[0].IsBot);
        Assert.True(comments[1].IsBot);
        Assert.True(comments[2].IsBot);
    }

    [Theory]
    [InlineData("""{ "permission": "write", "role_name": "maintain" }""", "maintain")]
    [InlineData("""{ "permission": "admin" }""", "admin")]
    [InlineData("""{ "permission": "read", "role_name": "triage" }""", "triage")]
    [InlineData("""{ }""", "none")]
    [InlineData("""[]""", "none")]
    public void A_permission_is_the_role_name_else_the_permission_else_none(string payload, string expected)
    {
        Assert.Equal(expected, GitHubReviewActivityClient.ReadPermission(Json(payload)));
    }
}
