#:project ../../samples/Store.Api/Store.Api.csproj
#:property PublishAot=false
#:sdk Microsoft.NET.Sdk.Web
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Hosting;

const string row = "{\"id\":1,\"title\":\"abc\"}\n";
const int parallel = 16, rows = 2048, waves = 6;
var probe = new DisconnectProbe();
await using var host = StoreHost.Create(["--environment", "Development", "--urls", "http://127.0.0.1:0",
    "--Logging:LogLevel:Default", "None"], services => services.AddSingleton<IStartupFilter>(probe));
await host.StartAsync();
var address = new Uri(host.Urls.Single());
using var client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(60) };
client.DefaultRequestHeaders.Add("X-Store-Role", "reader");
client.DefaultRequestHeaders.Add("Accept", "application/jsonl");
var payload = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(row, rows)));
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
var token = timeout.Token;
async Task CompleteStream()
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "/api/exchange/relay");
    request.Content = new ByteArrayContent(payload);
    request.Content.Headers.ContentType = new("application/x-ndjson");
    using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
    response.EnsureSuccessStatusCode();
    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(token));
    for (int i = 0; i < rows; ++i)
        if (await reader.ReadLineAsync(token) != row.TrimEnd()) throw new Exception($"Row {i} differs");
    if (await reader.ReadLineAsync(token) != null) throw new Exception("Extra rows");
}
async Task Disconnect()
{
    using var socket = new TcpClient();
    await socket.ConnectAsync(address.Host, address.Port, token);
    using var stream = socket.GetStream();
    string request = $"POST /api/exchange/relay HTTP/1.1\r\nHost: {address.Authority}\r\n" +
        "X-Store-Role: reader\r\nAccept: application/jsonl\r\nContent-Type: application/x-ndjson\r\n" +
        $"Transfer-Encoding: chunked\r\nX-Probe: abort\r\n\r\n{row.Length:x}\r\n{row}\r\n";
    await stream.WriteAsync(Encoding.ASCII.GetBytes(request), token);
    using var reader = new StreamReader(stream);
    if (!(await reader.ReadLineAsync(token))!.Contains(" 200 ")) throw new Exception("Duplex failed");
    // Reset the connection during upload, after the first response has arrived.
    while (await reader.ReadLineAsync(token) is { } line)
        if (line == row.TrimEnd())
        {
            socket.LingerState = new LingerOption(true, 0);
            return;
        }
    throw new Exception("No early response");
}
await Task.WhenAll(Enumerable.Range(0, parallel).Select(_ => CompleteStream()));
var baseline = GC.GetTotalMemory(true);
var allocated = GC.GetTotalAllocatedBytes();
Console.WriteLine($"Warm live bytes {baseline}");
for (int wave = 1; wave <= waves; wave++)
{
    await Task.WhenAll(Enumerable.Range(0, parallel).Select(_ => CompleteStream())
        .Concat(Enumerable.Range(0, parallel).Select(_ => Disconnect())));
    using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    while (Volatile.Read(ref probe.Aborted) < wave * parallel || Volatile.Read(ref probe.Active) != 0)
    {
        if (drain.IsCancellationRequested)
            throw new Exception($"Drain timeout {probe.Active} active {probe.Aborted} cancelled");
        await Task.Delay(25, token);
    }
    if (probe.Aborted != wave * parallel) throw new Exception("Unexpected disconnect count");
    using var process = System.Diagnostics.Process.GetCurrentProcess();
    Console.WriteLine($"Wave {wave} aborted {probe.Aborted}, active {probe.Active}, live bytes {GC.GetTotalMemory(true)}, " +
        $"total allocated since warmup {GC.GetTotalAllocatedBytes() - allocated}, peak working set {process.PeakWorkingSet64}");
}
await CompleteStream();
Console.WriteLine($"Verified {parallel * waves * rows} rows and recovery");
await host.StopAsync();

sealed class DisconnectProbe : IStartupFilter
{
    public int Active, Aborted;
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (http, run) =>
        {
            Interlocked.Increment(ref Active);
            if (http.Request.Headers.ContainsKey("X-Probe"))
                http.RequestAborted.Register(() => Interlocked.Increment(ref Aborted));
            try { await run(); }
            finally { Interlocked.Decrement(ref Active); }
        });
        next(app);
    };
}
