using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiHomeWin.Core.Services;
using MiHomeWin.Protocol.Cloud;

namespace MiHomeWin.App.Services;

/// <summary>
/// Persists Xiaomi Cloud credentials encrypted with Windows DPAPI (CurrentUser scope).
/// </summary>
public sealed class DpapiCredentialStore : ICredentialStore
{
    private static readonly byte[] Entropy = "MiHomeWin.CloudCredentials.v1"u8.ToArray();
    private readonly string _filePath;

    public DpapiCredentialStore(string? filePath = null)
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MiHomeWin");
        _filePath = filePath ?? Path.Combine(baseDir, "mi_credentials.bin");
    }

    public async Task<MiCloudCredentials?> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        try
        {
            var protectedBytes = await File.ReadAllBytesAsync(_filePath, cancellationToken);
            if (protectedBytes.Length == 0) return null;

            var plainBytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            var json = Encoding.UTF8.GetString(plainBytes);
            var creds = JsonSerializer.Deserialize<MiCloudCredentials>(json);
            return creds is { IsValid: true } ? creds : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveAsync(MiCloudCredentials credentials, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(credentials);
        var plainBytes = Encoding.UTF8.GetBytes(json);
        var protectedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
        await File.WriteAllBytesAsync(_filePath, protectedBytes, cancellationToken);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
        }
        catch
        {
            // Ignore file delete races on sign-out.
        }

        return Task.CompletedTask;
    }
}
