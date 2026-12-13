using DeliveryEngine.Delivery;

namespace DeliveryEngine.Tests;

public class DeliveryMetadataTests
{
    [Fact]
    public void CommitTrailer_HasKeyAndId()
    {
        Assert.Equal("Delivery-Task: fix-42", DeliveryMetadata.CommitTrailer("fix-42"));
    }

    [Fact]
    public void PullRequestBody_KeepsAuthorTextAndAddsMarker()
    {
        var body = DeliveryMetadata.AppendToPullRequestBody("Line 1\nLine 2\n", "fix-42");

        Assert.StartsWith("Line 1\nLine 2\n\n---\n", body);
        Assert.Contains("<!-- Delivery-Task: fix-42 -->", body);
        Assert.Contains("task `fix-42`", body);
    }

    [Fact]
    public void PullRequestBody_Empty_GetsOnlyFooter()
    {
        var body = DeliveryMetadata.AppendToPullRequestBody("", "fix-42");

        Assert.StartsWith("<!-- Delivery-Task: fix-42 -->", body);
        Assert.DoesNotContain("---", body);
    }
}