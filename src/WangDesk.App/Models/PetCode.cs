using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WangDesk.App.Models;

public static class PetCode
{
    // WD1: eight option bytes, three RGB triples, UTF-8 name, four checksum bytes.
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string Encode(PetProfile profile)
    {
        var p = profile.Look;
        using var stream = new MemoryStream();
        stream.Write([(byte)p.Species, (byte)p.Ears, (byte)p.Tail, (byte)p.Coat,
            (byte)p.Body, (byte)p.Eyes, (byte)p.Accessory, (byte)p.Gait]);
        foreach (int rgb in new[] { p.Fur, p.Shade, p.Accent })
            stream.Write([(byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb]);
        stream.Write(Utf8.GetBytes(profile.Name));
        stream.Write(SHA256.HashData(stream.ToArray()).AsSpan(0, 4));
        return "WD1-" + Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static PetProfile? Decode(string code)
    {
        if (code.Length > 100 || !code.StartsWith("WD1-", StringComparison.Ordinal)) return null;
        try
        {
            string data = code[4..].Replace('-', '+').Replace('_', '/');
            byte[] b = Convert.FromBase64String(data.PadRight((data.Length + 3) / 4 * 4, '='));
            if (b.Length < 22 || !SHA256.HashData(b.AsSpan(0, b.Length - 4)).AsSpan(0, 4)
                .SequenceEqual(b.AsSpan(b.Length - 4))) return null;
            int Color(int i) => b[i] << 16 | b[i + 1] << 8 | b[i + 2];
            var pet = new PetProfile(Utf8.GetString(b, 17, b.Length - 21),
                new((Species)b[0], Color(8), Color(11), (Ears)b[1], (TailStyle)b[2],
                    (Coat)b[3], (Build)b[4], (Eyes)b[5], (Accessory)b[6], Color(14), (Gait)b[7]));
            return pet.Valid() && Encode(pet) == code ? pet : null;
        }
        catch (Exception ex) when (ex is FormatException or DecoderFallbackException) { return null; }
    }
}
