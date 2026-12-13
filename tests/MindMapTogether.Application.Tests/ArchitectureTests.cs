namespace MindMapTogether.Application.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_api()
    {
        var references = typeof(AssemblyMarker).Assembly.GetReferencedAssemblies().Select(reference => reference.Name);

        references.ShouldNotContain("MindMapTogether.Infrastructure");
        references.ShouldNotContain("MindMapTogether.Api");
    }
}
