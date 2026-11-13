using System.Text;

namespace BrainTrain.Api.Services;

/// <summary>
/// Hash estable: FNV-1a de 64 bits más la mezcla final de MurmurHash3 (fmix64). Da el mismo
/// valor en cualquier proceso, máquina o versión de .NET. HashCode.Combine y
/// string.GetHashCode usan una semilla aleatoria por proceso, así que NO sirven para nada que
/// deba repetirse entre reinicios (p. ej. las misiones del día de cada usuario).
/// </summary>
public static class StableHash
{
    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    /// <summary>FNV-1a de 64 bits sobre los bytes UTF-8 del texto (algoritmo de referencia, sin mezcla).</summary>
    public static ulong Fnv1a64(string text)
    {
        var hash = FnvOffsetBasis;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash *= FnvPrime;
        }
        return hash;
    }

    /// <summary>
    /// Mezcla final de MurmurHash3: FNV-1a reparte mal los últimos bytes, y aquí el valor se usa
    /// para ordenar, así que conviene que cada bit dependa de toda la entrada.
    /// </summary>
    public static ulong Mix(ulong k)
    {
        k ^= k >> 33;
        k *= 0xff51afd7ed558ccdUL;
        k ^= k >> 33;
        k *= 0xc4ceb9fe1a85ec53UL;
        k ^= k >> 33;
        return k;
    }

    /// <summary>Hash estable y bien mezclado de un texto.</summary>
    public static ulong Of(string text) => Mix(Fnv1a64(text));
}
