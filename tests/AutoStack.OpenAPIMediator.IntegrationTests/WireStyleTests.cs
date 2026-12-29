using System.Net.Http.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("matrixpathCompactString/;item=red", null, "red")]
    [InlineData("matrixpathCompactArray/;item=red,tan", null, "red|tan")]
    [InlineData("matrixpathCompactObject/;item=x,1,y,2", null, "1|2")]
    [InlineData("matrixpathExplodedString/;item=red", null, "red")]
    [InlineData("matrixpathExplodedArray/;item=red;item=tan", null, "red|tan")]
    [InlineData("matrixpathExplodedObject/;x=1;y=2", null, "1|2")]
    [InlineData("labelpathCompactString/.red", null, "red")]
    [InlineData("labelpathCompactArray/.red,tan", null, "red|tan")]
    [InlineData("labelpathCompactObject/.x,1,y,2", null, "1|2")]
    [InlineData("labelpathExplodedString/.red", null, "red")]
    [InlineData("labelpathExplodedArray/.red.tan", null, "red|tan")]
    [InlineData("labelpathExplodedObject/.x=1.y=2", null, "1|2")]
    [InlineData("simpleheaderCompactString", "red", "red")]
    [InlineData("simpleheaderCompactArray", "red,tan", "red|tan")]
    [InlineData("simpleheaderCompactObject", "x,1,y,2", "1|2")]
    [InlineData("simpleheaderExplodedString", "red", "red")]
    [InlineData("simpleheaderExplodedArray", "red,tan", "red|tan")]
    [InlineData("simpleheaderExplodedObject", "x=1,y=2", "1|2")]
    [InlineData("simplepathCompactString/red", null, "red")]
    [InlineData("simplepathCompactArray/red,tan", null, "red|tan")]
    [InlineData("simplepathCompactObject/x,1,y,2", null, "1|2")]
    [InlineData("simplepathExplodedString/red", null, "red")]
    [InlineData("simplepathExplodedArray/red,tan", null, "red|tan")]
    [InlineData("simplepathExplodedObject/x=1,y=2", null, "1|2")]
    [InlineData("formqueryCompactString?item=red", null, "red")]
    [InlineData("formqueryCompactArray?item=red,tan", null, "red|tan")]
    [InlineData("formqueryCompactObject?item=x,1,y,2", null, "1|2")]
    [InlineData("formqueryExplodedString?item=red", null, "red")]
    [InlineData("formqueryExplodedArray?item=red&item=tan", null, "red|tan")]
    [InlineData("formqueryExplodedObject?x=1&y=2", null, "1|2")]
    [InlineData("spaceDelimitedqueryCompactArray?item=red%20tan", null, "red|tan")]
    [InlineData("spaceDelimitedqueryCompactObject?item=x%201%20y%202", null, "1|2")]
    [InlineData("pipeDelimitedqueryCompactArray?item=red%7Ctan", null, "red|tan")]
    [InlineData("pipeDelimitedqueryCompactObject?item=x%7C1%7Cy%7C2", null, "1|2")]
    [InlineData("deepObjectqueryExplodedObject?item%5Bx%5D=1&item%5By%5D=2", null, "1|2")]
    [InlineData("formqueryCompactArray?item=a%2Cb,c", null, "a,b|c")]
    [InlineData("deepObjectqueryExplodedObject", null, "missing")]
    [InlineData("nested?filter[items][0][sku]=a%2Bb&filter[items][0][limits][counts]=2&filter[items][0][limits][counts]=5", null, "a+b:2,5")]
    [InlineData("nested?filter[items][1][sku]=b&filter[items][0][sku]=a&filter[items][1][limits][counts][0]=8&filter[items][0][limits][counts][1]=3&filter[items][0][limits][counts][0]=2", null, "a:2,3|b:8")]
    public async Task Reads_wire_examples(string path, string? header, string expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/catalog/wire/" + path);
        if (header != null) request.Headers.Add("item", header);
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal(expected, await response.Content.ReadFromJsonAsync<string>());
        Assert.Equal(before + 1, Dispatches);
    }

    [Theory]
    [InlineData("matrixpathExplodedArray/;item=red;other=tan")]
    [InlineData("matrixpathCompactString/;item=red;item=tan")]
    [InlineData("matrixpathExplodedString/;item=red;item=red")]
    [InlineData("formqueryCompactString?item=red&item=red")]
    [InlineData("formqueryExplodedString?item=red&ITEM=tan")]
    [InlineData("formqueryExplodedString?item=&%69tem=red")]
    [InlineData("formqueryCompactArray?item=red&ITEM=tan")]
    [InlineData("matrixpathCompactString/red")]
    [InlineData("labelpathExplodedString/red")]
    [InlineData("labelpathExplodedObject/.x=1.x=2")]
    [InlineData("simplepathCompactObject/x,1,y")]
    [InlineData("simplepathExplodedObject/x=1,y=nan")]
    [InlineData("formqueryCompactArray?item=a,b&item=c")]
    [InlineData("formqueryExplodedObject?x=1&x=2")]
    [InlineData("deepObjectqueryExplodedObject?item[x]=1&item[x]=2")]
    [InlineData("deepObjectqueryExplodedObject?item[x]=false")]
    [InlineData("deepObjectqueryExplodedObject?item[]=1")]
    [InlineData("nested")]
    [InlineData("nested?filter[items][2147483647][sku]=a")]
    [InlineData("nested?filter[items][0][sku]=a&filter[items][0][limits][counts]=0")]
    [InlineData("nested?filter[items][0][sku]=a&filter[items][0][limits][counts][1]=3")]
    [InlineData("nested?filter[items][0][sku]=a&filter[items][0][limits][counts]=3&filter[items][0][limits][counts][0]=4")]
    [InlineData("nested?filter[items][0][sku]=a&filter[items][0][sku]=b&filter[items][0][limits][counts]=3")]
    [InlineData("nested?filter[items][0][sku]=a&filter[items][0][limits][counts]=3&filter[unknown]=1")]
    [InlineData("nested?filter[items][][sku]=a")]
    [InlineData("nested?filter[items][0][sku]=a&filter[items][0][limits][counts]=oops")]
    [InlineData("spaceDelimitedqueryCompactObject?item=x%201%20y")]
    [InlineData("pipeDelimitedqueryCompactObject?item=x%7C1%7Cx%7C1")]
    public async Task Rejects_malformed_wire_values(string path) =>
        await Send("GET", "/api/catalog/wire/" + path, 400, dispatched: 0);
}
