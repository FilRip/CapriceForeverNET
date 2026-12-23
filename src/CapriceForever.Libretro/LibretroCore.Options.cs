// The options of the core (Quick Menu > Core Options of RetroArch), in English and in French (the language of
// RetroArch): the machine (model, language of its ROMs and keyboard, brand, memory, CRTC, fast drive, PlayCity), the
// monitor and its brightness, the automatic start of the content. The monitor and the brightness change at once; the machine is made again with the
// content at the restart of RetroArch (retro_reset) or at the next content. Frontends without the options v2 get
// the old list of variables (SET_VARIABLES), in English.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using CapriceForever.Core;
using CapriceForever.Core.Host;

namespace CapriceForever.Libretro;

public static unsafe partial class LibretroCore
{
    const uint EnvGetVariable = 15, EnvSetVariables = 16, EnvGetVariableUpdate = 17, EnvGetLanguage = 39;
    const uint EnvGetCoreOptionsVersion = 52, EnvSetCoreOptionsV2 = 67, EnvSetCoreOptionsV2Intl = 68;
    const uint LanguageFrench = 2, LanguageSpanish = 3;

    const string OptModel = "capriceforever_model", OptLanguage = "capriceforever_language", OptBrand = "capriceforever_brand", OptRam = "capriceforever_ram";
    const string OptCrtc = "capriceforever_crtc", OptFastFdc = "capriceforever_fast_fdc";
    const string OptPlayCity = "capriceforever_playcity", OptAutostart = "capriceforever_autostart";
    const string OptMonitor = "capriceforever_monitor", OptBrightness = "capriceforever_brightness";
    const string Enabled = "enabled", Disabled = "disabled", Auto = "auto";

    // the values of OptModel and their machines (English) in MachineProfile.BuiltIn
    static readonly string[] ModelValues = ["464", "464_ddi1", "664", "6128", "464_plus", "6128_plus"];
    static readonly int[] ModelProfiles = [0, 1, 2, 3, 5, 6];

    static uint _frontendLanguage;                        // RETRO_LANGUAGE_* of RetroArch

    static readonly OptionCategory[] Categories =
    [
        new("machine", "Machine", "Machine",
            "Model, memory and expansions of the CPC (applied at the restart of the content).",
            "Modèle, mémoire et extensions du CPC (au redémarrage du contenu)."),
        new("video", "Video", "Vidéo", "Monitor of the CPC.", "Moniteur du CPC."),
        new("media", "Media", "Médias", "Start of the disks and tapes.", "Démarrage des disquettes et cassettes."),
    ];

