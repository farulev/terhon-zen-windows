#nullable enable
using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace TerhonZen.Core.Licensing;

/// <summary>
/// 100% offline cryptographic license verification for Terhon Zen Pro.
/// Compatible with Android Terhon Zen v1.0.17 ECDSA P-256 (SHA256withECDSA) TZEN-... keys.
/// </summary>
public static class TerhonProLicense
{
    private const string PublicKeySpkiBase64 =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEHd+qGYR9lyoUaiAuGSB7xf+54buxavDVHwSODgEkdsOON04lpIGRs+wqhVD+MLs/H1gdtTyXxvGCHZKUxniDNg==";

    public const string CheckoutUrl =
        "https://terhon.com/pricing?product=terhon-zen-pro&return=terhonzen://activate";

    public enum LicenseTier
    {
        Pro = 1,
        Lifetime = 2,
    }

    public sealed record LicenseInfo(
        string Code,
        LicenseTier Tier,
        int IssuedDay,
        uint Serial
    );

    public static LicenseInfo? VerifyCode(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return null;

        var cleaned = Regex.Replace(rawInput.Trim(), @"\s+", "");
        string body;
        if (cleaned.StartsWith("TZEN-", StringComparison.OrdinalIgnoreCase) ||
            cleaned.StartsWith("TZEN_", StringComparison.OrdinalIgnoreCase))
        {
            body = cleaned.Substring(5);
        }
        else
        {
            return null;
        }

        if (!TryDecodeBase64Url(body, out var bytes) || bytes.Length != 74)
            return null;

        if (!string.Equals(EncodeBase64Url(bytes), body, StringComparison.Ordinal))
            return null;

        var payload = bytes.AsSpan(0, 10);
        if (payload[0] != (byte)'T' || payload[1] != (byte)'Z')
            return null;
        if (payload[2] != 1)
            return null;

        var tierCode = payload[3];
        if (tierCode != (byte)LicenseTier.Pro && tierCode != (byte)LicenseTier.Lifetime)
            return null;

        var issuedDay = BinaryPrimitives.ReadUInt16BigEndian(payload.Slice(4, 2));
        var serial = BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(6, 4));
        var rawSig = bytes.AsSpan(10, 64);

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKeySpkiBase64), out _);
            var valid = ecdsa.VerifyData(
                payload,
                rawSig,
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            if (!valid)
                return null;
        }
        catch
        {
            return null;
        }

        return new LicenseInfo(
            Code: "TZEN-" + body,
            Tier: (LicenseTier)tierCode,
            IssuedDay: issuedDay,
            Serial: serial);
    }

    private static bool TryDecodeBase64Url(string input, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        try
        {
            var s = input.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
                case 1: return false;
            }
            bytes = Convert.FromBase64String(s);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string EncodeBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
