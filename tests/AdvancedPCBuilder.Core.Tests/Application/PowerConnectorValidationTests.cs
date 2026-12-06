using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Tests.Application;

/// <summary>R9 connector data entered by an Admin: optional, and never negative.</summary>
public class PowerConnectorValidationTests
{
    [Fact]
    public void WithoutConnectorData_NoErrors()
    {
        Assert.Empty(Validate(ComponentType.Gpu, new GpuSpec(270, 200)));
        Assert.Empty(Validate(ComponentType.Psu, new PsuSpec(600)));
    }

    [Fact]
    public void WithConnectorData_NoErrors()
    {
        Assert.Empty(Validate(ComponentType.Gpu, new GpuSpec(300, 425, new PowerConnectors(EightPin: 0, SixteenPin: 1))));
        Assert.Empty(Validate(ComponentType.Psu, new PsuSpec(750, new PowerConnectors(EightPin: 4, SixteenPin: 0))));
    }

    [Fact]
    public void NegativeCounts_AreErrors()
    {
        var negative = new PowerConnectors(EightPin: -1, SixteenPin: -1);
        string[] expected = ["specs.powerConnectors.eightPin", "specs.powerConnectors.sixteenPin"];

        Assert.Equal(expected, Validate(ComponentType.Gpu, new GpuSpec(270, 200, negative)));
        Assert.Equal(expected, Validate(ComponentType.Psu, new PsuSpec(600, negative)));
    }

    private static string[] Validate(ComponentType type, ComponentSpec spec)
    {
        var errors = new ValidationErrors();
        ComponentSpecValidator.Validate(type, spec, errors);
        return errors.ToDictionary().Keys.Order().ToArray();
    }
}
