using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NetAgent.ProxyManager.Core.Models;
using NetAgent.ProxyManager.Core.Services;
using NetAgent.ProxyManager.Infrastructure.Api;
using NetAgent.ProxyManager.Infrastructure.Logging;
using NetAgent.ProxyManager.Infrastructure.Storage;

namespace NetAgent.ProxyManager.Tests;

public sealed class BackendConnectionProbeTests
{
    [Fact]
    public async Task Probe_ShouldReportReachable_WhenTheServerAcceptsTheConnection()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var diagnosis = await CreateProbe($"http://127.0.0.1:{port}/api").ProbeAsync(CancellationToken.None);

        diagnosis.Stage.Should().Be(BackendConnectionStage.Reachable);
    }

    [Fact]
    public async Task Probe_ShouldReportConnectBlocked_WhenNothingAnswersOnTheAddress()
    {
        // Bind then release a port so the address is valid but nothing is listening on it.
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        var diagnosis = await CreateProbe($"http://127.0.0.1:{port}/api").ProbeAsync(CancellationToken.None);

        diagnosis.Stage.Should().Be(BackendConnectionStage.ConnectBlocked);
        diagnosis.Detail.Should().Contain("tcp 127.0.0.1");
    }

    [Fact]
    public async Task Probe_ShouldReportDnsFailed_WhenTheNameDoesNotExist()
    {
        // ".invalid" is reserved (RFC 2606) and can never resolve.
        var diagnosis = await CreateProbe("https://proxymanager-probe.invalid/api").ProbeAsync(CancellationToken.None);

        diagnosis.Stage.Should().Be(BackendConnectionStage.DnsFailed);
    }

    [Fact]
    public async Task Probe_ShouldReportTlsBlocked_WhenTheSecureHandshakeIsCutOff()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            // Accept, then hang up without speaking TLS: what an HTTPS-scanning firewall looks like.
        });

        var diagnosis = await CreateProbe($"https://127.0.0.1:{port}/api").ProbeAsync(CancellationToken.None);
        await server;

        diagnosis.Stage.Should().Be(BackendConnectionStage.TlsBlocked);
    }

    [Theory]
    [InlineData(BackendConnectionStage.DnsFailed, "DNS")]
    [InlineData(BackendConnectionStage.ConnectBlocked, "proxy hoặc VPN")]
    [InlineData(BackendConnectionStage.TlsBlocked, "diệt virus")]
    [InlineData(BackendConnectionStage.Reachable, "phản hồi chậm")]
    public void Describe_ShouldGiveAdviceThatMatchesTheFailedStep(BackendConnectionStage stage, string expected)
    {
        var message = BackendConnectionMessages.Describe(
            new BackendConnectionDiagnosis(stage, "api.example.test", "203.0.113.5", "detail"));

        message.Should().Contain(expected);
        message.Should().Contain($"[{stage}] api.example.test 203.0.113.5 detail");
        message.Should().NotContain("Phiên đăng nhập");
    }

    private static BackendConnectionProbe CreateProbe(string baseUrl)
    {
        var root = Path.Combine(Path.GetTempPath(), "ProxyManager.Tests", Guid.NewGuid().ToString("N"));
        var logger = new FileLogger(new AppDataPaths(root), new LoggerSanitizer());
        return new BackendConnectionProbe(Options.Create(new BackendApiOptions { BaseUrl = baseUrl }), logger);
    }
}
