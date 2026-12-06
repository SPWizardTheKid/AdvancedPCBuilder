using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Tests.Fixtures;

namespace AdvancedPCBuilder.Core.Tests.Application;

public class TenantSettingsServiceTests
{
    private readonly FakeTenantSettingsStore _store = new();
    private readonly TenantSettingsService _service;

    public TenantSettingsServiceTests()
    {
        _service = new TenantSettingsService(_store);
    }

    [Theory]
    [InlineData(0, 0)]      // lowest allowed values
    [InlineData(25, 10)]
    [InlineData(100, 50)]   // highest allowed values
    public async Task ValidValues_AreSaved(int margin, int headroom)
    {
        ValidationResult<PowerPolicy> result = await _service.UpdateAsync(margin, headroom);

        Assert.True(result.IsValid);
        Assert.Equal(new PowerPolicy(margin, headroom), _store.Policy);
    }

    [Theory]
    [InlineData(-1, 10, "safetyMarginPercent")]
    [InlineData(101, 10, "safetyMarginPercent")]
    [InlineData(20, -1, "warningHeadroomPercent")]
    [InlineData(20, 51, "warningHeadroomPercent")]
    public async Task OutOfRange_IsError_AndNothingIsSaved(int margin, int headroom, string field)
    {
        ValidationResult<PowerPolicy> result = await _service.UpdateAsync(margin, headroom);

        Assert.Equal([field], result.Errors.Keys);
        Assert.Equal(TestComponents.SpecPolicy, _store.Policy);
    }

    [Fact]
    public async Task MissingValues_BothReported()
    {
        ValidationResult<PowerPolicy> result = await _service.UpdateAsync(null, null);

        Assert.Equal(["safetyMarginPercent", "warningHeadroomPercent"], result.Errors.Keys.Order());
    }
}
