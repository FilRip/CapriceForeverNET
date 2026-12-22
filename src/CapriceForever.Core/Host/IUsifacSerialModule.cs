// CapriceForever.Core - A module plugged on the serial port of the USIfAC II beside its USB key: the ESP8266 WiFi module
// (Esp8266Wifi) or the HC-05 Bluetooth module (Hc05Bluetooth). It gets the bytes written to &FBD0 when the serial port
// is not at the speed of the USB key, and gives the board what it receives.
using System;

namespace CapriceForever.Core.Host;

public interface IUsifacSerialModule : IDisposable
{
    /// <summary>A byte sent by the CPC.</summary>
    void Write(byte b);

    /// <summary>At each frame: what was received, at most <paramref name="budget"/> bytes; <paramref name="baud"/>: speed of the serial port.</summary>
    void Tick(int budget, int baud);

    /// <summary>Power on of the module.</summary>
    void Reset();
}