    static readonly CoreOption[] Options =
    [
        new(OptModel, "machine", "Model (Restart)", "Modèle (redémarrage)",
            "Auto: CPC 6128, the machine of a snapshot, a 6128 Plus for a cartridge. A cartridge always goes into a Plus.",
            "Auto : CPC 6128, la machine du snapshot, un 6128 Plus pour une cartouche. Une cartouche va toujours dans un Plus.",
            Auto,
            [
                (Auto, "Auto", null),
                ("464", "CPC 464", null),
                ("464_ddi1", "CPC 464 + DDI-1 (disc drive)", "CPC 464 + DDI-1 (lecteur de disquettes)"),
                ("664", "CPC 664", null),
                ("6128", "CPC 6128", null),
                ("464_plus", "464 Plus", null),
                ("6128_plus", "6128 Plus", null),
            ]),
        new(OptLanguage, "machine", "Language and Keyboard (Restart)", "Langue et clavier (redémarrage)",
            "ROMs and keyboard of the CPC: English (QWERTY), French (AZERTY), Spanish (with the Ñ; no Spanish 664, the English one is used). The keys of the PC act at the same place on the keyboard of the CPC. Auto: the language of RetroArch.",
            "ROMs et clavier du CPC : anglais (QWERTY), français (AZERTY), espagnol (avec le Ñ ; pas de 664 espagnol, l'anglais le remplace). Les touches du PC agissent au même endroit sur le clavier du CPC. Auto : la langue de RetroArch.",
            Auto,
            [
                (Auto, "Auto", null),
                ("english", "English (QWERTY)", "Anglais (QWERTY)"),
                ("french", "French (AZERTY)", "Français (AZERTY)"),
                ("spanish", "Spanish", "Espagnol"),
            ]),
        new(OptBrand, "machine", "Brand (Restart)", "Marque (redémarrage)",
            "Name shown by the CPC when it starts.", "Nom affiché par le CPC au démarrage.",
            "Amstrad", Array.ConvertAll(MachineProfile.Brands, b => (b, (string)null, (string)null))),
        new(OptRam, "machine", "Memory (Restart)", "Mémoire (redémarrage)",
            "Auto: that of the model (64 KB for a 464, 664 or 464 Plus, 128 KB for a 6128).",
            "Auto : celle du modèle (64 Ko pour un 464, 664 ou 464 Plus, 128 Ko pour un 6128).",
            Auto,
            [
                (Auto, "Auto", null),
                ("128", "128 KB", "128 Ko"),
                ("320", "320 KB (256 KB expansion)", "320 Ko (extension 256 Ko)"),
                ("4160", "4 MB (4 MB expansion)", "4 Mo (extension 4 Mo)"),
            ]),
        new(OptCrtc, "machine", "CRTC (Restart)", "CRTC (redémarrage)",
            "Video chip of a classic CPC (the Plus has its ASIC). Auto: type 0, or that of a snapshot.",
            "Circuit vidéo d'un CPC classique (le Plus a son ASIC). Auto : type 0, ou celui du snapshot.",
            Auto,
            [
                (Auto, "Auto", null),
                ("0", "0: Hitachi HD6845S / UMC UM6845", "0 : Hitachi HD6845S / UMC UM6845"),
                ("1", "1: UMC UM6845R", "1 : UMC UM6845R"),
                ("2", "2: Motorola MC6845", "2 : Motorola MC6845"),
                ("3", "3: Amstrad AMS40489 (ASIC)", "3 : Amstrad AMS40489 (ASIC)"),
                ("4", "4: Amstrad AMS40226 (pre-ASIC)", "4 : Amstrad AMS40226 (pré-ASIC)"),
            ]),
        new(OptFastFdc, "machine", "Fast Disk Drive (Restart)", "Lecteur de disquettes rapide (redémarrage)",
            "Disks read faster than on a real CPC (some protected disks need the normal speed).",
            "Disquettes lues plus vite que sur un vrai CPC (certaines disquettes protégées demandent la vitesse normale).",
            Disabled, [(Disabled, "Disabled", "Désactivé"), (Enabled, "Enabled", "Activé")]),
        new(OptPlayCity, "machine", "PlayCity (Restart)", "PlayCity (redémarrage)",
            "Expansion with two more AY sound chips (stereo), used by some demos and games.",
            "Extension avec deux puces sonores AY de plus (stéréo), utilisée par des démos et des jeux.",
            Disabled, [(Disabled, "Disabled", "Désactivé"), (Enabled, "Enabled", "Activé")]),
        new(OptMonitor, "video", "Monitor", "Moniteur",
            "Colour CTM644, green GT65, or red (night mode).", "Couleur CTM644, vert GT65, ou rouge (mode nuit).",
            "colour", [("colour", "Colour", "Couleur"), ("green", "Green", "Vert"), ("night", "Night (red)", "Nuit (rouge)")]),
        new(OptBrightness, "video", "Brightness", "Luminosité",
            "Brightness of the monitor (10: normal).", "Luminosité du moniteur (10 : normale).",
            "10", Brightnesses()),
        new(OptAutostart, "media", "Autostart", "Démarrage automatique",
            "Starts a disk (RUN\" of its program, or CAT) or a tape (RUN\") when it is loaded.",
            "Lance une disquette (RUN\" de son programme, ou CAT) ou une cassette (RUN\") au chargement.",
            Enabled, [(Enabled, "Enabled", "Activé"), (Disabled, "Disabled", "Désactivé")]),
    ];

    static (string Value, string Label, string LabelFr)[] Brightnesses()
    {
        List<(string, string, string)> values = [];
        for (int i = 5; i <= 15; i++)
            values.Add((i.ToString(), null, null));
        return [.. values];
    }

