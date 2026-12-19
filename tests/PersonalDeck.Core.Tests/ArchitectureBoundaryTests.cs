namespace PersonalDeck.Core.Tests;

public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void Core_ShouldHaveNoExternalOrSiblingProjectDependencies()
    {
        var coreAssembly = typeof(PersonalDeck.Core.Entities.DeckProfile).Assembly;
        var referenced = coreAssembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => !n.StartsWith("System.", StringComparison.Ordinal) &&
                        n != "mscorlib" &&
                        n != "netstandard")
            .ToArray();

        Assert.Empty(referenced);
    }
}
