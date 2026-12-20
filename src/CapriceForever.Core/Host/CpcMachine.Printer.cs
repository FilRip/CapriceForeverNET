// CapriceForever.Core - Printer port (Centronics, OUT &EFxx): the engine keeps the characters sent with the strobe
// (7 bits, BASIC PRINT #8, firmware MC PRINT CHAR) in the buffer of the printer while it is online. At each frame
// they are given to PrinterOutput (Imprimante > Rediriger la sortie: a text file).
using System;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>Receives the characters printed by the CPC (once per frame); null: they are dropped.</summary>
    public Action<byte[]> PrinterOutput { get; set; }

    /// <summary>
    /// Printer online (Engine_PrinterSetOnline): the characters are kept. Offline, the printer looks ready but
    /// drops what it receives (as before: nothing printed).
    /// </summary>
    public void SetPrinterOnline(bool online)
    {
        if (online)
            Native.Engine_PrinterSetOnline(NativeCPC->Printer);
        else
        {
            Native.Engine_PrinterSetOffline(NativeCPC->Printer);
            NativeCPC->Printer->busy = 0;          // not busy: the programs do not wait for a printer
        }
    }

    public bool IsPrinterOnline => NativeCPC->Printer->online != 0;

    /// <summary>Gives the characters received since the last frame to <see cref="PrinterOutput"/>.</summary>
    void TickPrinter()
    {
        tPrinter* p = NativeCPC->Printer;
        uint n = p->data_counter;
        if (n == 0)
            return;
        if (n > 2048)
            n = 2048;
        byte[] data = new byte[n];
        for (int i = 0; i < n; i++)
            data[i] = p->data_buffer[i];
        p->data_counter = 0;
        PrinterOutput?.Invoke(data);
    }
}
