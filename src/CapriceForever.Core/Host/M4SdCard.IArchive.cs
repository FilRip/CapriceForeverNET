using System;
using System.Collections.Generic;
using System.IO;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>
    /// An archive entered as a folder (a ZIP archive, an ISO image): its folders and files by their paths in it
    /// ("GAMES/X.BAS", "" for its root). The changes are refused when it is read only.
    /// </summary>
    interface IArchive : IDisposable
    {
        /// <summary>Its name in its folder of the card.</summary>
        string Name { get; }

        /// <summary>Its current folder, "" (its root) or "A/B".</summary>
        string Current { get; set; }

        bool ReadOnly { get; }

        bool IsFolder(string path);

        /// <summary>The files (false), the folders (true) or both (null) of a folder: their names.</summary>
        IEnumerable<string> Names(string dir, bool? wantDirectory);

        long Size(string path);

        Stream OpenRead(string path);

        byte[] ReadAll(string path);

        // changes (not called when read only)
        void Put(string path, byte[] data);

        void Remove(string path);

        void AddFolder(string path);

        void RemoveFolder(string path);

        void MoveFolder(string from, string to);

        /// <summary>The archive written again (null, or the error).</summary>
        string Save();
    }
}
