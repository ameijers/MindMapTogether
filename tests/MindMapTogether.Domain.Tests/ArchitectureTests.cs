namespace MindMapTogether.Domain.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_depends_only_on_the_base_class_library()
    {
        var references = typeof(AssemblyMarker).Assembly.GetReferencedAssemblies();

        references.ShouldAllBe(reference => reference.Name!.StartsWith("System.", StringComparison.Ordinal));
    }
}
