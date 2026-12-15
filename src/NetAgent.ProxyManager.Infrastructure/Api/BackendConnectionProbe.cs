using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using NetAgent.ProxyManager.Core.Interfaces;
using NetAgent.ProxyManager.Core.Models;
using NetAgent.ProxyManager.Infrastructure.Logging;

namespace NetAgent.ProxyManager.Infrastructure.Api;

/// <summary>
/// "Không kết nối được máy chủ" has several unrelated causes (DNS, a firewall dropping packets,
/// an antivirus breaking HTTPS) and each needs different advice. This walks the same path the API
/// client takes, from inside the same process, so whatever blocks the client blocks this too.
/// </summary>
public sealed class BackendConnectionProbe(IOptions<BackendApiOptions> options, FileLogger logger)
    : IBackendConnectionProbe
{
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(6);
    private const int MaxAddresses = 2;

    public async Task<BackendConnectionDiagnosis> ProbeAsync(CancellationToken cancellationToken)
    {
        var diagnosis = await ProbeCoreAsync(cancellationToken);
        try
        {
            await logger.ErrorAsync(
                $"API connection probe: stage={diagnosis.Stage} host={diagnosis.Host} " +
                $"addresses={diagnosis.Addresses} detail={diagnosis.Detail}",
                cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The log is a convenience; a full disk must not hide the diagnosis from the user.
        }

        return diagnosis;
    }

    private async Task<BackendConnectionDiagnosis> ProbeCoreAsync(CancellationToken cancellationToken)
    {
        var uri = new Uri(options.Value.BaseUrl);
        var host = uri.Host;
        var port = uri.Port;
        var useTls = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

        IPAddress[] addresses;
        try
        {
            addresses = await RunStepAsync(token => Dns.GetHostAddressesAsync(host, token), cancellationToken);
        }
        catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
        {
            return new BackendConnectionDiagnosis(BackendConnectionStage.DnsFailed, host, string.Empty, Describe(ex));
        }

        if (addresses.Length == 0)
        {
            return new BackendConnectionDiagnosis(BackendConnectionStage.DnsFailed, host, string.Empty, "no addresses");
        }

        var addressText = string.Join(",", addresses.Select(address => address.ToString()));
        var lastFailure = new BackendConnectionDiagnosis(
            BackendConnectionStage.ConnectBlocked, host, addressText, string.Empty);

        foreach (var address in addresses.Take(MaxAddresses))
        {
            using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await RunStepAsync(
                    async token =>
                    {
                        await socket.ConnectAsync(new IPEndPoint(address, port), token);
                        return true;
                    },
                    cancellationToken);
            }
            catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
            {
                lastFailure = lastFailure with
                {
                    Stage = BackendConnectionStage.ConnectBlocked,
                    Detail = $"tcp {address}:{port} {Describe(ex)}"
                };
                continue;
            }

            if (!useTls)
            {
                return new BackendConnectionDiagnosis(BackendConnectionStage.Reachable, host, addressText, string.Empty);
            }

            try
            {
                await using var stream = new NetworkStream(socket, ownsSocket: false);
                await using var ssl = new SslStream(stream, leaveInnerStreamOpen: true);
                await RunStepAsync(
                    async token =>
                    {
                        await ssl.AuthenticateAsClientAsync(
                            new SslClientAuthenticationOptions { TargetHost = host },
                            token);
                        return true;
                    },
                    cancellationToken);
                return new BackendConnectionDiagnosis(BackendConnectionStage.Reachable, host, addressText, string.Empty);
            }
            catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
            {
                lastFailure = lastFailure with
                {
                    Stage = BackendConnectionStage.TlsBlocked,
                    Detail = $"tls {address}:{port} {Describe(ex)}"
                };
            }
        }

        return lastFailure;
    }

    private static async Task<T> RunStepAsync<T>(
        Func<CancellationToken, Task<T>> step,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StepTimeout);
        try
        {
            return await step(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"no answer after {StepTimeout.TotalSeconds:0}s");
        }
    }

    // A cancellation the caller asked for is not a diagnosis and must keep propagating.
    private static bool IsNetworkFailure(Exception exception, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested &&
        exception is SocketException or IOException or TimeoutException
            or System.Security.Authentication.AuthenticationException;

    private static string Describe(Exception exception) =>
        exception is SocketException socket
            ? $"{socket.SocketErrorCode}"
            : $"{exception.GetType().Name}: {exception.Message}";
}
