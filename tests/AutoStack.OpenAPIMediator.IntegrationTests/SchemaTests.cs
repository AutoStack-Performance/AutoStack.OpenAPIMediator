using System.Net.Http.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("""[{"code":"a","rank":1},{"rank":1,"code":"a"}]""", 400)]
    [InlineData("""[{"code":"a","rank":1},{"rank":2,"code":"a"}]""", 200)]
    [InlineData("""[{"code":"a"},{"rank":2}]""", 400)]
    public async Task Schema_unique_object_items(string bins, int status) =>
        await Send("POST", "/api/catalog/classify", status,
            $$$"""{"amount":6,"destination":{"station":"main"},"bins":{{{bins}}}}""", dispatched: status == 200 ? 1 : 0);

    [Theory]
    [InlineData(6, """{"station":"main"}""", "6|6|main")]
    [InlineData(5, """{"address":"street"}""", "5||street")]
    [InlineData(2, """{"station":"main"}""", "|2|main")]
    [InlineData(3, """{"station":"main"}""", null)]
    [InlineData(6, """{"station":"main","address":"street"}""", null)]
    [InlineData(6, """{}""", null)]
    [InlineData(6, """{"station":""}""", null)]
    public async Task Schema_typed_alternatives(int amount, string destination, string? expected)
    {
        var body = $$"""{"amount":{{amount}},"destination":{{destination}}}""";
        using var response = await Send("POST", "/api/catalog/classify", expected == null ? 400 : 200, body,
            dispatched: expected == null ? 0 : 1);
        if (expected != null) Assert.Equal(expected, await response.Content.ReadFromJsonAsync<string>());
    }

    [Theory]
    [InlineData("{}", 400)]
    [InlineData("""{"mode":"pickup","station":"Main","labels":["priority"]}""", 204)]
    [InlineData("""{"mode":"delivery","address":"Main","labels":["priority","priority"]}""", 204)]
    [InlineData("""{"mode":"pickup","address":"Main","labels":["priority"]}""", 400)]
    [InlineData("""{"mode":"delivery","station":"Main","labels":["priority"]}""", 400)]
    [InlineData("""{"mode":"pickup","station":"Main","address":"Main","labels":["priority"]}""", 400)]
    [InlineData("""{"mode":"pickup","station":"Main","labels":["priority","priority","priority"]}""", 400)]
    [InlineData("""{"mode":"pickup","station":"Main","labels":["ordinary"]}""", 400)]
    public async Task Schema_conditionals_and_contains(string body, int status) =>
        await Send("POST", "/api/catalog/manifest", status, body, dispatched: status == 204 ? 1 : 0);

    [Theory]
    [InlineData("\"owner\":\"bob\",\"attachment\":\"e30=\"", 204)]
    [InlineData("\"attachment\":\"e30=\"", 400)]
    [InlineData("\"owner\":\"Bob\"", 400)]
    [InlineData("\"child\":{\"mode\":\"pickup\",\"labels\":[\"priority\"],\"station\":\"A\"}", 400)]
    [InlineData("\"owner\":\"bob\",\"child\":{\"mode\":\"pickup\",\"labels\":[\"priority\"],\"station\":\"A\"}", 204)]
    [InlineData("\"owner\":\"bob\",\"child\":{}", 400)]
    [InlineData("\"x-region\":1", 204)]
    [InlineData("\"x-region\":false", 400)]
    [InlineData("\"x-A\":1", 400)]
    [InlineData("\"unknown\":1", 400)]
    [InlineData("\"extra\":{}", 204)]
    [InlineData("\"forbidden\":false", 400)]
    [InlineData("\"location\":[1,2]", 204)]
    [InlineData("\"location\":[1,2,3]", 400)]
    [InlineData("\"location\":[1,false]", 400)]
    public async Task Schema_nested_dependencies_and_evaluation(string field, int status) =>
        await Send("POST", "/api/catalog/manifest", status,
            "{\"mode\":\"pickup\",\"station\":\"Main\",\"labels\":[\"priority\"]," + field + "}", dispatched: status == 204 ? 1 : 0);

    [Theory]
    [InlineData(6, "[[1,\"a\"]]", 204)]
    [InlineData(5, "[[1,\"a\"]]", 204)]
    [InlineData(2, "[[1,\"a\"]]", 204)]
    [InlineData(3, "[[1,\"a\"]]", 400)]
    [InlineData(6, "[[1,\"a\"],[2,3]]", 400)]
    [InlineData(6, "[[1]]", 400)]
    [InlineData(6, "[[1,\"a\",true]]", 400)]
    [InlineData(6, "[]", 400)]
    public async Task Schema_overlapping_anyof_and_nested_tuple(int value, string pairs, int status) =>
        await Send("POST", "/api/catalog/matching", status,
            "{\"value\":" + value + ",\"pairs\":" + pairs + "}", dispatched: status == 204 ? 1 : 0);
}
