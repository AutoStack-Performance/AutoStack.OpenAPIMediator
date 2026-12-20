using Store.Sales;
using Store.Commands;
using Store.Queries;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed class MessageDependencyTests
{
    [Theory]
    [InlineData(typeof(GetOrderQuery))]
    [InlineData(typeof(ChangeOrderStatusCommand))]
    public void Message_assembly_has_no_AspNetCore_dependencies(Type message)
    {
        Assert.DoesNotContain(message.Assembly.GetReferencedAssemblies(),
            name => name.Name!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }
}
