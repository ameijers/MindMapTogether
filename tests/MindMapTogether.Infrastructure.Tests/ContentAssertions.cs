using System.Text.Json;
using MindMapTogether.Application;

namespace MindMapTogether.Infrastructure.Tests;

internal static class ContentAssertions
{
    private static readonly JsonSerializerOptions JsonOptions = MapJson.CreateOptions();

    /// <summary>Compares content only: a list that was stored comes back as another type of list.</summary>
    public static void ShouldHaveContentOf<T>(this T? actual, T expected) =>
        JsonSerializer.Serialize(actual, JsonOptions).ShouldBe(JsonSerializer.Serialize(expected, JsonOptions));
}
