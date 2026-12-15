// CapriceForever.Core - math functions used by the engine.
// The original C code embeds an fdlibm port (Common/e_*.c, s_*.c, k_*.c) because
// Palm OS had no math library. .NET provides IEEE-754 compliant equivalents.
using System;

namespace CapriceForever.Core;

public static unsafe partial class Native
{
    public static double math_rint(double x) => Math.Round(x, MidpointRounding.ToEven);
    public static double math_ceil(double x) => Math.Ceiling(x);
    public static double math_floor(double x) => Math.Floor(x);
    public static double math_fabs(double x) => Math.Abs(x);
    public static double math_exp(double x) => Math.Exp(x);
    public static double math_log(double x) => Math.Log(x);
    public static double math_log10(double x) => Math.Log10(x);
    public static double math_pow(double x, double y) => Math.Pow(x, y);
    public static double math_cos(double x) => Math.Cos(x);
    public static double math_sin(double x) => Math.Sin(x);
    public static double math_tan(double x) => Math.Tan(x);
    public static double math_atan(double x) => Math.Atan(x);
    public static double ieee754_sqrt(double x) => Math.Sqrt(x);
    public static double kernel_copysign(double x, double y) => Math.CopySign(x, y);
    public static double kernel_scalbn(double x, int n) => Math.ScaleB(x, n);

    public static double math_modf(double x, double* iptr)
    {
        double i = Math.Truncate(x);
        *iptr = i;
        return x - i;
    }

    // Common/rand.c
    public static double math_random(uint* seed)
    {
        unchecked
        {
            *seed = (1522461703u * (*seed)) % (1u << 25);
            return ((double)*seed) / (1u << 25);
        }
    }
}
