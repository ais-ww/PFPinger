using System.Text;

namespace PFPinger;

internal static partial class Token
{
    public static string Read()
    {
        var result = new byte[A.Length + C.Length];
        for (var i = 0; i < A.Length; i++)
            result[i] = (byte)(A[i] ^ D[i]);
        for (var i = 0; i < C.Length; i++)
            result[A.Length + i] = (byte)(C[i] ^ B[i]);
        return Encoding.ASCII.GetString(result);
    }
}
