namespace AthenaeumServer.Media;

/// <summary>
/// BlurHash encoder (https://blurha.sh). The frontend paints the hash as a blurred placeholder
/// while the real cover loads.
/// </summary>
public static class Blurhash
{
    private const string Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz#$%*+,-.:;=?@[]^_{|}~";

    /// <param name="rgb">Pixels as R,G,B bytes, row-major.</param>
    public static string Encode(byte[] rgb, int width, int height, int compX = 4, int compY = 3)
    {
        var factors = new double[compX * compY, 3];
        for (var y = 0; y < compY; y++)
        for (var x = 0; x < compX; x++)
        {
            double r = 0, g = 0, b = 0;
            var norm = x == 0 && y == 0 ? 1.0 : 2.0;
            for (var py = 0; py < height; py++)
            {
                var cy = Math.Cos(Math.PI * y * py / height);
                for (var px = 0; px < width; px++)
                {
                    var basis = norm * Math.Cos(Math.PI * x * px / width) * cy;
                    var i = (py * width + px) * 3;
                    r += basis * SrgbToLinear(rgb[i]);
                    g += basis * SrgbToLinear(rgb[i + 1]);
                    b += basis * SrgbToLinear(rgb[i + 2]);
                }
            }
            var scale = 1.0 / (width * height);
            var idx = y * compX + x;
            factors[idx, 0] = r * scale; factors[idx, 1] = g * scale; factors[idx, 2] = b * scale;
        }

        var sb = new System.Text.StringBuilder();
        Append(sb, (compX - 1) + (compY - 1) * 9, 1);

        double maxAc = 0;
        for (var i = 1; i < compX * compY; i++)
            for (var c = 0; c < 3; c++) maxAc = Math.Max(maxAc, Math.Abs(factors[i, c]));
        int quantMax = compX * compY > 1 ? (int)Math.Max(0, Math.Min(82, Math.Floor(maxAc * 166 - 0.5))) : 0;
        var realMax = (quantMax + 1) / 166.0;
        Append(sb, quantMax, 1);

        var dc = (LinearToSrgb(factors[0, 0]) << 16) + (LinearToSrgb(factors[0, 1]) << 8) + LinearToSrgb(factors[0, 2]);
        Append(sb, dc, 4);

        for (var i = 1; i < compX * compY; i++)
        {
            int Q(double v) => (int)Math.Max(0, Math.Min(18, Math.Floor(SignPow(v / realMax, 0.5) * 9 + 9.5)));
            Append(sb, Q(factors[i, 0]) * 19 * 19 + Q(factors[i, 1]) * 19 + Q(factors[i, 2]), 2);
        }
        return sb.ToString();
    }

    private static void Append(System.Text.StringBuilder sb, int value, int length)
    {
        for (var i = 1; i <= length; i++)
        {
            var digit = value / (int)Math.Pow(83, length - i) % 83;
            sb.Append(Chars[digit]);
        }
    }

    private static double SrgbToLinear(byte v)
    {
        var x = v / 255.0;
        return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }

    private static int LinearToSrgb(double v)
    {
        var x = Math.Max(0, Math.Min(1, v));
        return x <= 0.0031308 ? (int)(x * 12.92 * 255 + 0.5) : (int)((1.055 * Math.Pow(x, 1 / 2.4) - 0.055) * 255 + 0.5);
    }

    private static double SignPow(double v, double e) => Math.Sign(v) * Math.Pow(Math.Abs(v), e);
}
