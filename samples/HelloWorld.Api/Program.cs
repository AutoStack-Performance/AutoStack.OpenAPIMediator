using Greetings;
using Greetings.Queries;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMediator(options => options.Assemblies = [typeof(SayHelloQuery)]);
builder.Services.AddHelloJson();

var app = builder.Build();
app.MapHelloEndpoints();
app.Run();
