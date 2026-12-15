using NetAgent.ProxyManager.Core.Models;

namespace NetAgent.ProxyManager.Core.Interfaces;

public interface IBackendConnectionProbe
{
    /// <summary>
    /// Walks the path to the API server one step at a time (name lookup, TCP, TLS) and reports the
    /// first step that fails. Never throws for a network failure: the failure is the result.
    /// </summary>
    Task<BackendConnectionDiagnosis> ProbeAsync(CancellationToken cancellationToken);
}
