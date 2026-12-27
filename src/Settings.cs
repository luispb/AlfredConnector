using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AlfredConnector;

internal enum CompanionMode { Direct = 1, Store = 2 }

internal sealed class Settings
{
    public const int DefaultPort = 18943;
    public const int MinPort = 1024;
    public const int MaxPort = 65535;
    public static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AlfredConnector", "v2", "connection.dpapi");

    public required string Host { get; init; }
    public required int Port { get; init; }
    public required CompanionMode Mode { get; init; }
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }

    public string? ValidationError()
    {
        if (Host is not { Length: > 0 and <= 253 } || !Host.Contains('.') ||
            Host.Split('.').Any(label => !Regex.IsMatch(label, @"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z")) ||
            Uri.CheckHostName(Host) != UriHostNameType.Dns || IPAddress.TryParse(Host, out _))
            return "Escribe solo el dominio DNS del Gateway, sin protocolo, puerto ni ruta.";
        if (Port is < MinPort or > MaxPort)
            return $"El puerto local debe estar entre {MinPort} y {MaxPort}.";
        if (Mode is not (CompanionMode.Direct or CompanionMode.Store))
            return "Selecciona la instalación de Windows Companion que vas a usar.";
        if (ClientId is null || !Regex.IsMatch(ClientId, @"\A[A-Za-z0-9_-]{16,128}\.access\z") ||
            ClientSecret is null || !Regex.IsMatch(ClientSecret, @"\A(?:[0-9A-Fa-f]{64}|cfast_[A-Za-z0-9]{48})\z"))
            return "Revisa el Client ID y el Client Secret del Service Token de Cloudflare Access.";
        return null;
    }

    public static bool IsStorageError(Exception e) => e is CryptographicException or IOException
        or UnauthorizedAccessException or JsonException or InvalidDataException;

    public void Save(string path)
    {
        if (ValidationError() is string error) throw new InvalidDataException(error);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        // Bind the destination and credentials together. Never take a destination override from the CLI.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this);
        try
        {
            var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(temp, encrypted);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            File.Delete(temp);
        }
    }

    public static Settings Load(string path)
    {
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(bytes) ?? throw new InvalidDataException();
            if (settings.ValidationError() is string error) throw new InvalidDataException(error);
            return settings;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
