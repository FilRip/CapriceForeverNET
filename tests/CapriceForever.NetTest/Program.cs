// Network game test (see the .csproj): Double Dragon for two players, the host at the joystick, the guest with the
// keys A Q O P SPACE (a joystick remapped to them); the two machines must stay identical (imprint of RAM + Z80 at each frame).
// During the game the host inserts a disk in B, swaps the disks twice, ejects B (actions sent to the two machines),
// changes the speed, then sends its whole machine again (as after a snapshot) and the game goes on from it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CapriceForever.Core.Host;
using CapriceForever.Core.Imaging;
using CapriceForever.Core.Net;

string disk = args.Length > 0 ? args[0] : "doubdrae.dsk";
int frames = args.Length > 1 ? int.Parse(args[1]) : 6000;
int port = 16128;

List<string> warnings = [];
MachineProfile profile = MachineProfile.BuiltIn.First(p => p.Name == "CPC 6128 FR").Clone();
CpcSettings settings = profile.CreateSettings(null, warnings);

// the machine of the host before the game: BASIC, the disk in the drive
CpcMachine before = new(settings);
before.Start();
for (int i = 0; i < 150; i++)
    before.RunFrame();
before.InsertDisk(DiskDrive.A, File.ReadAllBytes(disk), Path.GetFileName(disk));
for (int i = 0; i < 37; i++)
    before.RunFrame();

CpcMachine FromState(byte[] state)
{
    CpcMachine.Snr2File f = CpcMachine.Snr2File.Read(state);
    CpcMachine m = new(f.Settings);
    m.Start();
    m.RunFrame();
    m.RunFrame();
    m.LoadNetState(f);
    return m;
}

CancellationToken cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;
byte[] sent = null;
Task<NetLink> hostTask = NetLink.HostAsync(port, () =>
{
    sent = before.SaveNetState();
    return Task.FromResult(sent);
}, cancel);
await Task.Delay(200);
(NetLink guestLink, byte[] received) = await NetLink.JoinAsync("127.0.0.1", port, cancel);
NetLink hostLink = await hostTask;
Console.WriteLine($"État envoyé : {sent.Length / 1024} Ko, reçu {received.Length / 1024} Ko, retard {guestLink.Delay} images");
before.Dispose();

CpcMachine host = FromState(sent);
CpcMachine guest = FromState(received);
host.StartNetGame(hostLink);
guest.StartNetGame(guestLink);
// the guest plays with the joystick, sent as the keys A Q O P SPACE of the second player (French CPC)
List<(byte, byte)> remap = [(9 << 4 | 0, 8 << 4 | 3), (9 << 4 | 1, 8 << 4 | 5), (9 << 4 | 2, 4 << 4 | 2), (9 << 4 | 3, 3 << 4 | 3), (9 << 4 | 4, 5 << 4 | 7)];
guest.SetNetRemap(remap);
hostLink.Desynchronized += f => Console.WriteLine($"  !! désynchronisé (hôte) à l'image {f}");

const int Play = 3500;      // the two players play from this frame
int resyncAt = Math.Max(frames - 1500, Play + 2600);       // the host sends its machine again (frame of the host)
System.Collections.Concurrent.ConcurrentDictionary<long, ulong> hostHash = new();
System.Collections.Concurrent.ConcurrentDictionary<long, ulong> guestHash = new();
byte[] diskB = File.ReadAllBytes(disk);
int speedSeen = 0;
guestLink.SpeedChanged += p => speedSeen = p;

// the host types the start of the game, then plays at the joystick (line 9); the guest presses 2 then plays
void HostPlay(CpcMachine m, int f, Random rnd)
{
    // NET_RUNDISK: started by Disquettes > Lancer (reset + RUN" typed, on the two machines)
    if (f == 10)
    {
        if (Environment.GetEnvironmentVariable("NET_RUNDISK") != null)
            m.RunDisk();
        else
            m.AutoType("run\"double\"\r");
    }
    void Tap(int at, char c)
    {
        if (f == at)
            m.AsciiKeyDown(c);
        if (f == at + 6)
            m.AsciiKeyUp(c);
    }
    // the screens of the crackers (2 s between the keys), then the loading of the game (6 s)
    Tap(1150, ' ');
    Tap(1250, ' ');
    Tap(1350, 'N');
    Tap(1450, 'N');
    Tap(1550, '1');
    Tap(2650, ' ');
    if (f >= Play && f % 8 == 0)
    {
        for (int bit = 0; bit < 6; bit++)
            m.ReleaseMatrixKey((ushort)(9 << 4 | bit));
        int dir = rnd.Next(9);
        if (dir == 1)
            m.PressMatrixKey(9 << 4 | 0);
        if (dir == 2)
            m.PressMatrixKey(9 << 4 | 1);
        if (dir == 3)
            m.PressMatrixKey(9 << 4 | 2);
        if (dir == 4)
            m.PressMatrixKey(9 << 4 | 3);
        if (rnd.Next(3) == 0)
            m.PressMatrixKey(9 << 4 | 4);
    }
    // actions of the host on the machine: at the same frame on the two machines
    if (f == Play + 1000)
        m.InsertDisk(DiskDrive.B, diskB, "b.dsk", true);
    if (f == Play + 1500)
        m.SwapDisks();
    if (f == Play + 2000)
        m.SwapDisks();
    if (f == Play + 2500)
    {
        m.EjectDisk(DiskDrive.B);
        hostLink.SendSpeed(150);
    }
}
void GuestPlay(CpcMachine m, int f, Random rnd)
{
    // the key 2 of the CPC (line 8, bit 1: the place of the key, whatever the keyboard of the machine)
    if (f == Play - 100)
        m.PressMatrixKey(8 << 4 | 1);
    if (f == Play - 94)
        m.ReleaseMatrixKey(8 << 4 | 1);
    // with a gamepad: the joystick remapped to A Q O P SPACE (Réseau > Remapper les touches envoyées)
    if (f >= Play && f % 6 == 0)
    {
        for (int bit = 0; bit < 5; bit++)
            m.ReleaseMatrixKey((ushort)(9 << 4 | bit));
        int k = rnd.Next(7);
        if (k < 5)
            m.PressMatrixKey((ushort)(9 << 4 | k));
    }
}