    /// <summary>The options given to RetroArch (v2 in its language when it can, else the variables in English).</summary>
    static void RegisterOptions()
    {
        uint language = 0;
        if (_environment(EnvGetLanguage, &language) != 0)
            _frontendLanguage = language;
        uint version = 0;
        if (_environment(EnvGetCoreOptionsVersion, &version) != 0 && version >= 2)
        {
            RetroCoreOptionsV2Intl intl = new()
            {
                Us = BuildOptions(false),
                Local = language == LanguageFrench ? BuildOptions(true) : null,
            };
            if (_environment(EnvSetCoreOptionsV2Intl, &intl) != 0 || _environment(EnvSetCoreOptionsV2, intl.Us) != 0)
                return;
        }
        // "Description; default|other|other"
        RetroVariable* variables = (RetroVariable*)NativeMemory.AllocZeroed((nuint)(sizeof(RetroVariable) * (Options.Length + 1)));
        for (int i = 0; i < Options.Length; i++)
        {
            CoreOption o = Options[i];
            List<string> values = [o.Default];
            foreach ((string value, string _, string _) in o.Values)
                if (value != o.Default)
                    values.Add(value);
            variables[i].Key = Utf8(o.Key);
            variables[i].Value = Utf8(o.Desc + "; " + string.Join('|', values));
        }
        _environment(EnvSetVariables, variables);
    }

    /// <summary>struct retro_core_options_v2 of the options, in English or in French (kept for the life of the library).</summary>
    static RetroCoreOptionsV2* BuildOptions(bool french)
    {
        RetroCoreOptionV2Category* categories = (RetroCoreOptionV2Category*)NativeMemory.AllocZeroed(
            (nuint)(sizeof(RetroCoreOptionV2Category) * (Categories.Length + 1)));
        for (int i = 0; i < Categories.Length; i++)
        {
            OptionCategory c = Categories[i];
            categories[i].Key = Utf8(c.Key);
            categories[i].Desc = Utf8(french ? c.DescFr : c.Desc);
            categories[i].Info = Utf8(french ? c.InfoFr : c.Info);
        }
        RetroCoreOptionV2Definition* definitions = (RetroCoreOptionV2Definition*)NativeMemory.AllocZeroed(
            (nuint)(sizeof(RetroCoreOptionV2Definition) * (Options.Length + 1)));
        for (int i = 0; i < Options.Length; i++)
        {
            CoreOption o = Options[i];
            RetroCoreOptionV2Definition* d = definitions + i;
            d->Key = Utf8(o.Key);
            d->Desc = Utf8(french ? o.DescFr : o.Desc);
            d->Info = Utf8(french ? o.InfoFr : o.Info);
            d->CategoryKey = Utf8(o.Category);
            for (int v = 0; v < o.Values.Length; v++)
            {
                (string value, string label, string labelFr) = o.Values[v];
                d->Values[v].Value = Utf8(value);
                string text = french ? labelFr ?? label : label;
                d->Values[v].Label = text != null ? Utf8(text) : null;
            }
            d->DefaultValue = Utf8(o.Default);
        }
        RetroCoreOptionsV2* options = (RetroCoreOptionsV2*)NativeMemory.AllocZeroed((nuint)sizeof(RetroCoreOptionsV2));
        options->Categories = categories;
        options->Definitions = definitions;
        return options;
    }

    /// <summary>The value of an option chosen in RetroArch (its default value when RetroArch gives none).</summary>
    static string Option(string key)
    {
        string fallback = Array.Find(Options, o => o.Key == key)?.Default;
        if (_environment == null)
            return fallback;
        byte[] name = Encoding.UTF8.GetBytes(key + "\0");
        fixed (byte* k = name)
        {
            RetroVariable variable = new() { Key = k };
            if (_environment(EnvGetVariable, &variable) == 0 || variable.Value == null)
                return fallback;
            string value = FromUtf8(variable.Value);
            return string.IsNullOrEmpty(value) ? fallback : value;
        }
    }

    /// <summary>The options that make the machine: when they change, the machine is made again at the restart.</summary>
    static string MachineOptionsKey() => string.Join('/', Option(OptModel), Option(OptLanguage), Option(OptBrand), Option(OptRam),
        Option(OptCrtc), Option(OptFastFdc), Option(OptPlayCity));

