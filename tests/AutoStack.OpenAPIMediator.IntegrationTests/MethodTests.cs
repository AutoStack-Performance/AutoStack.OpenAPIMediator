using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public async Task Head_inherits_security_and_reports_count_without_a_body()
    {
        await Send("HEAD", "orders", 401, role: null, dispatched: 0);
        var empty = await Send("HEAD", "orders", 200, role: "reader");
        Assert.Equal("0", empty.Headers.GetValues("X-Count").Single());
        await Send("POST", "orders", 201, Valid);
        var one = await Send("HEAD", "orders", 200, role: "reader");
        Assert.Equal("1", one.Headers.GetValues("X-Count").Single());
        Assert.Empty(await one.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Options_announces_methods_and_clears_root_security()
    {
        var response = await Send("OPTIONS", "orders", 204, role: null);
        Assert.Equal(new[] { "GET", "HEAD", "POST", "OPTIONS" }, response.Content.Headers.Allow);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Excluded_protocols_are_not_inadvertently_mapped()
    {
        await Send("TRACE", "examples/diagnostics", 404, dispatched: 0);
        await Send("POST", "partners/one/two", 404, dispatched: 0);
        await Send("POST", "inventoryAdjusted", 404, dispatched: 0);
    }
}
