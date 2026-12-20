using System;
using System.Collections.Generic;

namespace CapriceForever.Desktop.Scripts;

static class EnumerableExtensions
{
    public static T FirstOrDefault<T>(this IReadOnlyList<T> list, Func<T, bool> predicate)
    {
        foreach (T x in list)
            if (predicate(x))
                return x;
        return default;
    }
}
