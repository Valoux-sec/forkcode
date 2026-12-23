using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ForkCode.Services;

/// <summary>
/// Keeps API keys out of settings.json in plain text: they are encrypted with DPAPI, for this Windows account only.
/// A plain key from an older version is still read, and is encrypted the next time the settings are saved.
/// </summary>
public sealed class SecretConverter : JsonConverter<string>
{
    private const string Prefix = "dpapi:";

    public static string Protect(string plain) => plain.Length == 0 ? "" :
        Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    public static string Unprotect(string stored)
    {
        if (!stored.StartsWith(Prefix)) return stored;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), null, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return ""; } // another account or computer
    }

    public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Unprotect(reader.GetString() ?? "");
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(Protect(value ?? ""));
}
