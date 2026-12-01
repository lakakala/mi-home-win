using MiHomeWin.Protocol.Cloud;

namespace MiHomeWin.Core.Services;

/// <summary>
/// Persists Xiaomi Cloud login credentials across application launches.
/// </summary>
public interface ICredentialStore
{
    Task<MiCloudCredentials?> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(MiCloudCredentials credentials, CancellationToken cancellationToken = default);
    Task ClearAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// In-memory credential store for unit tests and non-persistent hosts.
/// </summary>
public sealed class InMemoryCredentialStore : ICredentialStore
{
    private MiCloudCredentials? _credentials;

    public InMemoryCredentialStore(MiCloudCredentials? initial = null)
    {
        _credentials = initial;
    }

    public Task<MiCloudCredentials?> LoadAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(_credentials);

    public Task SaveAsync(MiCloudCredentials credentials, CancellationToken cancellationToken = default)
    {
        _credentials = credentials;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        _credentials = null;
        return Task.CompletedTask;
    }
}
