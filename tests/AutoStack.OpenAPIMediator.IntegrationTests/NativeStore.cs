using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

// A new child per fixture keeps the in-memory store isolated just like StoreHost.Create.
internal sealed class NativeStore : IAsyncDisposable
{
    private static string? Executable => Environment.GetEnvironmentVariable("OAM_NATIVE_STORE");
    public static bool Enabled => !string.IsNullOrWhiteSpace(Executable);
    private static readonly Lock TraceLock = new();
    private readonly Process process = new();
    private readonly StringBuilder output = new();
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string? certificatePath;
    public Uri Http { get; private set; } = null!;
    public Uri? Https { get; private set; }
    public int Dispatches { get; private set; }

    public NativeStore(bool applications = false, X509Certificate2? server = null,
        string? account = null, string? transport = null, string? credential = null, bool customIdentity = false)
    {
        var exe = Path.GetFullPath(Executable!);
        if (!File.Exists(exe) || File.Exists(Path.ChangeExtension(exe, ".runtimeconfig.json")))
            throw new InvalidOperationException("OAM_NATIVE_STORE must point to a published native executable.");
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var env = start.Environment;
        env["DOTNET_ENVIRONMENT"] = "Development";
        env["ASPNETCORE_ENVIRONMENT"] = "Development";
        env["ASPNETCORE_URLS"] = server == null ? "http://127.0.0.1:0" : "http://127.0.0.1:0;https://127.0.0.1:0";
        env["Logging__LogLevel__Default"] = "Warning";
        env["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
        env["Store__Diagnostics"] = "true";
        env["Exchange__AllowApplicationTokens"] = applications.ToString();
        if (customIdentity)
        {
            env["Exchange__IdentityTypeClaim"] = "actor";
            env["Exchange__ApplicationIdentityType"] = "service";
            env["Exchange__UserIdentityType"] = "human";
        }
        if (server != null || applications)
        {
            foreach (var scheme in new[] { "Shop", "Directory", "Bearer", "Partner" })
            {
                env[scheme + "__Audience"] = "store-api";
                var prefix = "Authentication__Schemes__" + scheme + "__";
                env[prefix + "ValidIssuer"] = scheme;
                env[prefix + "SigningKeys__0__Issuer"] = scheme;
                env[prefix + "SigningKeys__0__Value"] = SecurityHost.SigningKeyBase64;
            }
        }
        if (server != null)
        {
            var password = Guid.NewGuid().ToString("N");
            var pfx = server.Export(X509ContentType.Pfx, password);
            certificatePath = Path.GetTempFileName();
            File.WriteAllBytes(certificatePath, pfx);
            env["Kestrel__Certificates__Default__Path"] = certificatePath;
            env["Kestrel__Certificates__Default__Password"] = password;
            env["Certificate__ClientSha256"] = account;
            env["Certificate__AdditionalTransportPin"] = transport;
            env["Legacy__Credential"] = credential;
        }
        process.StartInfo = start;
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => ready.TrySetException(new InvalidOperationException("Store exited during startup."));
        process.OutputDataReceived += Observe;
        process.ErrorDataReceived += Observe;
    }

    private void Observe(object sender, DataReceivedEventArgs args)
    {
        if (args.Data is not { } line) return;
        lock (output)
        {
            if (output.Length < 16000) output.AppendLine(line);
            const string marker = "Now listening on: ";
            var index = line.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0) return;
            var uri = new Uri(line[(index + marker.Length)..].Trim());
            if (uri.Scheme == "https") Https = uri;
            else Http = uri;
            if (Http != null && (certificatePath == null || Https != null)) ready.TrySetResult();
        }
    }

    public async Task StartAsync()
    {
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try { await ready.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (Exception ex)
        {
            await DisposeAsync();
            throw new InvalidOperationException(output.ToString(), ex);
        }
    }

    public void ObserveResponse(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("X-Store-Dispatches", out var values))
            throw new InvalidOperationException($"Native response {response.StatusCode} missing diagnostics. {output}");
        if (response.Headers.GetValues("X-Store-DynamicCode").Single() != bool.FalseString)
            throw new InvalidOperationException("The requested native test connected to a dynamic-code runtime.");
        Dispatches = int.Parse(values.Single(), System.Globalization.CultureInfo.InvariantCulture);
        if (response.IsSuccessStatusCode && Environment.GetEnvironmentVariable("OAM_NATIVE_TRACE") is { Length: > 0 } trace)
        {
            var request = response.RequestMessage!;
            lock (TraceLock) File.AppendAllText(trace, $"{request.Method} {request.RequestUri!.AbsolutePath}\n");
        }

    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
        }
        finally
        {
            process.Dispose();
            if (certificatePath != null) File.Delete(certificatePath);
        }
    }
    private bool disposed;
}
