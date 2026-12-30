using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Athenaeum.Links;

/// <summary>
/// A notice for a browser that is closed (Web Push: RFC 8030, 8188, 8291 and 8292). The company of the browser carries it and cannot read it: it is closed with the
/// key that the browser gave.
/// </summary>
public static class Browser
{
    public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] Bytes(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '=')); }
    public static byte[] Public(ECParameters p) => [4, .. p.Q.X!, .. p.Q.Y!];

    public static HttpRequestMessage Letter(string address, string theirKey, string theirSecret, string text, ECDsa mine, string contact)
    {
        var them = Bytes(theirKey); var auth = Bytes(theirSecret); if (them.Length != 65 || them[0] != 4 || auth.Length != 16) throw new FormatException("not a browser");
        using var us = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256); using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = them[1..33], Y = them[33..65] } });
        var shared = us.DeriveRawSecretAgreement(other.PublicKey); var ours = Public(us.ExportParameters(false));
        static byte[] H(byte[] key, params byte[][] parts) => HMACSHA256.HashData(key, parts.SelectMany(p => p).ToArray()); static byte[] A(string s) => Encoding.ASCII.GetBytes(s);
        var secret = H(H(auth, shared), A("WebPush: info\0"), them, ours, [1]); var salt = RandomNumberGenerator.GetBytes(16); var root = H(salt, secret);
        var key = H(root, A("Content-Encoding: aes128gcm\0"), [1])[..16]; var nonce = H(root, A("Content-Encoding: nonce\0"), [1])[..12];
        byte[] open = [.. Encoding.UTF8.GetBytes(text), 2]; var shut = new byte[open.Length]; var tag = new byte[16]; using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, open, shut, tag);
        var size = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(size, 4096);
        var ask = new HttpRequestMessage(HttpMethod.Post, address) { Content = new ByteArrayContent([.. salt, .. size, 65, .. ours, .. shut, .. tag]) };
        ask.Content.Headers.TryAddWithoutValidation("Content-Type", "application/octet-stream"); ask.Content.Headers.TryAddWithoutValidation("Content-Encoding", "aes128gcm"); ask.Headers.TryAddWithoutValidation("TTL", "86400"); ask.Headers.TryAddWithoutValidation("Urgency", "normal");
        var body = B64(A("""{"typ":"JWT","alg":"ES256"}""")) + "." + B64(JsonSerializer.SerializeToUtf8Bytes(new { aud = new Uri(address).GetLeftPart(UriPartial.Authority), exp = DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds(), sub = contact }));
        ask.Headers.TryAddWithoutValidation("Authorization", $"vapid t={body}.{B64(mine.SignData(A(body), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))}, k={B64(Public(mine.ExportParameters(false)))}");
        return ask;
    }
}
