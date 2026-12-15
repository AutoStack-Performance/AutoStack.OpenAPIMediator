using System.Net.Http.Json;
using System.Text.Json;
using Store.Models;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("""{"selector":"current"}""", 200)]
    [InlineData("""{"selector":"11ab0c44-794a-4055-a53a-e68897f70265"}""", 200)]
    [InlineData("""{"selector":"unknown"}""", 400)]
    [InlineData("""{"selector":null}""", 400)]
    [InlineData("""{"channel":null}""", 200)]
    [InlineData("""{"channel":"ok"}""", 200)]
    [InlineData("""{"channel":"x"}""", 400)]
    [InlineData("""{"shipment":{"mode":"Pickup","station":"AB"}}""", 200)]
    [InlineData("""{"shipment":{"priority":2,"mode":"Courier"}}""", 200)]
    [InlineData("""{"shipment":{"mode":"Courier","priority":0}}""", 400)]
    [InlineData("""{"shipment":{"mode":"Pickup","station":"a"}}""", 400)]
    [InlineData("""{"shipment":{"mode":"Courier","station":"AB"}}""", 400)]
    [InlineData("""{"shipment":{"Mode":"Pickup","station":"AB"}}""", 400)]
    [InlineData("""{"shipment":{"mode":"Pickup","Mode":"Courier","station":"AB"}}""", 400)]
    public async Task Search_uses_disjoint_literals_and_implicit_discriminators(string payload, int status) =>
        await Send("POST", "orders/search", status, payload, dispatched: status == 200 ? 1 : 0);

    [Theory]
    [InlineData(null, 400)]
    [InlineData("null", 200)]
    [InlineData("\"\"", 200)]
    [InlineData("\"abcd\"", 200)]
    [InlineData("\"abcde\"", 400)]
    [InlineData("false", 400)]
    [InlineData("1", 400)]
    [InlineData("{}", 400)]
    public async Task Required_nullable_json(string? body, int status)
    {
        var response = await Send("PUT", "checks/remark", status, body, dispatched: status == 200 ? 1 : 0);
        if (status == 200)
        {
            Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal(body, await response.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("""{"channel":"email","address":"team@example.org"}""", 200)]
    [InlineData("""{"extension":100,"channel":"desk"}""", 200)]
    [InlineData("""{"channel":"desk","extension":999}""", 200)]
    [InlineData("""{"channel":"email","address":"bad"}""", 400)]
    [InlineData("""{"channel":"desk","extension":99}""", 400)]
    [InlineData("""{"channel":"desk","extension":1000}""", 400)]
    [InlineData("""{"channel":"desk","extension":150,"address":"team@example.org"}""", 400)]
    [InlineData("""{"channel":"email","channel":"desk","extension":150}""", 400)]
    [InlineData("""{"extension":200}""", 400)]
    [InlineData("""{"channel":"other"}""", 400)]
    [InlineData("""{"channel":null}""", 400)]
    [InlineData("""{"channel":0}""", 400)]
    [InlineData("null", 400)]
    public async Task Discriminated_anyOf(string body, int status)
    {
        var response = await Send("POST", "checks/contact", status, body, role: "reader", dispatched: status == 200 ? 1 : 0);
        if (status == 200)
        {
            using var actual = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            using var expected = JsonDocument.Parse(body);
            Assert.True(JsonElement.DeepEquals(expected.RootElement, actual.RootElement));
            Assert.Single(actual.RootElement.EnumerateObject(), p => p.NameEquals("channel"));
        }
    }

    [Fact]
    public void Computed_discriminator_round_trips_once()
    {
        Shipment shipment = new Pickup { Station = "ABC" };
        var json = JsonSerializer.Serialize(shipment);
        Assert.Equal("ABC", Assert.IsType<Pickup>(JsonSerializer.Deserialize<Shipment>(json)).Station);
        Assert.Single(JsonDocument.Parse(json).RootElement.EnumerateObject(), p => p.NameEquals("mode"));
    }

    [Fact]
    public async Task Array_constraints_use_runes_and_nested_paths()
    {
        await Send("POST", "orders", 201, """{"reference":"abc","quantity":100,"tags":["😀😀"]}""");
        foreach (var tags in new[] { "[null]", "[\"😀\"]", "[\"aa\",\"bb\",\"cc\",\"dd\"]" })
            await Send("POST", "orders", 400, """{"reference":"abc","quantity":1,"tags":TAGS}""".Replace("TAGS", tags), dispatched: 0);
        var response = await Send("POST", "orders", 400, """{"reference":"!","quantity":-1}""", dispatched: 0);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(2, errors.EnumerateObject().Count());
    }
}