    static bool Autostart => Option(OptAutostart) != Disabled;

    /// <summary>
    /// The machine of the options: <paramref name="auto"/> when the model is "Auto" (or not a Plus when
    /// <paramref name="plusOnly"/>: a cartridge), in the language chosen (its ROMs, its keyboard), with the memory,
    /// the CRTC, the brand and the expansions chosen.
    /// </summary>
    static MachineProfile ResolveProfile(MachineProfile auto, bool plusOnly = false)
    {
        int model = Array.IndexOf(ModelValues, Option(OptModel));
        MachineProfile profile = (model >= 0 ? MachineProfile.BuiltIn[ModelProfiles[model]] : auto).Clone();
        if (plusOnly && !profile.IsPlus)
            profile = auto.Clone();
        profile.Device = Localized(profile.Device, Option(OptLanguage) switch
        {
            "french" => 1,
            "spanish" => 2,
            "english" => 0,
            _ => _frontendLanguage == LanguageFrench ? 1 : _frontendLanguage == LanguageSpanish ? 2 : 0,
        });
        if (profile.IsPlus)
            profile.CartridgeFilename = Cartridge.BuiltInFor(profile.Device);   // the system cartridge of the language
        switch (Option(OptRam))
        {
            case "128":
                profile.Memory64k = true;
                break;
            case "320":
                profile.Memory256k = true;
                break;
            case "4160":
                profile.Memory4M = true;
                break;
        }
        if (!profile.IsPlus && int.TryParse(Option(OptCrtc), out int crtc))
            profile.CRTCType = crtc;
        profile.Brand = Option(OptBrand);
        profile.FastFDC = Option(OptFastFdc) == Enabled;
        profile.PlayCity = Option(OptPlayCity) == Enabled;
        return profile;
    }

    /// <summary>The model of a machine (Native.CPC_MODEL_*, PLUS_MODEL_*) in a language: 0 English, 1 French, 2 Spanish.</summary>
    static int Localized(int device, int language)
    {
        int[] models = device switch
        {
            Native.CPC_MODEL_464_UK or Native.CPC_MODEL_464_FR or Native.CPC_MODEL_464_SP =>
                [Native.CPC_MODEL_464_UK, Native.CPC_MODEL_464_FR, Native.CPC_MODEL_464_SP],
            Native.CPC_MODEL_664_UK or Native.CPC_MODEL_664_FR =>
                [Native.CPC_MODEL_664_UK, Native.CPC_MODEL_664_FR, Native.CPC_MODEL_664_UK],
            Native.PLUS_MODEL_464_UK or Native.PLUS_MODEL_464_FR or Native.PLUS_MODEL_464_SP =>
                [Native.PLUS_MODEL_464_UK, Native.PLUS_MODEL_464_FR, Native.PLUS_MODEL_464_SP],
            Native.PLUS_MODEL_6128_UK or Native.PLUS_MODEL_6128_FR or Native.PLUS_MODEL_6128_SP =>
                [Native.PLUS_MODEL_6128_UK, Native.PLUS_MODEL_6128_FR, Native.PLUS_MODEL_6128_SP],
            _ => [Native.CPC_MODEL_6128_UK, Native.CPC_MODEL_6128_FR, Native.CPC_MODEL_6128_SP],
        };
        return models[language];
    }

    /// <summary>The monitor and the brightness of the options on the running machine.</summary>
    static void ApplyDisplayOptions()
    {
        if (_machine == null)
            return;
        CpcMachine.Monitor monitor = Option(OptMonitor) switch
        {
            "green" => CpcMachine.Monitor.Green,
            "night" => CpcMachine.Monitor.Night,
            _ => CpcMachine.Monitor.Colour,
        };
        if (!int.TryParse(Option(OptBrightness), out int brightness))
            brightness = 10;
        _machine.SetDisplay(monitor, brightness);
    }

    /// <summary>Options changed in RetroArch: the monitor at once (the machine waits for the restart).</summary>
    static void CheckOptions()
    {
        byte updated = 0;
        if (_environment != null && _environment(EnvGetVariableUpdate, &updated) != 0 && updated != 0)
            ApplyDisplayOptions();
    }
}