System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
string shots = Environment.GetEnvironmentVariable("NET_SHOTS");      // a capture of the host every 100 frames
int hostEpoch = 0, guestEpoch = 0;
Task t1 = Task.Run(() =>
{
    Random r = new(1);
    for (int f = 0; f < frames; f++)
    {
        if (f == resyncAt)
        {
            // as after a snapshot loaded by the host: its whole machine again, the two start from it
            host.StopNetGame();
            byte[] s = host.SaveNetState();
            hostLink.Resync(s);
            host.Dispose();
            host = FromState(s);
            host.StartNetGame(hostLink);
            hostEpoch++;
            Console.WriteLine($"  hôte : machine renvoyée à l'image {f} ({s.Length / 1024} Ko)");
        }
        HostPlay(host, f, r);
        if (f == Play + 1700)
            Console.WriteLine($"  hôte   à {f} : A={host.GetDiskName(DiskDrive.A)} B={host.GetDiskName(DiskDrive.B)} protégée A={host.IsDiskWriteProtected(DiskDrive.A)}");
        hostHash[hostEpoch * 1_000_000L + hostLink.Frame] = host.StateHash();
        host.RunFrame();
        if (shots != null && f % 100 == 0)
            unsafe
            {
                PngWriter.Save(Path.Combine(shots, $"h{f:D5}.png"), host.ScreenBits, CpcMachine.ScreenWidth, CpcMachine.ScreenHeight, host.ScreenBytesRow);
            }
    }
});
Task t2 = Task.Run(() =>
{
    Random r = new(2);
    byte[] pending = null;
    guest.NetStateReceived += s => pending = s;
    for (int g = 0; resyncAt < frames ? !(guestEpoch == 1 && guestLink.Frame >= frames - resyncAt) : guestLink.Frame < frames; g++)
    {
        if (guestLink.IsClosed)
            break;
        GuestPlay(guest, g, r);
        if (guestEpoch == 0 && guestLink.Frame == Play + 1700)
            Console.WriteLine($"  invité à {guestLink.Frame} : A={guest.GetDiskName(DiskDrive.A)} B={guest.GetDiskName(DiskDrive.B)} protégée A={guest.IsDiskWriteProtected(DiskDrive.A)}");
        long key = guestEpoch * 1_000_000L + guestLink.Frame;
        ulong h = guest.StateHash();
        guest.RunFrame();
        if (pending != null)
        {
            // the frame was not played: the machine of the host instead
            guest.Dispose();
            guest = FromState(pending);
            guest.NetStateReceived += s => pending = s;
            pending = null;
            guest.SetNetRemap(remap);
            guest.StartNetGame(guestLink);
            guestEpoch++;
            Console.WriteLine($"  invité : machine du hôte reçue (sa {g}e image)");
            continue;
        }
        guestHash[key] = h;
    }
});
await Task.WhenAll(t1, t2);
Console.WriteLine($"{frames} images ({frames / 50} s de jeu) en {sw.ElapsedMilliseconds} ms, en réseau : {host.InNetGame} / {guest.InNetGame}");
List<long> common = hostHash.Keys.Where(guestHash.ContainsKey).OrderBy(k => k).ToList();
long first = common.FirstOrDefault(k => hostHash[k] != guestHash[k], -1);
Console.WriteLine($"{common.Count} images comparées (hôte {hostHash.Count}, invité {guestHash.Count}), vitesse reçue : {speedSeen} %");
Console.WriteLine(first < 0 ? "Identiques à chaque image." : $"DIFFÉRENTS à partir de l'image {first % 1_000_000} (époque {first / 1_000_000})");
Console.WriteLine($"Disquettes : hôte A={host.GetDiskName(DiskDrive.A)} B={host.IsDiskInserted(DiskDrive.B)}, invité A={guest.GetDiskName(DiskDrive.A)} B={guest.IsDiskInserted(DiskDrive.B)}");
unsafe
{
    PngWriter.Save("net_hote.png", host.ScreenBits, CpcMachine.ScreenWidth, CpcMachine.ScreenHeight, host.ScreenBytesRow);
    PngWriter.Save("net_invite.png", guest.ScreenBits, CpcMachine.ScreenWidth, CpcMachine.ScreenHeight, guest.ScreenBytesRow);
}
hostLink.Leave();
Thread.Sleep(300);
Console.WriteLine($"Fin : invité -> {guestLink.EndReason}");
