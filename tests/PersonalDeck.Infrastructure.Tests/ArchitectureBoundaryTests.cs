using System.Reflection;

namespace PersonalDeck.Infrastructure.Tests;

public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void Contracts_ShouldNotDependOnCoreApplicationOrInfrastructure()
    {
        var contractsAssembly = Assembly.Load("PersonalDeck.Contracts");
        var referenced = contractsAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

        Assert.DoesNotContain("PersonalDeck.Core", referenced);
        Assert.DoesNotContain("PersonalDeck.Application", referenced);
        Assert.DoesNotContain("PersonalDeck.Infrastructure", referenced);
    }

    [Fact]
    public void Application_ShouldNotDependOnInfrastructureOrPresentation()
    {
        var appAssembly = Assembly.Load("PersonalDeck.Application");
        var referenced = appAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

        Assert.Contains("PersonalDeck.Core", referenced);
        Assert.Contains("PersonalDeck.Contracts", referenced);
        Assert.DoesNotContain("PersonalDeck.Infrastructure", referenced);
        Assert.DoesNotContain("PersonalDeck.Desktop", referenced);
        Assert.DoesNotContain("PersonalDeck.Mobile", referenced);
        Assert.DoesNotContain("PersonalDeck.Web", referenced);
    }
}
