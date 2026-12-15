namespace NetAgent.ProxyManager.Core.Models;

public enum BackendConnectionStage
{
    /// <summary>Name lookup, TCP and TLS all worked: the server itself answered slowly or not at all.</summary>
    Reachable,

    /// <summary>The machine could not turn the server name into an address.</summary>
    DnsFailed,

    /// <summary>The address is known but nothing answers on it: something drops the connection.</summary>
    ConnectBlocked,

    /// <summary>TCP connects but the secure handshake does not finish: HTTPS is being interfered with.</summary>
    TlsBlocked
}

public sealed record BackendConnectionDiagnosis(
    BackendConnectionStage Stage,
    string Host,
    string Addresses,
    string Detail);
