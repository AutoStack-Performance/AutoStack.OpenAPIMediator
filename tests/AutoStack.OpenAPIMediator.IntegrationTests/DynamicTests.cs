using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("""{"count":12}""", 204)]
    [InlineData("""{"count":7}""", 400)]
    [InlineData("""{"count":0}""", 400)]
    [InlineData("""{"count":"6"}""", 400)]
    [InlineData("""{}""", 400)]
    public async Task Custom_vocabulary(string json, int status) =>
        await Send("POST", "/api/catalog/packs", status, json, dispatched: status == 204 ? 1 : 0);

    [Theory]
    [InlineData("""{"sku":"a"}""", 204)]
    [InlineData("""{"sku":"a","children":[{"sku":"b","children":[{"sku":"c"}]}]}""", 204)]
    [InlineData("""{"sku":"a","children":[{}]}""", 400)]
    [InlineData("""{"sku":"a","children":[{"sku":"b","children":[{"sku":""}]}]}""", 400)]
    [InlineData("""{"sku":"a","children":[1]}""", 400)]
    public async Task Dynamic_scope_across_files(string json, int status) =>
        await Send("POST", "/api/catalog/tree", status, json, dispatched: status == 204 ? 1 : 0);
}
