using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Tests.Application;

/// <summary>Specs an Admin enters must be usable by the rules; impossible values are rejected with field names.</summary>
public class ComponentSpecValidatorTests
{
    [Fact]
    public void ValidSpecsOfEveryType_NoErrors()
    {
        ComponentSpec[] specs =
        [
            new CpuSpec("AM5", 65),
            new MotherboardSpec(FormFactor.Atx, "AM5", MemoryType.Ddr5, 4, 6, [new M2SlotSpec("M2_1", []), new M2SlotSpec("M2_2", [5, 6])]),
            new RamSpec(MemoryType.Ddr5, 34),
            new GpuSpec(270, 200),
            new AirCoolerSpec(155, 40, 1),
            new AioCoolerSpec(240, 52, 2),
            new CaseSpec([FormFactor.Atx], 165, 360, []),
            new PsuSpec(600),
            new StorageSpec(StorageInterface.M2)
        ];
        ComponentType[] types =
        [
            ComponentType.Cpu, ComponentType.Motherboard, ComponentType.Ram, ComponentType.Gpu, ComponentType.Cooler,
            ComponentType.Cooler, ComponentType.Case, ComponentType.Psu, ComponentType.Storage
        ];

        for (int i = 0; i < specs.Length; i++)
        {
            Assert.Empty(Validate(types[i], specs[i]));
        }
    }

    [Fact]
    public void MissingSpec_IsError()
    {
        Assert.Equal(["specs"], Validate(ComponentType.Psu, null));
    }

    [Fact]
    public void NumberAboveMaxValue_IsError()
    {
        Assert.Equal(["specs.wattage"], Validate(ComponentType.Psu, new PsuSpec(ComponentSpecValidator.MaxValue + 1)));
    }

    [Fact]
    public void Case_WithoutFormFactorsAndWithoutRadiatorList_IsError()
    {
        var pcCase = new CaseSpec([], 165, 360, null!);   // null: what JSON without the field gives

        Assert.Equal(["specs.supportedFormFactors", "specs.supportedFrontRadiatorsMm"], Validate(ComponentType.Case, pcCase));
    }

    [Fact]
    public void Motherboard_SlotSharingAPortTheBoardDoesNotHave_IsError()
    {
        var board = new MotherboardSpec(FormFactor.Atx, "AM5", MemoryType.Ddr5, 4, SataPorts: 4,
            M2Slots: [new M2SlotSpec("M2_1", [5])]);

        Assert.Equal(["specs.m2Slots[0].sharedSataPorts"], Validate(ComponentType.Motherboard, board));
    }

    [Fact]
    public void UnknownEnumNumber_IsError()
    {
        Assert.Equal(["specs.interface"], Validate(ComponentType.Storage, new StorageSpec((StorageInterface)42)));
    }

    private static string[] Validate(ComponentType type, ComponentSpec? spec)
    {
        var errors = new ValidationErrors();
        ComponentSpecValidator.Validate(type, spec, errors);
        return errors.ToDictionary().Keys.Order().ToArray();
    }
}
