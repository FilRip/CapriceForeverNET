// CapriceForever.Core - Runtime support for the C code translated to C#.
// Copyright (C) Frédéric Coste (original C code) - .NET port. GPL v3.
using System;
using System.Runtime.InteropServices;

namespace CapriceForever.Core;

/// <summary>
/// Unmanaged memory helpers. In C, global variables live at a fixed address;
/// the translated code uses pointers everywhere, so the globals are allocated
/// once in unmanaged memory (never moved by the garbage collector).
/// </summary>
public static unsafe class Rt
{
    public static T* Alloc<T>(int count) where T : unmanaged
    {
        if (count < 1)
            count = 1;
        nuint bytes = (nuint)count * (nuint)sizeof(T);
        void* p = NativeMemory.AllocZeroed(bytes);
        return (T*)p;
    }

    public static T* AllocInit<T>(T[] values) where T : unmanaged
    {
        T* p = Alloc<T>(values.Length);
        values.AsSpan().CopyTo(new Span<T>(p, values.Length));
        return p;
    }

    /// <summary>Equivalent of C malloc (zeroed).</summary>
    public static void* Malloc(nuint size) => NativeMemory.AllocZeroed(size == 0 ? 1 : size);

    public static void Free(void* p)
    {
        if (p != null)
            NativeMemory.Free(p);
    }

    /// <summary>Converts a C string (char*) to a .NET string (Latin-1).</summary>
    public static string ToStr(sbyte* s)
    {
        if (s == null)
            return null;
        int n = 0;
        while (s[n] != 0)
            n++;
        char[] chars = new char[n];
        for (int i = 0; i < n; i++)
            chars[i] = (char)(byte)s[i];
        return new string(chars);
    }

    /// <summary>Writes a .NET string into a C buffer (Latin-1, zero terminated).</summary>
    public static void CopyStr(sbyte* dst, string s, int maxLen)
    {
        int n = Math.Min(s.Length, maxLen - 1);
        for (int i = 0; i < n; i++)
            dst[i] = (sbyte)(byte)s[i];
        dst[n] = 0;
    }
}
