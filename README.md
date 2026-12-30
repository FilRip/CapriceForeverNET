# Caprice Forever .NET

Portage en C# (.NET 10, .NET 11) de **Caprice Forever**, l'émulateur Amstrad CPC 464/664/6128 et CPC+ de Frédéric Coste.
Avec quelques ajouts. Le code d'origine est sous licence GPL v3, ce portage aussi (voir `LICENSE`).
Notez ausi que j'a obté pour Caprice Forever car il s'agit, pour moi, du meilleur de tous. C'est plus un hommage. Sans vouloir être méchant avec les autres, il en existe de très bon, c'est une simple appréciation personnelle.
Et très utile Comme JavaCPC Desktop, très fun.

Pourquoi ce portage ? Parce que, grand fan de cette machine (toujours en possession d'un 6128 et d'un 6128+), ancien programmeur (surtout de demos, fanzines, et de petits jeux gratuits. Seul un seul "grand" jeu a été réalisé par mes soins : "Banlieu" (oui, sans le 'e' à la fin) sur 2 faces, malheureusement introuvable maintenant, sans doute car pas assez distribué)
je voulais surtout apporter des modifications, mais n'étant pas un grand fan du C++, et le code source publique de l'original "Caprice Forever" étant incomplet, je l'ai donc converti en C# pour y apporter des modifications personnelles et peut être deux-trois corrections et facilité son portage sur différentes machines récentes

Voyez les pages wiki pour de la documentation sur cet émulateur https://github.com/FilRip/CapriceForeverNET/wiki

Merci de me supporter par don, Thank you to support me please :

[![Donate with PayPal](https://raw.githubusercontent.com/stefan-niedermann/paypal-donate-button/master/paypal-donate-button.png)](https://www.paypal.com/donate/?hosted_button_id=ZFAW8GC4FZMXW)

## Organisation

```
CapriceForever.sln
src/CapriceForever.Core/          Moteur (bibliothèque .NET 10, aucune dépendance)
    Generated/                    Code C traduit automatiquement (ne pas modifier à la main)
    Runtime/                      Fonctions de support (mémoire, maths, champs de bits)
    Host/CpcMachine.cs            Pilotage du moteur (portage des parties moteur de TEmulator.cpp)
    Imaging/PngWriter.cs          Captures d'écran PNG
    Localization/Lang.cs          Langues de l'interface (fichiers languages/*.ini)
    Net/NetLink.cs                Jeu à deux en réseau : la liaison TCP, l'échange des touches image par image
    Host/CpcMachine.Rewind.cs     Retour arrière : l'état de chaque image, en différences avec la précédente
    Languages/                    fr.ini, en.ini, de.ini, es.ini : tous les textes de l'application
    Symbols/                      firmware.txt, system_variables.txt : les symboles de l'assistant du débogueur
src/CapriceForever.Desktop/       Application de bureau Avalonia (Windows, Linux, macOS)
    Views/MainWindow              Fenêtre principale, menus, clavier
    Views/CpcScreen.cs            Affichage de l'écran du CPC
    Emulation/EmulatorRunner.cs   Boucle d'émulation à 50 images/s (thread dédié)
    Audio/OpenALAudioOutput.cs    Son via OpenAL Soft (comme l'original)
    Input/KeyboardMapper.cs       Clavier PC -> matrice clavier du CPC (par position)
    Mobile/MobileWindow.cs        Android, iOS : les fenêtres deviennent des onglets de la vue principale
    AppTheme.cs                   Thème de l'interface : ses 4 couleurs, les fichiers du dossier Themes
    Updater.cs                    Mise à jour automatique depuis les releases de GitHub (Windows, Linux)
src/CapriceForever.Android/       Version Android (même code que le bureau, compilé avec MOBILE)
src/CapriceForever.iOS/           Version iOS, iPhone et iPad (même code, compilé avec MOBILE, en code natif)
tests/CapriceForever.BootTest/    Test de démarrage, de saisie clavier et ZEXDOC/ZEXALL
tests/CapriceForever.UiTest/      Test de l'interface sans écran (capture de la fenêtre)
tests/CapriceForever.MobileTest/  Test de la version téléphone sur PC (vue unique, onglets, touche Retour)
tests/CapriceForever.NetTest/     Test du jeu en réseau : deux émulateurs reliés, identiques image après image
tools/                            Traducteur C -> C# et scripts de régénération
tools/i18n/                       Recherche des textes restés dans le code (scan.py) et outils de leur passage aux .ini
tools/PackLinux/, PackWindows/    Assemblage des archives (.tar.gz Linux, .zip Windows)
packaging/linux/                  Version Linux : scripts de compilation, d'installation, menu, icônes
packaging/windows/                Version Windows redistribuable (x64, ARM64) : script de compilation
packaging/macos/                  Version macOS : paquet .app, Info.plist, icône, image disque .dmg
packaging/android/                Version Android : script de compilation et de signature du .apk
packaging/ios/                    Version iOS : script de compilation du .ipa (sur Mac), installation
.github/workflows/macos.yml       Compilation de la version macOS (arm64, x64) par GitHub
.github/workflows/ios.yml         Compilation de la version iOS par GitHub (.ipa)
```

### Options de compilation (important)

Les options (`AMSTRAD_PLUS`, `CRTC_ENGINE_V2`, `CRTC_PATCH_3`…) étaient définies dans les fichiers
`Options\*.options.h` et `Patches\*.patches.h` du projet d'origine, absents de la copie disponible.
Hypothèse retenue dans `tools/defines.txt` : toutes les fonctions et tous les correctifs activés, sauf :

- les options que l'auteur désactivait explicitement dans la version 2019 (`CapriceForEveryone`, où elles
  étaient encore écrites dans `Native_CPC.h` et `Native_CPCExecute.c`) : `ENABLE_TAPE_FORCE_PAUSES`, `USE_TAPE_SPEED_ADJUST`, `TAPE_CYCLE_COUNT_FLOAT`, `TMPI_SPEECH_FLOAT_MODE` ;
- exception : `CRTC_PATCH_3`, désactivé en 2019, est **activé** : le code CPC+ de la version 26.10
  (CRTC 3, `PATCH_PLUS_*`) utilise `raster_max`, qui n'est tenu à jour qu'avec ce correctif ; sans lui
  l'écran du CRTC 3 reste vide ;
- `FDC_PATCH_11` : il utilise une constante inexistante (`STA_ND`) et ne compile pas ;
- `DEBUG_VDU_CONSTANTS` : activé en 2019, mais il remplace des constantes CRTC par des valeurs réglables
  depuis l'interface ; sans elles l'image est cassée (à réactiver avec l'écran de réglage correspondant) ;
- les options de débogage, de test et de compatibilité (`_TESTU`, `_TRACE`, `CAPRICE_4_2_ENGINE`,
  `Z80_ORIGINAL_TIMINGS`, `PSG_AY_3_8910`, etc.).

Si les dossiers `Options` et `Patches` sont retrouvés, il suffira d'ajuster `defines.txt` et de régénérer.

## Lancer l'émulateur

```
dotnet run -c Release --project src/CapriceForever.Desktop
```

Ligne de commande : un fichier (ou un dossier) en argument est chargé dans une machine neuve (les disquettes et la
cassette de la session précédente ne sont alors pas remises) :
```
CapriceForever jeu.dsk        (aussi .ipf, .raw : dans le lecteur A)
CapriceForever jeu.cdt        (aussi .tzx, .csw, .wav : dans le lecteur de cassette)
CapriceForever partie.sna     (le snapshot ; .cpr : la cartouche ; .zip : le fichier choisi dans l'archive)
CapriceForever programme.bin  (aussi .bas ou un fichier sans extension : exécuté comme depuis une disquette)
CapriceForever MonDossier     (tous les fichiers du dossier sur une disquette, lancée)
```
Un `.bin`, un `.bas` ou un fichier sans extension est copié sur une disquette DATA neuve (nom AMSDOS tiré du nom du
fichier : 8 lettres ou chiffres, en majuscules ; extension BIN, BAS ou aucune), enregistrée dans le dossier
temporaire (`CapriceForever\NOM.dsk`) et mise dans le lecteur A ; la machine est réinitialisée puis `RUN"NOM.BIN`
est tapé. Avec un en-tête AMSDOS (binaire, BASIC), il est chargé à ses adresses ; sans en-tête, AMSDOS le lit
comme un fichier ASCII (programme BASIC enregistré avec `,A`). Pour un dossier, tous ses fichiers (pas ses
sous-dossiers) vont sur la disquette (noms AMSDOS tirés de leurs noms, un chiffre au bout en cas de doublon), lancée
comme une disquette ordinaire (le programme trouvé par le démarrage automatique de l'original, sinon CAT) ; s'ils
dépassent 178 Ko ou 64 entrées (une disquette DATA), la disquette est une ROMDOS D10 (796 Ko, 128 entrées), sans
question (il faut alors la ROM ParaDOS ou ROMDOS à la place d'AMSDOS pour la lire) ; au-delà, rien n'est fait (un
message le dit). Il faut une machine avec lecteur de disquette.

Les paramètres du Caprice Forever d'origine sont aussi reconnus (majuscules ou minuscules indifférentes ; une
valeur avec des espaces se met entre guillemets, `""` dans les guillemets donnant un `"`) :
```
CapriceForever /DriveA="C:\Jeux\Gunfright.dsk" /Turbo /KeyboardAsJoystick
CapriceForever /NewDiskData /ImportFile=monprog.bin /Command="RUN""MONPROG.BIN"
```
| Paramètre | Effet |
|---|---|
| `/DriveA=fichier` | disquette dans le lecteur A, lancée (démarrage automatique) |
| `/DriveB=fichier` | disquette dans le lecteur B |
| `/Tape=fichier` | cassette insérée, lancée (`RUN"` puis lecture) |
| `/SNA=fichier` | snapshot chargé |
| `/Cartridge=fichier` | cartouche CPC+ (.cpr, .xpr, .cro) |
| `/Settings=fichier` | réglages de la machine lus dans ce fichier (`.ini` de l'original ou `settings.json`) ; les réglages ne sont alors pas réenregistrés |
| `/Script=fichier` | script lancé (comme *Cheats Mode > Scripts*) |
| `/Command=texte` | texte tapé au clavier une fois le BASIC prêt, suivi de Entrée |
| `/NewDiskData` | disquette DATA vierge (`NEWDISK.dsk`, dossier temporaire) dans le lecteur A |
| `/ImportFile=fichier` | fichier copié sur la disquette du lecteur A (en-tête AMSDOS gardé) |
| `/ImportFileNoHeader=fichier` | idem, en-tête AMSDOS retiré |
| `/Turbo` | vitesse maximale |
| `/KeyboardAsJoystick` | clavier en manette |
| `/Minimized`, `/Fullscreen`, `/Windowed` | fenêtre réduite, plein écran ou fenêtrée |
| `/Quiet` | aucun message en fenêtre : ils vont dans la barre d'état |
| `/NoSettingsUpdate` | les réglages ne sont pas enregistrés à la fermeture |
| `/HideAll` | démarre sans rouvrir les fenêtres d'outils de la session précédente (leur liste est gardée pour le démarrage suivant) |
| `/HideMenu` | démarre sans la barre de menus ; F1 (*Affichage > Voir le menu*) l'affiche (absent de l'original) |

L'ordre est celui de l'original : cartouche, disquette A (ou `/NewDiskData`), disquette B, fichier importé,
cassette, snapshot, commande, script, puis manette, turbo et fenêtre. Avec `/Command`, la disquette A et la
cassette ne sont pas lancées automatiquement (c'est la commande qui le fait). Les disquettes et la cassette non
données sont remises depuis la session précédente, comme dans l'original. `/Symbols` n'est pas pris en charge ; un
paramètre inconnu est signalé.

Versions : celle de l'application (propriétés de `CapriceForever.exe`, `<Version>` de
`src/CapriceForever.Desktop/CapriceForever.Desktop.csproj`) et celle du moteur (propriétés de
`CapriceForever.Core.dll`, `<Version>` de `src/CapriceForever.Core/CapriceForever.Core.csproj`), indépendantes, toutes
deux en 2.1 ; *Aide > À propos* affiche les deux.

Les ROMs standard sont **intégrées** à l'application, comme dans l'original (ressources `ROMCPC464_FR`,
`ROMCPC6128_SP`, `ROMAMSDOS`… copiées de `CapriceForEveryone\Resources\Amstrad ROMs`) : « Default OS »,
« Default BASIC », « Default AMSDOS » et « Default Silicon Disc 1.3 » ne demandent aucun fichier. Deux ROMs
d'extension sont aussi intégrées (ressources `ROMM4`, `ROMPARADOS12` et `ROMUSIFAC2`, proposées par *Intégrée ▾* des
ROMs hautes) : « Default M4 Board » (ROM de la carte M4, v2.0.6), « Default ParaDOS 1.2 » et « Default USIfAC II »
(ROM de la carte USIfAC II, firmware 7g). Cocher *Silicon Disc 256 Ko* dans
les réglages met sa ROM intégrée dans le premier emplacement libre (1 à 15, sauf 7) si elle n'y est pas ; le décocher
l'enlève (comme pour Speech dk'tronics).
*Intégrée ▾ > ROM vide (à programmer)* (« Default Blank ROM ») met une ROM haute vide, pour y écrire du code en direct
dans le débogueur : 16 Ko à zéro, sauf un petit en-tête de ROM d'arrière-plan (type 1, version 1.00) dont la seule
commande, `|EMPTY`, est son initialisation (`SCF`, `RET` : rien à faire). Le firmware la reconnaît au démarrage
(« ROM 5 : EMPTY » dans le débogueur) sans rien changer.

**Modifier une ROM** : la fenêtre *Mémoire* (ROM choisie dans sa liste) et l'assembleur du débogueur Z80 (une ROM de
sa liste, ou la mémoire vue par le Z80 là où une ROM est connectée : les instructions affichées sont les siennes)
écrivent dans la ROM elle-même. À la première modification de chaque ROM, une confirmation est demandée ; accordée,
elle vaut pour cette ROM pendant la session, jusqu'au prochain changement des ROMs (*Machine > Réglages de la machine*,
un autre profil du menu *Machine*, un snapshot), où elle est demandée de nouveau ; une ROM vide (à programmer) mise
par les réglages de la machine ne demande rien. Les octets changés sont en couleur
*Octets modifiés*. Quand la machine va relire ses ROMs (une autre ROM dans *Machine > Réglages
de la machine*, un autre profil de *Machine*, un snapshot, la fermeture de l'émulateur), chaque ROM modifiée est
proposée à l'enregistrement dans un fichier choisi (« nom_modifiee.rom » dans le dossier des ROMs) : la ROM d'origine
n'est jamais remplacée directement. *Enregistrer la ROM...* de la fenêtre *Mémoire* écrit à tout moment la ROM
affichée dans un fichier.
Le dossier `Roms` sert aux autres ROMs d'extension (Utopia, Protext…) ; il est cherché à côté de
l'application puis dans ses dossiers parents, sinon : *Fichier > Préférences...* (Dossier des ROMs).

Réglages : dans le dossier `CapriceForever.NET` de l'utilisateur (`C:\Users\<nom>\CapriceForever.NET` sous
Windows, `~/CapriceForever.NET` sous Linux et macOS) : `settings.json` (réglages, mixage, position et taille des
fenêtres) et `keyboard.json` (touches redéfinies). Les fichiers des premières versions (`%AppData%\CapriceForever`)
y sont recopiés au premier démarrage. Les disquettes (A et B) et la cassette insérées à la fermeture sont remises au
démarrage suivant : seul leur chemin est gardé (`DiskA`, `DiskB`, `Tape`, avec `archive.zip|fichier` pour une
archive), les images sont relues dans leurs fichiers ; un fichier qui n'est plus là (déplacé, clé USB retirée) est
signalé et laissé de côté. Chaque fenêtre (principale, débogueur, composants, Disquette, Poke, Mixage,
clavier, test des manettes, configuration, préférences) revient à sa position et à sa taille ; une fenêtre fermée
agrandie se rouvre agrandie, avec sa taille normale gardée ; une position hors des écrans du moment (écran
débranché) n'est pas reprise, la fenêtre est alors centrée sur l'écran principal.

Les fenêtres d'outils ouvertes au moment de quitter sont rouvertes au démarrage suivant, chacune à sa place, une
fois la machine lancée. La liste est gardée dans `OpenWindows` de `settings.json`. Elle comprend :
- le débogueur et les fenêtres des composants ;
- Disquette, Fichiers, Explorateur graphique, Éditeur d'entrées/sorties, Opérations Albireo ;
- la sortie de l'imprimante, Mixage, Poke, Action Replay, Scripts, Contenu de la cassette ;
- Redéfinir les touches.

Les boîtes de dialogue (réglages, préférences, vitesse, conversion de cassette, test des manettes) ne sont pas
rouvertes. Le clavier reste à la fenêtre principale. Avec `/HideAll` sur la ligne de commande, l'émulateur démarre
sans elles, et elles reviendront au démarrage suivant.

Machines : *Machine > Modèle / profil* propose les modèles intégrés et les profils `.ini` de Caprice Forever,
dans le sous-menu *Profils de Caprice Forever (dossier Settings)*. Les 18 profils de Caprice Forever (464 et 6128
UK, FR, SP, le 464 avec ou sans DDI-1 et 64 Ko, les 464 Plus et 6128 Plus) sont fournis dans le dossier `Settings`
à côté du programme (`src/CapriceForever.Desktop/Settings`, copié à la compilation) : c'est le dossier des profils
par défaut. Un autre se choisit dans *Fichier > Préférences* (*Dossier des profils (Settings)* ; *Par défaut* y
revient). Sans dossier `Settings` à côté du programme (Android, iOS), c'est celui voisin du dossier `Roms` choisi
dans les préférences, comme dans l'original (pour `...\Caprice Forever\Roms`, `...\Caprice Forever\Settings`). *Machine > Réglages de la machine* (F4) : modèle, marque (Amstrad, Schneider, Orion…), type de CRTC
0 à 4, lecteur de disquette, extensions mémoire, ROM basse et ROMs hautes. Les profils s'ouvrent et
s'enregistrent au format `.ini` d'origine (les clés non gérées sont conservées).

CPC+ : 464 Plus et 6128 Plus (UK, FR, SP) avec l'ASIC (4096 couleurs, sprites matériels, DMA sonore,
défilement fin). Le système (BASIC, AMSDOS, Burnin' Rubber) est dans la cartouche.

Les trois cartouches système (anglaise, française, espagnole) sont **intégrées** à `CapriceForever.Core.dll`
(`Resources/Roms/CPC_PLUS_UK.cpr`, `_FR`, `_SP`). Elles portent les noms « Default CPC+ UK », « Default CPC+ FR »
et « Default CPC+ SP », comme « Default BASIC » pour les ROMs, et ne demandent aucun fichier. Chaque CPC+
démarre par défaut sur celle de sa langue. On les choisit à deux endroits :
- dans *Machine > Réglages de la machine*, ligne *Cartouche* : « Défaut » donne la cartouche de la langue du
  modèle, « Intégrée ▾ » propose les trois ;
- par *Cartouche > Cartouche système du CPC+* : *Français*, *Anglais* ou *Espagnol*, qui donnent aussi un CPC+ de
  cette langue (pour le clavier), ou `CPC_PLUS.CPR` du dossier des ROMs comme dans l'original.

Un profil qui nomme `CPC_PLUS.CPR` utilise ce fichier s'il est dans le dossier des ROMs, sinon la cartouche
intégrée de la langue du modèle. *Cartouche > Insérer* (ou glisser un `.cpr` sur la fenêtre) passe la machine en
CPC+ de la même langue et démarre la cartouche. *Cartouche > Éjecter* enlève la cartouche insérée (par le menu, un
glisser-déposer ou `|CTR` de la carte M4) : le CPC+ redémarre sur la cartouche système de sa langue (grisé quand la
machine n'est pas un CPC+ ou qu'elle est déjà sur sa cartouche système). Les profils `.ini` « PLUS » d'origine sont reconnus ; si leur
cartouche (`Cartridges\...`) est absente, la cartouche système intégrée de leur langue est utilisée (un message le
signale).
Les snapshots CPC+ (bloc `CPC+`) se chargent et s'enregistrent, avec leur cartouche (voir *Snapshots et cartouche* plus bas) ; un snapshot sans cartouche garde la cartouche en cours.

**Cartouches de plus de 512 Ko** (le port cartouche du Plus n'en voit que 512 Ko, 32 pages de 16 Ko : le programme
change lui-même ce qu'il voit). Elles s'insèrent comme un `.cpr` (menu, glisser-déposer, `/Cartridge=`, archives
`.zip` / `.rar`, core libretro) :
- **XPR** (RASM, `BUILDCPR EXTENDED`, jusqu'à 4 Mo) : des blocs de `NBBK` banques ; une lecture de la banque 0 à
  `&3F00-&3FFF` choisit le bloc `&FF -` l'octet bas de l'adresse (cette lecture rend encore l'octet de l'ancien bloc ;
  un bloc absent ne change rien) ;
- **CPR étendu** (chunks `cb32` à `cb95`, 1,5 Mo) : la même commutation, par blocs de 32 banques ;
- **CRO** (format « Containers ROms » de Logon System) : des groupes `GRRO` (numéro `GNUM`, libellé, masque `GMSK`,
  ROMs placées par `RPHY`) ; le premier groupe du fichier est actif au démarrage. Le programme change de groupe par
  des lectures seules, depuis la RAM : `&133C` puis `&25C4` (sans autre lecture de la cartouche entre elles), puis
  `&0010` (sélection : l'octet bas de l'adresse de la lecture suivante est le `GNUM`) ou `&0011` (question : les deux
  lectures suivantes rendent le `GNUM` puis l'état, 0 correct, 1 groupe inconnu).

Une réinitialisation revient au premier bloc ou groupe.

**Explorateur de cartouche** (*Cartouche > Explorer* ; sans CPC+, on choisit d'abord une cartouche, qui est
insérée) : la cartouche telle que son fichier la contient, banque de 16 Ko après banque, présentée comme la fenêtre
*Mémoire* (lignes d'octets et leur texte). La liste « Banque » donne pour chacune son bloc ou groupe (XPR, CPR
étendu, CRO), sa page là, « vue en page N » quand le Plus la voit maintenant, et le nom de la ROM quand elle commence
comme une ROM haute. « Adresses » : Auto (là où la banque est vue : &0000 pour la page 0, &C000 pour les autres) ou
&0000, &4000, &8000, &C000. *Aller* accepte une adresse ou `banque:adresse` (`3:&C100`). La recherche (texte ou
hexadécimal, `??` pour un octet quelconque) parcourt toutes les banques. *Exporter la banque* écrit ses 16 Ko dans un
fichier `.bin`, *Importer dans la banque* y lit un fichier du PC (sans son en-tête AMSDOS). Deux raccourcis, depuis
l'octet encadré (*Aller*, recherche) ou la première ligne affichée : *Désassembler* ouvre le débogueur Z80 sur la page
où le Plus voit la banque (la machine est mise en pause ; une banque que le Plus ne voit pas en ce moment ne peut pas
y être montrée), *Graphismes* ouvre l'explorateur graphique sur la source « Cartouche », à cette banque.
Double-clic sur un octet : saisie en hexadécimal, dans le texte : saisie de caractères. La modification est appliquée
**tout de suite** dans le CPC quand la banque est vue (le Z80 lit le nouvel octet) ; la cartouche est alors marquée
modifiée : une étoile suit son nom dans la barre d'état. Son fichier n'est écrit que par *Enregistrer* (ou
*Enregistrer sous...*), ou quand la machine va relire la cartouche : éjection, autre cartouche, autre machine ou
réglages, chargement d'un snapshot, fermeture de l'émulateur (la question est posée, comme pour les disquettes). Seuls
les octets des banques sont remis à leur place dans le fichier, le reste (en-têtes, chunks `REMU`, libellés des
groupes) est gardé tel quel. Une cartouche intégrée, ou lue dans une archive `.zip` / `.rar`, s'enregistre sous un
autre nom, qui devient la cartouche de la machine.
Le débogueur Z80 et la fenêtre *Mémoire* proposent les pages de la cartouche dans leur liste « Mémoire » (« Cartouche
page 0 (&0000) », « Cartouche page 1 (&C000) »...), pour les désassembler ; l'explorateur graphique a la source
« Cartouche » (toutes ses banques à la suite).

**Snapshots et cartouche** : un snapshot pris sur un CPC+ contient sa cartouche (sauf une cartouche système non
modifiée), dans deux chunks : `CART` (celui d'ACE, lu par d'autres émulateurs : les pages vues par le Plus) et `CFCR`
(Caprice Forever : le fichier complet de la cartouche avec ses modifications, son nom, le bloc ou groupe en cours). Le
charger redémarre le CPC+ sur cette cartouche, au bloc ou groupe où elle était, modifiée si elle l'était. Le
snapshot garde aussi la dernière valeur de RMR2 (la page de la cartouche à la place de la ROM basse, octet &8F5 du
chunk `CPC+`, comme ACE et No$CPC). Les états du core libretro ne contiennent pas la cartouche (c'est le contenu
chargé).

Clavier : les touches du PC correspondent aux touches du CPC **par position** ; le CPC français se
comporte donc en AZERTY et l'anglais en QWERTY, comme les vraies machines. Entrée = RETURN,
Entrée du pavé = ENTER, Retour arrière = DEL, Suppr = CLR, Alt gauche = COPY, pavé numérique = f0 à f9.
Raccourcis : F1 voir ou cacher le menu (*Affichage > Voir le menu* ; en plein écran, avec la barre d'état), F2 ouvrir et lancer, F3 sauvegarde rapide, Maj+F3 chargement rapide, F4 réglages de la machine, F10 STOP du Multiface 2, Fin bouton rouge du Hacker, F5 réinitialiser, F6/F7 lecture/stop cassette, Pause, F11 plein écran,
*Affichage > Voir la barre d'état* (cochée par défaut, retenue dans les préférences) cache ou affiche la barre en bas de
la fenêtre (absent de l'original). Un clic gauche sur l'état du son dans la barre (*Actif* / *Coupé*) coupe ou remet le son,
comme *Son > Couper le son* (Ctrl+F12) ; un clic droit ouvre *Son > Mixage*. Un clic sur la vitesse (en bas à droite)
ouvre juste au-dessus le menu *Machine > Vitesse*. Le bouton Power (⏻), à gauche du son, réinitialise le CPC (F5).

Fenêtre trop étroite pour tous les menus : les titres passent sur deux lignes (ceux qui ne tiennent pas sur la
première vont sur la seconde) ; si deux lignes ne suffisent toujours pas, elles sont équilibrées et des boutons ◀ ▶
à droite de la barre de menus (ou la molette sur la barre) font défiler les titres.
F12 débogueur Z80, Ctrl+F12 couper le son. Fermer la fenêtre principale quitte l'application (avec les fenêtres d'outils).

*Entrées > Saisir le contenu du presse-papiers* (Ctrl+Maj+V ; Ctrl+V seul reste une combinaison du CPC) : le texte
du presse-papiers est tapé au clavier du CPC, touche après touche, par exemple un listing BASIC copié d'une page web.
- **Retours à la ligne** : chaque ligne finit par RETURN, suivi d'une courte pause pour que le CPC ait le temps de
  prendre la ligne ou d'afficher ce qu'elle produit.
- **Caractères adaptés au clavier de la machine** :
  - les guillemets et apostrophes typographiques (’ “ ” « »), les tirets, les points de suspension et les espaces
    insécables sont remplacés par leurs équivalents simples ;
  - les accents sont tapés sur un CPC français, et deviennent la lettre simple sur un CPC anglais ou espagnol ;
  - les caractères sans touche (€…) sont ignorés, et leur nombre est indiqué.
- **Vitesse** : un texte de plus de 40 caractères est tapé en vitesse maximale, qui revient à la normale à la fin.
  La barre d'état indique les caractères restants.
- **Arrêter** : pendant la saisie, la même entrée du menu devient *Arrêter la saisie du presse-papiers*.

Manettes : les manettes USB/Bluetooth (Xbox, PlayStation…) sont reconnues via SDL2, branchées à chaud ;
la 1re est le joystick 1 du CPC, la 2e le joystick 2. Croix/stick gauche = directions, A/X/gâchette droite =
feu 1, B/Y/gâchette gauche = feu 2, START = ESPACE (désactivable). F8 : clavier comme joystick (flèches,
Ctrl gauche = feu 1, Alt gauche = feu 2). F9 : vitesse maximale. Son : *Son > Amplification* (x2 par défaut ;
le signal est centré comme à la sortie d'un vrai CPC).

Écrans tactiles (Android, iOS, et PC à écran tactile ; à la souris aussi) :
- *Entrées > Afficher le clavier visuel du CPC* : un clavier de CPC 6128 (bloc principal, pavé f0 à f9, flèches) aux
  touches de la langue de la machine (UK, AZERTY français, espagnol). Sous l'écran quand la fenêtre est plus haute que
  large (portrait), à sa droite sinon (paysage : le pavé et les flèches passent sous le bloc principal). Une touche
  reste appuyée tant que le doigt est dessus (le CPC la répète). SHIFT et CTRL se verrouillent d'un appui (allumés,
  les inscriptions suivent) jusqu'au relâchement de la touche suivante ; un second appui les relâche. Caché par
  défaut sur PC, affiché par défaut sur Android et iOS. Au-dessus des touches, centré, un bouton « A ↔ B » inverse
  les disquettes (comme *Disquettes > Inverser les disquettes*).
- *Entrées > Afficher le joystick tactile* : par-dessus l'écran, en semi-transparence, le manche (8 directions) en
  bas à gauche et les boutons de tir 1 et 2 en bas à droite. Chaque doigt est suivi à part (diriger et tirer en même
  temps). C'est le joystick 1, avec les manettes et le clavier comme joystick. Seuls le manche et les boutons prennent
  les appuis : le reste de l'écran les reçoit comme d'habitude. *Entrées > Transparence du joystick tactile* : de 10 %
  à 90 % (50 % par défaut).
- *Machine > Afficher raccourcis pour voir le menu et le clavier* (coché par défaut) : une grande touche ▶ (1 touche
  de large, 3 de haut) dans le clavier visuel cache d'un coup le clavier et le menu ; en paysage, elle est à gauche,
  contre l'écran du CPC, sur la ligne des flèches, en portrait au-dessus des flèches. Une fois cachés, une touche ◀
  de même taille, au milieu du bord droit de l'écran du CPC et aussi transparente que le joystick tactile, les
  réaffiche. Sur Android, ◀ est là dès le démarrage (plein écran) : c'est l'équivalent de la touche Retour. Sur iOS,
  qui n'a pas de touche Retour, les deux touches sont toujours là (la case n'est pas dans le menu).

Barre d'état : la souris sur le nom d'une disquette, de la cassette ou de la cartouche affiche le chemin complet de
son fichier (`archive.zip > fichier` pour une archive). Une étoile suit le nom d'une disquette modifiée par le CPC et
pas encore enregistrée (`A: jeu.dsk *`). Un clic droit sur le nom d'une disquette l'éjecte, exactement comme
*Disquettes > Lecteur A (ou B) > Éjecter* : si elle est modifiée, la question Enregistrer / Ne pas enregistrer /
Annuler est posée.

Pause : bouton à gauche de la barre d'état (deux barres ; pendant la pause, un triangle vert pour remettre la machine
en route), comme *Machine > Pause* et la touche Pause.

Vitesse (*Machine > Vitesse*) : 50 %, 100 % (vitesse normale), 150 %, 200 %, ou *Choisir la vitesse...* pour une
valeur de 5 % à 1000 %. Le son suit la vitesse, plus grave ou plus aigu, comme une cassette qui tournerait à une autre
vitesse (rééchantillonnage, envoyé à la carte son par blocs de 20 ms quelle que soit la vitesse). Les enregistrements
WAV et vidéo gardent le son et le rythme du vrai CPC. La vitesse choisie est gardée et rappelée dans la barre d'état
(« Vitesse 150 % : 149 % », vitesse demandée puis mesurée). *Vitesse maximale* (F9) reste à part : aussi vite que
possible, quelle que soit la vitesse choisie.

*Entrées > Utiliser la redéfinition des touches du clavier* (cochée par défaut) : cochée, les touches sont
positionnelles (ou redéfinies) : la touche du PC qui est à la place d'une touche du CPC appuie sur cette touche, comme
sur la vraie machine. Décochée, une touche qui donne un caractère sur le PC (lettres, chiffres, signes, espace) tape
ce caractère sur le CPC, avec les touches et SHIFT qu'il y faut : sur un clavier PC français, la touche à gauche du
SHIFT droit écrit `!` (et non le `=` de la touche du CPC à cet endroit), et `1` se tape avec SHIFT comme sur le PC.
Un caractère que le CPC n'a pas (é sur un CPC anglais) est ignoré. Les touches `/ * - +` du pavé numérique tapent
leur signe, cochée ou non (le CPC n'a pas de touche à leur place ; cochée, sauf si l'une d'elles a reçu une touche du
CPC dans *Redéfinir les touches du clavier*). Les chiffres du pavé numérique (touches f0 à f9), les flèches,
RETURN, DEL, SHIFT, CONTROL, COPY et les combinaisons avec CONTROL restent positionnels. Le choix est gardé.

Clavier (*Entrées > Redéfinir les touches du clavier*) : un clavier complet de CPC 6128 avec le joystick 0 ;
cliquer une touche du CPC, appuyer sur la touche du PC voulue, *Affecter*. Sous chaque touche du CPC sont
indiquées les touches du PC qui l'actionnent. *Par défaut* revient à la disposition d'origine (positionnelle).
Onglets *Clavier UK*, *Clavier FR (AZERTY)*, *Clavier SP* (marquage des touches des CPC anglais, français et
espagnols, repris de l'original) et *Codes CPC* (numéros de touche du firmware, ceux d'INKEY(n) et KEY DEF n, avec en option la ligne et le bit de la
matrice lus directement par les programmes) ; avec le clavier FR, les touches du PC
sont nommées comme sur un clavier AZERTY. Le choix est gardé.
La disposition est enregistrée dans `keyboard.json` (à côté de `settings.json`, dans le dossier
`CapriceForever.NET` de l'utilisateur) et rechargée au démarrage. F2 à F12 et Pause restent réservées aux raccourcis de l'émulateur.

Imprimante (*Imprimante > Rediriger la sortie...*, case à cocher) : tout ce que le CPC envoie à l'imprimante (port
Centronics &EFxx : `PRINT #8,"Hello world!"`, `LIST #8`, les programmes qui impriment) est écrit dans un fichier
texte choisi au moment de cocher (créé, ou remplacé). Les caractères arrivent tels que le CPC les envoie (7 bits,
lignes terminées par CR LF) et le fichier est vidé à chaque image : on peut le lire pendant que le CPC imprime.
Un nouveau clic décoche et ferme le fichier ; le chemin est rappelé dans le menu. La redirection suit les
changements de machine. Sans redirection (ni fenêtre de sortie ouverte), l'imprimante ne retient rien et ne
bloque pas les programmes.
*Imprimante > Voir la sortie...* : une fenêtre montre le texte imprimé depuis le lancement de l'émulateur, au fur
et à mesure (même sans redirection : l'imprimante est en ligne tant que la fenêtre est ouverte). Par défaut une
dizaine de lignes de 80 caractères, sur fond blanc ; le texte s'agrandit avec la fenêtre, avec des barres de
défilement verticale et horizontale (les lignes ne sont pas coupées). « Copier tout » et « Effacer ». Comme une
vraie imprimante, le CPC envoie environ 100 caractères par seconde.

Cheats Mode (aide pour les jeux où il faut secouer le joystick très vite, comme dans Caprice Forever) :
- mode Decathlon : le joystick 1 va à gauche puis à droite en alternance ;
- mode Combat School : le joystick 1 tourne (gauche, haut, droite, bas).
Un seul mode à la fois. La vitesse se règle par *Plus vite* / *Plus lentement* ou, pendant le jeu, par gauche /
droite du joystick 1 (manette ou clavier-joystick) : de 1 mouvement toutes les 2 images (1 pour Combat School)
à 1 toutes les 15 images, 8 au départ. Les autres directions et les boutons de feu restent utilisables.
*Poke...* : écrit un octet à une adresse de la mémoire vue par le Z80 (nombre de vies...). Adresse et valeur en
décimal comme le POKE du BASIC, ou en hexadécimal avec &, #, $, 0x ou h. *Valider* (ou Entrée) écrit la valeur,
autant de fois que voulu ; la fenêtre indique l'ancienne valeur.

*Action Replay...* : trouve l'adresse d'un compteur (vies, énergie, temps...) en comparant la mémoire écrite par
le Z80 entre deux moments du jeu. « Nouvelle recherche » (faite aussi à l'ouverture) prend une photo des 64 Ko ;
« Égal », « Différent », « Plus petit » et « Plus grand » ne gardent que les adresses dont l'octet se compare ainsi
à sa valeur précédente, ou à une valeur fixe. Les 4 banques de 16 Ko peuvent être exclues. Les résultats
(adresse, ancienne et nouvelle valeur) s'affichent seuls jusqu'à 200 (bouton « Afficher les résultats » au-delà).
Sur un résultat : point d'arrêt en écriture dans le débogueur (pour trouver la routine qui change le compteur),
« Voir en mémoire » (ou double-clic), et, en plus de l'original, « Écrire » une nouvelle valeur.

*Scripts...* : les scripts de Caprice Forever (port de `TFormCheatScripts` et des classes `TCheatAction*`). Le
script se tape dans la fenêtre, se charge et se sauvegarde en fichier texte (Charger, Sauvegarder), s'exécute
(Exécuter, puis Arrêter pendant qu'il tourne ; la ligne en cours est affichée) ; *Instructions* ouvre la liste
des commandes. Une commande par ligne (`;` commentaire, `:nom` étiquette) : goto (saut sans condition) et savedrivea / savedriveb (enregistrent la disquette ; drivea= la remplace sans l'enregistrer), ajouts de cette version, autotype, autotypeandwait, wait, poke,
diff, equal, reset, end, exit, pause, keydown, keyup, drivea, driveb, ejecta, ejectb, flipsides, swapdrives,
copyfile, tape, tapeplay, tapestop, tapecounter, tape2wav, tape2csw, tape2ppi, mf2stop, mf2reset, screenshot,
screenshotmode2, screendiff, screendiffmode2, fullspeed, realspeed, et celles trouvées dans les sources de
l'original (drivea_wp, driveb_wp, drivemotor, tapemotor, taperecord, creatediskdata, customspeed, loadsna,
savesna, cpckeypressed, pressedkeyscount, keyshiftpressed, keyctrlpressed, winkeydown, winkeyup, mouse,
mousepos, mousedown, mouseup, sectorflagsa, loadprofile, audiovolume, resumescriptatreset, refreshdisplay,
noscreenshot, notape, noprinter). Comme dans l'original, un reset fait par l'utilisateur arrête le script, sauf
après resumescriptatreset. Le script avance au rythme du CPC (une étape par image), les commandes immédiates s'enchaînent dans la
même image. Une ligne non reconnue est signalée et ignorée. Ajout : `\n` dans autotype = RETURN. Le texte et le
fichier du script sont gardés.

Souris (*Entrées*, comme dans Caprice Forever) : la souris du PC peut jouer le rôle d'un périphérique du CPC.
Choisir à nouveau le même rétablit la souris normale.
- Maj+F7 : souris Symbiface II (boutons gauche, milieu, droit). Avec elle, l'horloge de la Symbiface II est là aussi
  (ajout : &FD15 choix du registre, &FD14 lecture/écriture ; une DS12887 à l'heure du PC, sa mémoire gardée tant
  que la machine vit) : SymbOS s'en sert pour reconnaître la carte, et donc utiliser sa souris (et afficher l'heure) ;
- Maj+F8 : souris AMX (déplacements sur le port joystick, boutons = feu 1, feu 3, feu 2) ;
- souris Multiplay, port A (boutons en &F990, déplacements en &F992/&F993), sans raccourci comme dans l'original ;
- Maj+F9 : crayon optique (l'adresse du CRTC sous le pointeur est lue par R16/R17) ;
- Maj+F10 : pistolet Magnum Light Phaser (crayon optique, visée tant que la gâchette est appuyée) ;
- Maj+F11 : pistolet Gunstick (gâchette = feu 1, rayon détecté = bas) ;
- Maj+F12 : pistolet West Phaser (gâchette = feu 2 pendant 20 ms, rayon détecté = haut).
Les pistolets « voient » les pixels clairs sous le viseur (pointeur en croix) ; pour les souris le pointeur
est caché sur l'écran du CPC, le programme dessine le sien.
La visée est mesurée pendant le dessin de l'image (ajout) : quand le moteur dessine les lignes autour du pointeur,
il note pour chaque caractère du CRTC son adresse, sa colonne et les pixels qu'il couvre. Le crayon optique donne
l'adresse du caractère sous le pointeur ; le Gunstick et le West Phaser guettent le faisceau sur sa colonne ; le
Magnum Light Phaser, dont le capteur voit un disque autour de la visée (2 lignes de caractères de rayon), se
déclenche sur le premier pixel clair de ce disque dans l'ordre du balayage, et R16/R17 prennent l'adresse de ce
caractère plus 2 (retard du pistolet et du CRTC). Sur un fond clair, c'est donc au-dessus de la visée, comme avec
le vrai pistolet : le menu du disque Magnum Light Phaser compte là-dessus (la ligne lue doit être 2 à 3 lignes
au-dessus du jeu visé). L'original estimait ces valeurs avec une formule tirée de R0, R2, R4 et R7, juste pour
certains réglages du CRTC seulement : elle sert encore tant que rien n'est mesuré (visée dans la bordure).

Sessions (*Fichier > Enregistrer une session (.snr)* / *Rejouer une session (.snr)*), format « CPC Sessions » de
Caprice Forever : l'enregistrement prend un snapshot puis note, image par image, chaque touche et chaque mouvement de
joystick (clavier, manettes, frappe automatique, Cheats Mode) ; la lecture remet la machine du snapshot, ses
disquettes, et rejoue exactement la partie (le clavier est ignoré pendant la lecture). Les disquettes sont cherchées
à leur place d'origine, sinon par leur nom dans le dossier de la session. Un bouton dans la barre d'état (● ou ▶ SNR
avec la durée) arrête l'enregistrement ou la lecture. Non enregistrés : souris, pistolets et cassette.

Sessions SNR 2 (*Fichier > Enregistrer / Rejouer une session SNR 2 (.snr2)*), format propre à Caprice Forever .NET,
qui se rejoue seul sur n'importe quel PC : en plus de ce que contient un SNR, le fichier garde la machine (modèle,
CRTC, mémoire, périphériques) avec toutes ses ROMs et sa cartouche, toute la RAM et l'état fin du Z80, du CRTC, du
Gate Array, du PPI, du PSG et de l'ASIC, les disquettes telles qu'elles sont en mémoire (modifications non
enregistrées comprises), la cassette avec sa position, la souris ou le pistolet branché ; puis, image par image, en
plus du clavier : disquettes et cassettes insérées, éjectées, protégées, lecture / arrêt / rembobinage de la
cassette, reset, bouton de la Multiface 2, souris et pistolets, et les changements faits avec les outils (Poke,
registres du débogueur, assembleur, registres du CRTC, encres, couleurs de l'ASIC). Les écritures du CPC sur les
disquettes se refont à l'identique pendant la lecture. Le fichier est compressé. Si la machine change pendant un
enregistrement (modèle, snapshot...), la session est écrite avec ce qui a été enregistré.

Mixage (*Son > Mixage...*) : une barre de volume par source, de 0 à 200 % (100 % = niveau d'origine), appliquée tout
de suite et gardée : Speaker (le PSG, donc aussi le DMA du CPC+ et les bips), Lecteur (bruits du lecteur de disquette),
Cassette (le son du chargement), Speech (Techni-Musique, dk'tronics, SSA-1), Digiblaster et PlayCity.
L'amplification générale du menu Son s'applique en plus.

En haut de la fenêtre Mixage, la liste *Sortie audio* propose les sorties du système : haut-parleurs, casque,
écran HDMI…
- **D'où vient la liste** : c'est OpenAL Soft qui la fournit (`alcGetString`, `ALC_ALL_DEVICES_SPECIFIER`). Sous
  Linux, ce sont les sorties de PulseAudio ou de PipeWire, ou les cartes ALSA.
- **Sélection** : la sortie en service est choisie à l'ouverture. *Sortie par défaut du système* suit le réglage du
  système.
- **Changement** : il est immédiat, l'émulation et le volume continuent.
- **Mémorisation** : le choix est gardé (`AudioDevice` dans `settings.json`). Une sortie qui n'existe plus au
  démarrage (casque débranché) est remplacée par celle par défaut et marquée « (absent) » dans la liste.

Bruits du lecteur de disquette (case *Son > Activer le son du lecteur de disquette*, cochée par défaut et gardée ;
décochée, le lecteur se tait sans perdre le volume choisi dans Mixage), sur toutes les machines qui en ont un (6128, 664, 464 avec DDI-1 / FD-1, CPC+) :
le moteur (`SOUND_FDC_MOTOR_6128.wav`, 200 ms = un tour de disquette à 300 tr/min) tourne en boucle tant que le
moteur est allumé (port &FA7E), avec une montée pendant les 300 ms du démarrage et une descente à l'arrêt ; la tête
(`SOUND_FDC_HEAD_6128.wav`, 12 ms) claque à chaque changement de piste du FDC, à l'échantillon près : « brrrt » des
déplacements sur plusieurs pistes, « tac... tac... » d'une lecture piste après piste. Rien n'est entendu en vitesse
maximale (turbo, turbo automatique du lecteur), qui coupe tout le son.

Création d'une disquette (*Disquettes > Création d'une disquette...*) : l'emplacement du fichier, puis le format
(deux questions à la suite), d'après la table des formats de l'original (`Common/disk_format.h`) : DATA (178 Ko,
secteurs &C1 à &C9) ou SYSTEM (« Vendor », 169 Ko, secteurs &41 à &49, 2 pistes gardées pour CP/M), 40 pistes,
1 face, 9 secteurs de 512 octets entrelacés, remplis de &E5 (catalogue vide) ; ou ROMDOS D10 (796 Ko, 80 pistes,
2 faces, 10 secteurs &11 à &1A de 512 octets, blocs de 2 Ko, 128 entrées de catalogue : le format « D10 » de ROMDOS,
lu aussi par ParaDOS, qu'il faut mettre à la place d'AMSDOS pour le lire sur le CPC, par exemple la ROM intégrée
« Default ParaDOS 1.2 » dans l'emplacement 7). Dans la même question : case
« Insérer » (cochée) et boutons Lecteur A / Lecteur B (le premier lecteur vide est proposé) pour mettre la nouvelle
disquette tout de suite dans le lecteur choisi (celle qui y était est d'abord enregistrée si le CPC l'a modifiée).

Inverser les disquettes (*Disquettes > Inverser les disquettes (A ↔ B)*) : la disquette de A passe dans B et celle
de B dans A ; un lecteur vide passe vide de l'autre côté. Les modifications non enregistrées, le nom, le chemin et la
protection en écriture suivent la disquette (elle reste « modifiée », l'enregistrement sera toujours proposé).

Insérer un répertoire (*Disquettes > Lecteur A (ou B) > Insérer un répertoire...*) : un dossier du PC est choisi,
ses fichiers sont copiés sur une disquette temporaire au format DATA, mise dans le lecteur (sans lancer de RUN).
S'ils dépassent 178 Ko (ou 64 entrées) mais tiennent sur une ROMDOS D10 (796 Ko, 128 entrées), une question propose
de créer plutôt une disquette ROMDOS D10 (lue avec la ROM ParaDOS ou ROMDOS à la place d'AMSDOS) ; *Annuler* ne fait
rien. Au-delà de 796 Ko, un message le dit et rien n'est fait.
Si l'autre lecteur a déjà une disquette temporaire au même nom, celle-ci reçoit le suffixe `-2`. Sur Android et iOS,
le dossier est lu par le sélecteur de dossiers du système.

Insérer des disquettes (*Disquettes > Insérer des disquettes...*, en bas du menu) : plusieurs fichiers choisis d'un
coup, triés par nom ; le premier va dans le lecteur A, le second dans le lecteur B. Un message liste ceux qui n'ont
pas été insérés (au-delà de deux).

Voyant du lecteur de disquette : dans la barre d'état, l'icône du lecteur avec sa lettre (A ou B) tant que le CPC lit
la disquette (lettre en rouge quand il écrit), gardée 120 ms après chaque accès pour qu'un accès court se voie ;
une info-bulle précise lecture ou écriture.

Créer une cassette (*Cassette > Créer une cassette...*) : l'emplacement du fichier, puis une cassette vierge est
insérée, touche REC enfoncée (comme `RecordTape` de l'original). Quand le CPC enregistre (SAVE), le bit d'écriture
cassette du PPI est relevé 44 100 fois par seconde ; le tout est écrit en WAV 8 bits mono (le format des cassettes
enregistrées par l'original), à chaque arrêt du moteur. La barre d'état affiche « ● REC » et la durée. Lecture,
Stop ou Rembobiner terminent l'enregistrement : la cassette redevient une cassette ordinaire, au début, que LOAD
relit ; Éjecter, un changement de machine ou la fermeture de l'émulateur écrivent aussi le fichier.

Contenu de la cassette (*Cassette > Voir le contenu...*, « Tape CDT viewer » de l'original) : les blocs de la
cassette CDT / TZX insérée, une couleur par type (données standard ou turbo avec le nom du fichier AMSDOS et le
numéro de bloc, ton pur, impulsions, enregistrement direct, pause, groupe, texte, message, infos d'archive,
matériel...), le bloc en cours de lecture marqué ▶ et suivi pendant la lecture ; nombre de blocs et durée totale.
À droite, le détail du bloc choisi : *Infos* (position, durée et champs du bloc), *Données* (hexadécimal et texte),
*En-tête* (l'en-tête AMSDOS de l'enregistrement : nom, type, longueur, adresses, CRC) et *Paramètres* (les durées
des impulsions des blocs &11, &12 et &15, modifiables dans la cassette en mémoire, « Appliquer »). *Bloc lu*
sélectionne le bloc en cours, *Aller au bloc* un autre, *Lire à partir de ce bloc* en fait le prochain bloc lu.
Une cassette WAV ou CSW n'a pas de blocs : la fenêtre le dit.

Convertir une cassette (*Cassette > Convertir...*) : CDT / TZX, WAV et CSW dans tous les sens. La cassette insérée
est proposée comme source, la destination prend son nom avec la nouvelle extension (modifiable). La cassette est
d'abord lue en impulsions (WAV : seuil à 0 ; CSW : ses durées ; CDT : jouée par le moteur sur une copie, la
cassette du lecteur n'est pas touchée), puis écrite :
- WAV 8 bits mono, à 22 050, 44 100, 48 000 ou 96 000 Hz ;
- CDT, au choix : *Blocs de données (&11)* (les blocs du firmware du CPC, son pilote, synchro et octets, deviennent
  des blocs turbo avec les durées mesurées, les silences des pauses &20, et ce qui n'est pas reconnu, chargeur
  spécial ou bruit, reste en enregistrement direct &15 ; fichier compact, comme CSW2CDT), ou *Enregistrement direct
  seulement (&15)* (tout échantillon par échantillon : n'importe quel chargeur protégé) ;
- CSW 1.01 (RLE).
Essai avec la cassette originale de 1942 : CDT → WAV (33 Mo) → CDT redonne les 60 blocs de données identiques
octet pour octet (67 Ko), et le jeu se charge depuis ce CDT.

Convertir une cassette en disquette (*Cassette > Convertir en disquette...*) : les fichiers d'une cassette (CDT / TZX,
WAV ou CSW ; la cassette insérée est proposée) sont copiés sur une nouvelle disquette DSK, au format *DATA* (178 Ko)
ou *SYSTEM* (169 Ko, 2 pistes réservées à CP/M). La fenêtre liste les fichiers trouvés (nom sur la cassette, type,
adresse de chargement et d'exécution, taille, nom sur la disquette, état), chacun avec une case à cocher : tous sont
cochés au départ (*Tout cocher*, *Tout décocher*) et seuls les fichiers cochés sont copiés ; un fichier illisible
n'est pas cochable. *Convertir* écrit la disquette (le nom de
la cassette avec l'extension .dsk par défaut) et peut l'insérer dans le lecteur A, et lancer le programme.
- Les fichiers sont lus dans les blocs au format standard du firmware (enregistrement d'en-tête &2C et de données
  &16, segments de 256 octets vérifiés par leur CRC), regroupés par leurs numéros de bloc ; une WAV, une CSW ou une
  CDT en enregistrement direct est d'abord décodée. Les chargeurs spéciaux (turbo, protections) ne sont pas lus.
- Noms AMSDOS : celui de la cassette (lettres et chiffres, 8 + 3), extension BAS (BASIC, ASCII) ou BIN par défaut,
  un chiffre ajouté aux noms en double, SANSNOM pour un fichier sans nom. En-tête AMSDOS avec le type, l'adresse,
  la longueur et l'exécution de la cassette ; pas d'en-tête pour un fichier ASCII. Un programme BASIC protégé est
  chiffré comme le BASIC le fait sur disquette (il ne l'est pas sur cassette).
- Un fichier illisible (CRC), incomplet ou qui ne tient plus sur la disquette est signalé, les autres sont écrits.
- Un chargeur BASIC qui charge ses fichiers par leur nom marche en général aussi depuis la disquette (AMSDOS ignore
  le « ! » des noms et cherche NOM, NOM.BAS puis NOM.BIN). Mais l'AMSDOS se réserve de la mémoire : un programme qui
  l'occupe aussi (1942, chargé de &0258 à &A668) donne « Memory full », comme depuis la cassette sur un CPC 6128.

Enregistrer sur une cassette qui a déjà des données (*Cassette > Enregistrer (REC) à la position actuelle*), comme
sur une vraie cassette : l'enregistrement part de la position de la cassette, efface ce qui est dessous et garde ce
qui suit. *Aller à la fin (après les données)* (sous Rembobiner) place la cassette juste après ses dernières données
(une demi-seconde après), et *Enregistrer à la suite (REC à la fin)* fait les deux d'un coup, pour ajouter des
programmes. Une cassette WAV est enregistrée dans son fichier ; une CDT, une CSW ou une cassette d'archive dans un
nouveau fichier WAV (demandé), la cassette d'origine étant d'abord convertie en échantillons (comme
`ConvertCDTToPPI` de l'original).

Relais de la cassette (`SOUND_K7_RELAY_464.wav`, 7 ms) : le « clac » du relais du moteur quand le CPC lance la
cassette, en lecture comme en écriture (bit 4 du port C du PPI), sur toutes les machines ; au volume de
*Son > Mixage > Cassette*.

Enregistrement du son (*Son > Enregistrer le son dans un fichier WAV*) : tout ce que l'émulateur envoie à la carte
son (PSG, DMA du CPC+, bips, Techni-Musique, PlayCity, Digiblaster), en WAV 16 bits stéréo, avec l'amplification
choisie. La fréquence se choisit avant : celle d'origine du son de l'émulateur (62 500 Hz) ou 44 100 Hz (qualité CD,
conversion par interpolation sinc à 32 points qui coupe proprement les aigus au-dessus de 20 kHz). Le son est enregistré même quand il est coupé (Ctrl+F12) ou sans
carte son ; pas pendant la vitesse maximale (turbo). Pendant l'enregistrement, un bouton ■ REC dans la barre d'état
(avec la durée) l'arrête à tout moment ; fermer l'application termine aussi le fichier proprement.

Enregistrement en YM (*Son > Enregistrer le son dans un fichier YM*) : les registres du PSG (AY-3-8912) relevés à
chaque image (50 Hz), dans un fichier YM5 non compressé, entrelacé, horloge 1 MHz, terminé par `End!` ; lisible par
les lecteurs de musique YM (et compressible ensuite avec LHA si l'on veut). Le registre 13 (forme d'enveloppe) vaut
&FF dans une image où le CPC ne l'a pas écrit (pour ne pas relancer l'enveloppe) ; le bit d'enveloppe des volumes
(registres 8 à 10) est reconstitué. Pendant l'enregistrement, un bouton « REC YM mm:ss » dans la barre d'état
l'arrête ; il continue après un changement de machine, et le fichier est terminé à l'arrêt ou en quittant.
Essai : la musique de Gunfright comparée à un YM de référence, voies et volumes identiques sur 5 418 images.

Enregistrement vidéo (*Fichier > Enregistrer une vidéo...*), image et son, sous Windows, Linux et macOS :
- `.avi` : intégré, rien à installer. Images en Motion JPEG (qualité 90) et son PCM 16 bits stéréo à 48 000 Hz, dans
  un AVI OpenDML (AVI 2.0, sans limite de taille : segments de 1 Go avec leurs index), lu par VLC, les lecteurs de
  Windows, ffmpeg et les logiciels de montage. Environ 4 Mo par seconde ;
- `.mp4` : H.264 + AAC, beaucoup plus compact, proposé quand ffmpeg est installé (dans le PATH, ou à côté de
  l'émulateur). Les images vont à ffmpeg par un tube, le son dans un WAV temporaire, les deux sont réunis à l'arrêt.
Une image par image du CPC (50 par seconde) avec le son qui lui correspond, quelle que soit la vitesse de
l'émulateur : une vidéo enregistrée en turbo (ou avec le chargement rapide) se lit à la vitesse réelle du CPC, avec
son son. Les lignes du CPC sont doublées (768 x 544, la forme de l'écran du moniteur). Le son est celui de
l'émulateur avec l'amplification choisie, même coupé. Pause et points d'arrêt du débogueur : rien n'est enregistré
pendant ce temps. Un bouton ■ VIDÉO dans la barre d'état (avec la durée) arrête l'enregistrement ; fermer
l'application termine aussi la vidéo.

Fichiers : disquettes `.dsk`, `.ipf` et `.raw` (lecteurs A et B, enregistrement des modifications), cassettes `.cdt`, `.tzx`,
`.csw` et `.wav`, snapshots `.sna` (chargement et enregistrement). Un fichier glissé sur la fenêtre est
chargé et lancé automatiquement (`RUN"` détecté sur la disquette, `|TAPE` + `RUN"` pour une cassette).
Archives `.zip` et `.rar` : acceptées partout (ouvrir et lancer, glisser-déposer, menus des lecteurs, cassette,
snapshot, cartouche ; les `.rar`, RAR 1.5 à 5 et archives « solides », sont lues avec SharpCompress, en C#). Un seul fichier compatible est inséré directement ; s'il y en a plusieurs, une
fenêtre demande lequel insérer. L'archive n'est jamais modifiée : une disquette d'archive modifiée par le CPC
s'enregistre dans un nouveau fichier `.dsk` (proposé à côté de l'archive).

Disquettes IPF (SPS/CAPS) et RAW (CT Raw de KryoFlux) : converties en DSK étendu au chargement par le
décodeur de l'original (portage de `TIPFContainer`/`TRAWContainer`, sans la DLL CAPS) : secteurs faibles, GAP3
particuliers et erreurs de CRC conservés. L'image d'origine n'est jamais réécrite (enregistrement en `.dsk`).
`tests/tools/mkipf.py` et `mkraw.py` fabriquent des images de test à partir d'un DSK.

Périphériques (*Machine > Réglages de la machine*, F4, et profils `.ini`) :
- **Multiface 2** : bouton STOP rouge = F10 (*Entrées > Bouton STOP du Multiface 2*). ROM intégrée
  (identique à `multface.rom`) ou fichier au choix ; la RAM du Multiface est conservée au reset.
  Bouton RESET (*Entrées > Bouton RESET du Multiface 2*, absent de l'original) : réinitialise le CPC en gardant
  la mémoire du Multiface, qui revient à son état de mise sous tension.
- **Le Hacker / Hackit** (Duchet Computers, Siren Software) : une ROM d'avant-plan, un interrupteur et un bouton
  rouge qui réinitialise le CPC. Allumé, sa ROM répond comme ROM haute 0 à la place du BASIC : au reset, le CPC
  démarre sur Le Hacker, et la mémoire (qu'un reset n'efface pas) contient encore le programme qui tournait, à
  examiner, modifier ou sauver. *Réglages de la machine > Le Hacker / Hackit*, avec le fichier de sa ROM (elle n'est
  pas fournie avec l'émulateur). Le bouton rouge est la touche Fin (*Entrées > Bouton rouge du Hacker*, sur un
  téléphone) : il allume Le Hacker et réinitialise le CPC en gardant sa mémoire. *Réinitialiser* (F5) l'éteint : le
  BASIC revient. Sa commande BASIC fonctionne (elle prend la ROM 1, où, sans ROM, répond le BASIC du CPC).
- **Carte M4** (Duke, www.spinpoint.org) : carte d'extension avec une carte micro SD et le Wi-Fi. Voir *Carte M4*
  plus bas.
- **USIfAC II** (ikonsgr) : carte d'extension avec une clé USB et l'émulation de disquettes. Voir *USIfAC II* plus
  bas.
- **Net4CPC** (salafek) : carte Ethernet (WIZnet W5100S). Voir *Net4CPC* plus bas.
- **Cyboard** (salafek) : un Symbiface II sans RAM ni ROM, avec un module Ethernet. Voir *Cyboard* plus bas.
- **Symbiface II** (Dr.Zed, 2006) : disque dur IDE (un dossier du PC), 512 Ko de RAM, 32 ROM réinscriptibles,
  souris PS/2 et horloge. Voir *Symbiface II* plus bas.
- **RSF3 / Symbiface 3** (TMTlogic) : 128 ROM, 2 Mo de RAM, clé USB et carte SD (deux dossiers du PC), souris USB,
  horloge, Wi-Fi (réseau du PC) ; compatible Symbiface II. Voir *RSF3* plus bas.
- **Techni-Musique** (synthétiseur vocal TMPI, MEA 8000) : la voix est mélangée au son du CPC, échantillon par
  échantillon. Test : disquette de démonstration, `RUN"DEMO"` (horloge parlante toutes les 10 secondes).
- **PlayCity** : deux puces AY supplémentaires (ports &F8xx/&F9xx), en stéréo, plus son CTC.
- **Digiblaster** : convertisseur 8 bits sur le port imprimante (&EFxx).
- **Speech dk'tronics** et **Speech Amstrad SSA-1** (synthétiseurs vocaux à puce SP0256-AL2, clés `.ini` d'origine
  `DKTronicsSpeech` et `SSA1`) : un seul à la fois, cocher l'un décoche l'autre. Absents des sources de Caprice
  Forever, ils viennent de JavaCPC (Markus Hohmann, `jemu.core.device.speech`) : un enregistrement WAV par allophone
  (64), un jeu de sons par interface (`Resources/Speech/SSA1` et `Resources/Speech/DKTronics`, intégrés à la DLL).
  Le CPC écrit le numéro de l'allophone (0 à 63) sur le port et y lit l'état de la puce :
  dk'tronics en &FBFE (bit 7 = LRQ : 1 occupé, 0 prêt) ; SSA-1 en &FBEE, aussi &FAEE (seuls A10, A4 et A0 décodés ;
  bit 7 = SBY : 1 silence, 0 parle ; bit 6 = LRQ). La puce a un tampon d'un allophone : celui écrit pendant qu'elle
  parle attend (LRQ = 1) et passe à la fin du précédent ; la durée de chaque allophone est celle de son
  enregistrement, comptée en cycles du Z80 (les programmes qui attendent LRQ marchent à toute vitesse). Les
  allophones sont joués à la suite, mélangés au son du CPC (volume Speech du mixage).
  La ROM de la dk'tronics (`DKSPEECH.ROM`, « SPEECH ROM 1.1 » : `|SAY`, `|SPEAK`, `|SPON`, `|SPOF`...) est intégrée
  à la DLL (`Default DK'Tronics Speech`, bouton *Intégrée* des ROMs hautes). Cocher *Speech dk'tronics* la place
  dans le premier emplacement libre (1 à 15, sauf 7) si elle n'y est pas ; le décocher (ou cocher la SSA-1)
  l'enlève de la liste (ainsi qu'un fichier `DKSPEECH...`). Exemple : `10 |SPON` / `20 |SAY,"HELLO"` /
  `30 |SPOF`. La SSA-1 n'a pas de ROM : son pilote se charge depuis sa cassette ou sa disquette (`RUN"SSA1"`).

Stockage (*Réglages de la machine*, section *Stockage*, et clés `.ini` d'origine `XMEM`, `XMEMBoot`, `XMEM_SST`,
`XMass`, `Albireo`, `XMemROM`, `XMassFilename`, `SharedDirectory` ; `HD20`, `HD20Filename` pour le HD20). Un fichier
ou un dossier donné par son seul nom est rangé dans le dossier des réglages : `X-Mem/`, `X-Mass/`, `HD20/`, et
`Share/` par défaut pour l'Albireo.

**X-Mem** : 512 Ko de flash, soit 32 ROMs, plus 512 Ko de RAM (576 Ko au total).
- **ROMs** : toutes les ROMs hautes sauf la 7 (AMSDOS) sont prises dans la flash.
- **Démarrer sur la X-Mem** : le système vient de la page 7 de la flash et le BASIC de la page 0.
- **Le fichier** :
  - *Créer* fait une flash vierge (512 Ko à &FF, `New X-Mem.xmem`) ;
  - quand le CPC programme la flash, elle est réenregistrée dans son fichier deux secondes après la dernière
    écriture, ainsi qu'au reset et à l'arrêt de la machine ;
  - un fichier absent désactive la X-Mem, avec un message.
- **Winbond ou SST** : les deux fabricants de la puce flash montée sur les cartes. Les logiciels qui écrivent la
  flash ne la programment pas de la même façon ; l'émulation suit celle choisie, et c'est aussi l'identifiant que
  la puce renvoie.

**X-Mass** : interface IDE (ports &FD08 à &FD0F) avec un disque de 128 ou 512 Mo, sous forme de fichier image.
- **Créer** : fait une image de la taille choisie, déjà formatée comme une carte préparée sur un PC (table de
  partitions, une partition FAT32 à 1 Mo du début). `fsck.fat` la trouve correcte.
- **Accès depuis le PC** : on peut y copier des fichiers, par exemple avec `mtools` : `mcopy -i image.xmass@@1M`.
- **Géométrie** : celle que renvoie la commande IDENTIFY est déduite de la taille : 500 cylindres × 16 têtes
  × 32 secteurs pour 128 Mo, 1015 × 16 × 63 pour 512 Mo.
- **Barre d'état** : « X-Mass ▶ » en lecture, « X-Mass ● » en écriture.
- **Logiciel** : le CPC a besoin d'un pilote pour la X-Mass, par exemple UniDOS avec son module FatFs.
  Montage essayé : UniDOS en ROM 7, `fatfs-p1.rom` en 8 (au-dessus d'UniDOS et en dessous de 16), `fatfs-p2.rom`
  en 9, `fatfs-ft.rom` en 10. Le disque est alors le lecteur `IDE:` (« SymbifaceII/X-Mass hard disk ») :
  `LOAD"IDE:"`, `CAT`, `RUN`, `SAVE`. Après ces opérations, `fsck.fat` trouve toujours l'image correcte.

**Dobbertin HD20** : disque dur de 21 Mo derrière un contrôleur SASI (ports &FBE0 à &FBE4), d'après l'émulation de
CPCSyntaxError. Il n'est pas dans l'original.
- **L'image** : les secteurs du disque à la suite, ((cylindre × 4 + tête) × 17 + secteur) × 512 ; 614 cylindres,
  4 têtes, 17 secteurs de 512 octets, soit 21 377 024 octets (comme `HD20_01.IMG` de TMTLOGIC). *Créer* fait une
  image vierge (secteurs à &E5 : quatre lecteurs CP/M vides). Les écritures vont directement dans le fichier ; une
  image en lecture seule fait échouer les écritures. Une image absente désactive le HD20, avec un message.
- **Le contrôleur** : &FBE0 données (les 6 octets de la commande, les octets des secteurs, puis l'octet d'état),
  &FBE1 la phase du bus, &FBE2 sélection en écriture et présence en lecture, &FBE3-&FBE4 retour au bus libre.
  Commandes : test unit ready, recalibrate, request sense, format track, read, write, seek, drive parameters.
- **Logiciel** : le CPC a besoin de la ROM X-DDOS 2.10 dans une ROM haute ; elle montre le disque en lecteurs E: à H:
  (cylindres 0, 153, 306 et 459). FutureOS sait aussi s'en servir.
- **Symbiface 3** : sans HD20 coché ici, l'image `HD20\HD20_01.IMG` de la clé USB de la RSF3 est utilisée, comme le
  mode HD20 de la carte.
- **Barre d'état** : « HD20 ▶ » en lecture, « HD20 ● » en écriture ; l'éditeur d'entrées/sorties décrit ses ports.
- **Essayé** sans la ROM X-DDOS : un programme du CPC lit un secteur par les ports, le réécrit
  ailleurs, et l'image contient bien le secteur écrit.

**Albireo** (puce USB CH376, ports &FE80 et suivants) : la carte microSD est un dossier du PC.
- **Utilisation** : avec UniDOS en ROM 7 et son module `albireo.rom` dans un autre emplacement (UniTools en plus si
  l'on veut), le dossier est le lecteur `SD:` du CPC :
  - `LOAD"SD:"` puis `CAT`, `RUN"JEU"`, `SAVE"PROG"` ;
  - `|REN`, `|ERA` ;
  - les sous-dossiers : `LOAD"SD:JEUX"`.
  
  UniDOS y range aussi sa mémoire de réglages (`!UNIDOS!.NVM`).
- **Différences avec l'original** :
  - les noms sont trouvés sans tenir compte de la casse, ce qui est nécessaire sous Linux et macOS ;
  - les noms trop longs pour le CPC lui sont présentés en 8.3 (`UNNOMD~1.TXT`) et restent utilisables ;
  - le CPC ne peut pas sortir du dossier partagé ;
  - `BYTE_LOCATE` &FFFFFFFF va à la fin du fichier.
- **Port USB** : il n'est pas émulé, comme dans l'original. UniDOS l'interroge régulièrement et reçoit « pas de
  périphérique ».
- **Outils > Opérations Albireo** : suit les opérations du CPC sur le dossier (ouverture, lecture, écriture,
  liste, effacement…), avec leur résultat. Le bouton *Suivi actif* met le suivi en pause, et *Tout afficher*
  montre aussi chaque commande et chaque octet échangés.

**Carte M4** (Duke) : *Réglages de la machine > Périphériques > Carte M4*, avec en dessous le dossier de sa carte
SD et la carte réseau du PC à utiliser (clés `.ini` `M4Board`, `M4Directory` et `M4Interface`). Absente des sources
de Caprice Forever ; faite d'après le source de la ROM et la documentation de Duke (`m4info.txt`, dépôt
`M4Duke/m4rom` pour les numéros des commandes).
- **La ROM** : cocher la case met la ROM intégrée (« Default M4 Board », *Intégrée ▾ > M4 Board 2.0.6*) en 6 dans
  la liste des ROMs hautes, à la place de celle qui y est, sauf si une ROM M4 (intégrée ou fichier `M4...`) y est
  déjà ; la décocher l'enlève de la liste. Un fichier `M4ROM` (« M4 BOARD ») peut aussi servir. Sans
  elle, un message le signale ; à l'inverse, la ROM sans la case cochée fait redémarrer le CPC en boucle (comme sans
  la carte). Au démarrage : « M4 Board v2.0.6 » sous la version du BASIC. *M4* s'affiche dans la barre d'état.
- **Fonctionnement** : la ROM envoie chaque commande sur le port &FE00 (octets) et la lance par une écriture sur
  &FC00 ; la carte répond dans sa propre ROM, qu'elle peut écrire : réponse en &E800, configuration en &F400
  (gardée jusqu'à la remise sous tension : remise à zéro par *Réinitialiser*), table des sockets en &FE00.
- **Carte SD** : un dossier du PC (`M4 SD` dans le dossier des réglages par défaut). Au démarrage, la carte SD est
  le lecteur courant : `CAT`, `LOAD`, `RUN`, `SAVE`, `|DIR` (avec filtre : `|DIR,"*.BAS"`), `|LS` (noms longs),
  `|CD` (`|CD,".."`, `|CD,"/"`), `|MKDIR`, `|ERA` (jokers), `|REN`, `|COPYF`, `|LONGNAME`, `|TIME` (heure du PC),
  `|VERSION`. Un `AUTOEXEC.BAS` à la racine est lancé au démarrage, comme sur la vraie carte.
  - Les noms sont trouvés sans tenir compte de la casse ; un nom long est aussi trouvé par son nom 8.3, celui que
    montre `CAT` (`LONGFI~1.TXT`).
  - Comme AMSDOS : un nom sans extension est cherché tel quel, puis en `.BAS` et `.BIN` ; un fichier enregistré sans
    extension reçoit `.BAS` ou `.BIN` selon son type. Les fichiers gardent leur en-tête AMSDOS.
  - Le CPC ne peut pas sortir du dossier de la carte.
- **Disquettes** : `|DISC` revient à AMSDOS (puis `|A`, `|B`), `|SD` retourne sur la carte SD, `|TAPE` sur la
  cassette. `|FCP,"A:JEU.BIN","C:JEU.BIN"` copie entre les lecteurs (`A:`, `B:`, `C:` la carte SD, `T:` la cassette).
- **Images DSK** : une image `.dsk` de la carte s'ouvre comme un dossier : `|CD,"JEU.DSK"` (`CAT` montre
  « Drive C:/JEU.DSK »), `|CD,".."` pour en sortir. On y lit et écrit les fichiers (`LOAD`, `RUN`, `SAVE`, `|ERA`,
  `|REN`), et les commandes de secteurs du BIOS (&84 et &85) lisent et écrivent ceux de l'image ; l'image est
  réécrite sur le PC à chaque modification. `|DSKX,"JEU.DSK","/DOSSIER"` extrait ses fichiers dans un dossier de la
  carte. Formats AMSDOS (Data, Système) seulement : pas de ROMDOS ni de PARADOS 80, pas de formatage de piste.
- **Jeux de disquette convertis en cartouche** (GX4000, « CPR DSK images » de la carte) : une cartouche `.CPR` qui
  contient la disquette d'origine s'ouvre comme une image DSK, en lecture seule : `|CD,"1942.CPR"`, `CAT`, `LOAD`,
  `RUN`, `|DSKX`. Ces cartouches ont le système, le BASIC et un AMSDOS modifié dans leurs premières pages, puis la
  zone de données de la disquette (format DATA) : ses blocs de 1 Ko à la suite, du catalogue (blocs 0 et 1) aux
  fichiers, à partir du début d'une page (la page 3 pour 1942). La page est trouvée en cherchant un catalogue
  AMSDOS valide, et la disquette est refaite en image DSK DATA. Essai : 1942 (`RUN"1942"`, et `LOAD"1942.ECR"`
  affiche l'écran titre).
- **Archives ZIP** (ajout de l'émulateur, la vraie carte ne les connaît pas) : une archive `.zip` de la carte s'ouvre
  aussi comme un dossier : `|CD,"JEUX.ZIP"` (`CAT` montre « Drive C:/JEUX.ZIP »), avec ses sous-dossiers
  (`|CD,"SOUS"`, `|CD,".."`) ; `|CD,".."` à sa racine ou `|CD,"/"` en sortent. On y fait tout comme sur la carte :
  `CAT` (noms longs en 8.3), `LOAD`, `RUN`, `SAVE`, `|ERA`, `|REN`, `|MKDIR`, `|COPYF` (entre l'archive et la
  carte aussi), `|DSKX`. Une image DSK ou une cartouche `.CPR` de l'archive s'ouvre comme sur la carte
  (`|CD,"JEU.DSK"`), et ses modifications sont écrites dans l'archive. L'archive est lue en mémoire à l'entrée
  (64 Mo au plus une fois décompressée) et réécrite entièrement à chaque modification. Un chemin depuis la racine
  (`/JEUX.ZIP/X.BAS`) n'entre pas dans une archive : il faut y être.
- **Archives RAR** (ajout de l'émulateur aussi) : une archive `.rar` s'ouvre de la même façon (`|CD,"JEUX.RAR"`,
  sous-dossiers, `CAT`, `LOAD`, `RUN`, `|COPYF` vers la carte, une image DSK ou une cartouche dedans s'ouvre), mais en
  lecture seule (aucun programme libre n'écrit le RAR) : `SAVE`, `|ERA`, `|REN`, `|MKDIR` y répondent « Read only (RAR
  archive). ». Lue en mémoire à l'entrée (64 Mo au plus), en une passe pour une archive solide.
- **Images ISO** (CD, DVD ; ajout de l'émulateur aussi) : une image `.iso` (ISO 9660) s'ouvre de la même façon,
  en lecture seule : `|CD,"CPC.ISO"`, ses dossiers, `CAT` (fichiers marqués en lecture seule, tailles en Mo au-delà
  de 9999K), `LOAD`, `RUN`, `|COPYF` vers la carte, `|DSKX`, et les images DSK ou cartouches qu'elle contient
  (en lecture seule). Noms longs Joliet, sinon Rock Ridge, sinon les noms ISO 9660. L'image n'est pas chargée : seuls
  les dossiers parcourus sont gardés en mémoire et les fichiers sont lus dans l'image à la demande (une image de
  700 Mo s'ouvre et se copie avec moins de 100 Mo de mémoire pour tout l'émulateur). Un `SAVE` y est refusé (la ROM
  affiche alors « File already open »).
- **Réseau** : celui du PC, par la carte réseau choisie dans les réglages (*Celle du système* par défaut), sans
  émulation du Wi-Fi. `|NETSTAT` (IP, masque, passerelle, DNS et MAC de la carte), `|HTTPGET,"adresse"` (télécharge
  dans le dossier courant de la carte SD ; l'émulation attend la fin, 30 secondes au plus), `|HTTPMEM,"adresse",&4000,
  taille` (télécharge le début du fichier, taille octets au plus, dans la mémoire du CPC), et pour les programmes :
  sockets TCP en client et en serveur (connexion, envoi, réception, attente d'un client), résolution des noms,
  téléchargement en mémoire. Les connexions et réceptions se font en arrière-plan ; leur état est remis dans la
  table des sockets à chaque image. TCP seulement, comme la vraie carte ; `|NETSET`, `|WIFI` et `|UPGRADE` ne font
  rien. Essayé avec les exemples de Duke (dépôt `M4Duke/M4examples`) : `telnet.bin` et `tcpserv.bin`.
- **Cartouches** (CPC+) : `|CTRUP,"JEU.CPR"` copie une cartouche de la carte SD (`.CPR` ou binaire, 512 Ko au plus)
  dans la « flash » de la carte (`m4/cartridge.cpr` sur la carte SD, gardée d'une session à l'autre) ; `|CTR` la
  démarre, comme *Médias > Insérer une cartouche* (la machine devient un CPC+ si besoin et redémarre dessus ; la vraie
  carte plante sur un CPC qui n'est pas un Plus).
- **Instantanés** : `|SNA,"JEU.SNA"` charge un instantané (64 ou 128 Ko) de la carte SD. Un instantané v3 à mémoire
  compressée (taille de mémoire à 0 dans l'en-tête, blocs `MEM0` et `MEM1` compressés en RLE avec &E5) est décompressé
  par la carte (commande C_SNAFLAT) : la ROM le lit ensuite comme un instantané non compressé. À son
  démarrage, la carte sélectionne la ROM haute de l'instantané (octet &55 de l'en-tête) et finit le saut de la ROM
  M4 d'un coup : un instantané pris dans une ROM (BASIC…) repart bien. L'instantané doit venir du même modèle (un
  instantané de 464 pris dans le BASIC 1.0 plante sur un 6128). Le nom passé par `|SNA` est suivi de 3 octets de
  plus : il s'arrête au premier caractère de contrôle ou guillemet.
- **ROMs de la carte** : comme la vraie carte, elle garde ses ROMs sur sa carte SD, dans `m4/romslots.bin` (32 ROMs
  de 16 Ko) et `m4/romconfig.bin` (pour chaque emplacement : 0 éteinte, 1 allumée, 2 envoyée et à flasher, et son
  nom), créés vides au premier démarrage. Une ROM allumée remplace, dans son emplacement, celle de la liste des ROMs
  de la machine (pas la ROM M4 elle-même).
  - `|ROMUP,"UTOPIA.ROM",15` : envoie une ROM de la carte SD (avec ou sans en-tête AMSDOS) dans l'emplacement 15 ;
  - `|ROMSET,15,0` / `|ROMSET,15,1` : éteint ou rallume l'emplacement ;
  - `|ROMUPD` : applique les changements (les ROMs envoyées sont « flashées ») ; un reset du CPC (`CALL 0`) les
    initialise ;
  - `|M4HELP` liste les ROMs 0 à 31, `|M4HELP,15` les commandes d'une ROM ;
  - `|M4ROMOFF` : éteint la ROM M4 et réinitialise le CPC (pour la vraie disquette ou une cartouche CPC+) ;
  - `|ROMSOFF` : éteint toutes les ROMs ; `|ROMSOFF,6,1` toutes sauf la 6, avec un reset (`,0` : sans reset).
    L'AMSDOS du CPC (ROM 7) n'est pas une ROM de la carte et reste là.
  
  Ces deux extinctions durent jusqu'à la prochaine mise sous tension : *Réinitialiser* (F5) remet toutes les ROMs.
  Essai : Utopia envoyée en 15 (`|HELP` d'Utopia répond, `|M4HELP` la montre), `|ROMSOFF,6,1` puis `|M4ROMOFF`.

**USIfAC II** (Universal Serial Interface for Amstrad CPC II, de John Konstantopoulos « ikonsgr ») : *Réglages de la
machine > Périphériques > USIfAC II*, avec en dessous le dossier de sa clé USB.
- **La carte** : elle n'a pas d'EPROM. Son microcontrôleur (un PIC 18F47Q10) répond lui-même aux lectures de sa ROM
  et sert, selon les adresses lues, d'autres morceaux de code (aide, jeux, terminal…) ; il parle au Z80 par les
  ports &FBD0 à &FBDF. L'émulateur reproduit ce que fait le programme du PIC (son source en Great Cow BASIC, firmware
  7g), avec ses tables (ressource `USIFAC2PIC`), et le module USB CH376 relié à son port série.
- **La ROM** : cocher la case met la ROM intégrée (« Default USIfAC II », *Intégrée ▾ > USIfAC II (7g)*) en 5 dans
  la liste des ROMs hautes, à la place de celle qui y est, sauf si une ROM USIfAC y est déjà ; la décocher l'enlève.
  Au démarrage : « USB Device Connected at 1Mbps » et « USIfAC II Enhanced (7g) ». La fin de la ROM (&FC00-&FFFD)
  est l'EEPROM du PIC (`|WROM`, `|LROM`), gardée avec ses réglages dans le dossier caché `.usifac` de la clé.
- **Clé USB** : un dossier du PC (`USIfAC USB` dans le dossier des réglages par défaut), activée dès le démarrage
  (comme `OUT &FBD1,92` sur la vraie carte). Les noms sont vus en 8.3 et en majuscules (un nom plus long devient
  « LONGNA~1.DSK »). En mode direct, `CAT`, `LOAD`, `RUN`, `SAVE` vont sur la clé ; `|CAT`, `|CD,"DOSSIER"` (`|CD`
  seul remonte, `|CDR` va à la racine), `|MD`, `|DEL`, `|DELD`, `|TYPE`, `|SIZE`, `|UCOPY`, `|MAN` aussi. `|DIS` revient
  aux disquettes. Sur un 464 (BASIC 1.0) : `a$="JEUX":|CD,@a$`.
- **Images DSK** : `|MG,"JEU.DSK"` (et `|MG2` à `|MG4`) choisit une image de la clé, `|FDC` active l'émulation du
  contrôleur de disquettes : l'image prend la place de la disquette du lecteur A (`CAT`, `RUN"`, `SAVE` : ce qui est
  écrit retourne dans le fichier de l'image). `|FDC` à nouveau (ou `|DIS`, *Réinitialiser*) remet la disquette
  d'avant. `|SMG` montre les 4 emplacements, `OUT &FBD1,70` à `73` en choisit un.
- **Bouton de changement de disquette** de la carte : touche Origine (*Entrées > Changer de disquette de la
  USIfAC II*, sur une machine avec la USIfAC II ; sinon Origine reste une touche du CPC). Chaque appui passe à
  l'image suivante parmi celles choisies par `|MG`, `|MG2`, `|MG3`, `|MG4` (après la 4, la 1 ; les emplacements
  vides sont sautés, comme sur la carte) ; avec `|FDC` actif, elle prend la place de la précédente dans le lecteur
  A. Un message montre le numéro et le nom de l'image.
- **ParaDOS** : `|DOS,2` puis `|464` : le CPC redémarre avec le ParaDOS de la carte et l'image en lecteur A (images
  ROMDOS D10 de 800 Ko par exemple) ; `|DOS,1` revient à AMSDOS. Les RSX de la carte reviennent au prochain
  *Réinitialiser*. Il faut une machine avec lecteur de disquette.
- **Instantanés** : `|SNA,"JEU.SNA"` (6128 : aussi les instantanés de 128 Ko). Comme sur la vraie carte, le code
  final est placé en &FFA6 : un instantané pris avec la ROM haute allumée (dans le BASIC par exemple) demande une
  autre adresse : `|SNA,"JEU.SNA",&9000`.
- **Gestionnaire de fichiers** de l'auteur (`file_manager.zip`, copié à la racine de la clé) : `RUN"FM`, répondre
  `N` à « Old board? » (la carte émulée a le firmware 7g).
- **Module série** (sous le dossier de la clé) : *Aucun* (par défaut), *Wi-Fi (ESP8266)* ou *Bluetooth (HC-05)*,
  branché sur le port série de la carte à côté de la clé USB. Il répond quand le port série n'est pas à la vitesse
  de la clé USB (1 Mbps, ou 9600 bps) : la vraie carte les distingue aussi par la vitesse. Comme sur la vraie carte,
  un programme qui change la vitesse du port alors que la clé est active (mode direct) peut rester bloqué à la fin
  (la fermeture du fichier attend la clé) : `OUT &FBD1,8` coupe d'abord la clé (`|USB` la remet).
- **Wi-Fi** : la carte réseau choisie (*Celle du système* ou une carte du PC) fait office de module ESP8266
  (firmware AT 1.7). `|WF` (le `|WIFI` du guide) le configure : le point d'accès et le mot de passe sont
  acceptés tels quels (« Connect to Access point...ok »), puis la connexion à « host » et « port » est une vraie
  connexion TCP par la carte choisie, en mode transparent (ce qui est écrit en &FBD0 part, ce qui arrive se lit en
  &FBD0). Commandes AT : `AT`, `ATE0/1`, `AT+RST`, `AT+GMR`, `AT+CWMODE`, `AT+CWJAP`, `AT+CWQAP`, `AT+CWLAP`,
  `AT+CIFSR`, `AT+CIPMUX`, `AT+CIPMODE`, `AT+CIPSTART` (TCP, UDP), `AT+CIPSEND` (`=n` ou transparent, `+++` seul pour
  en sortir), `AT+CIPCLOSE`, `AT+CIPSTATUS`, `AT+CIPSERVER`, `AT+CIPDOMAIN`, `AT+PING` ; les données reçues arrivent
  en `+IPD,n:...` (ou `+IPD,id,n:...`), au débit du port série. `|USB` revient à la clé. Essai : `AT+CIPSTART` vers
  un serveur TCP local, `AT+CIPSEND=5` « HELLO », réponse reçue en `+IPD`.
- **Bluetooth** : une liaison série sans fil, transparente : ce que le CPC écrit en &FBD0 part vers l'appareil relié,
  ce qu'il envoie arrive dans le tampon de réception. *Relié à* :
  - *Un port série du PC* (`COM3`, `/dev/ttyUSB0`…) : un vrai port, un port virtuel (com0com sous Windows : à
    l'autre bout l'utilitaire Windows de la carte, `|EN`, `|2PC`, `|2CPC`, ou un terminal), ou le port d'un PC
    appairé à un vrai HC-05. Il est ouvert à la vitesse du port série de la carte (`|SET`, `OUT &FBD1,10` à `23`)
    et rouvert s'il disparaît. Les ports du PC sont listés sous la liste.
  - *Se connecter à (hôte:port)* : une connexion TCP, refaite toutes les 2 secondes tant qu'elle n'est pas établie ;
  - *Attendre une connexion (port)* : le module attend une connexion TCP sur ce port (deux Caprice Forever reliés :
    l'un attend, l'autre s'y connecte).

  Sans liaison (port non ouvert, pas de connexion), le module répond à ses commandes AT (`AT`, `AT+VERSION?`,
  `AT+NAME`, `AT+UART`, `AT+ROLE`…), comme un vrai HC-05 en mode AT. Essais : « PING FROM CPC » reçu par un
  programme du PC et « REPLY FROM PC » affiché par le CPC, par TCP (dans les deux sens) et par un port série
  virtuel (socat).
- **Le reste** : `|HELP`, `|STAT`, les jeux intégrés `|GALA`, `|PACMAN`, `|KGOR`. La liaison avec l'utilitaire
  Windows de la carte (`|EN`, `|2PC`, `|2CPC`…) passe par le Bluetooth relié à un port série (virtuel) du PC, ou
  par le Wi-Fi (`|WF` se connecte au serveur TCP de l'utilitaire, « Direct Mode 1 ») ; pas essayée ici (pas de
  Windows). Pas émulé : `|464` sur un 464 sans lecteur de disquette.

**Net4CPC** (carte Ethernet de salafek, aussi présente sur la Cyboard) : *Réglages de la machine > Périphériques >
Net4CPC*, avec en dessous la carte réseau du PC qui lui sert de réseau. Pas de ROM : la carte est un WIZnet W5100S
en mode bus parallèle indirect, que pilotent SymbOS (démon `netd-n4c`) et les utilitaires KCNet sous CP/M (NCFG,
PING, NTIME, CPMNET...).
- **Les ports** : &FD20 MR (registre de mode), &FD21/&FD22 adresse dans la puce (haut, bas), &FD23 donnée ; avec
  MR.AI l'adresse avance à chaque accès et reboucle à la fin du tampon TX ou RX d'un socket.
- **La puce** : registres communs (VERR = &51, lien Ethernet actif), 4 sockets, 8 Ko de mémoire d'émission et 8 Ko
  de réception (2 Ko par socket au départ, RMSR/TMSR et Sn_RXBUF_SIZE/Sn_TXBUF_SIZE), interruptions (IR, Sn_IR,
  effacées en écrivant 1), reset par MR.RST et par le reset du CPC.
- **Le réseau** passe par celui du PC (comme la M4 et la USIfAC II), pas par un TAP : chaque socket TCP ou UDP du
  CPC est une socket du PC sur la carte choisie. TCP : connexion sortante (CONNECT), attente d'une connexion
  (LISTEN : le PC et le réseau local peuvent se connecter au port du CPC), fermeture par l'autre côté
  (CLOSE_WAIT), DISCON, CLOSE. UDP : avec l'en-tête de 8 octets du W5100S en réception, diffusion (broadcast).
- **Ce que le W5100S fait sur le fil** est fait par l'émulateur : le DHCP (requêtes vers le port 67) reçoit une
  réponse de l'émulateur avec l'adresse, le masque, la passerelle et le DNS de la carte du PC (l'adresse du CPC est
  celle du PC : les connexions partent de là) ; le ping (socket IPRAW ICMP, commande PING sans socket) passe par le
  ping du PC ; l'ARP sans socket répond tout de suite. Un CPC configuré avec une adresse fixe (NCFG) marche aussi :
  les sockets partent toujours de la carte du PC.
- **Pas émulé** : MACRAW (trames Ethernet brutes, acceptées mais rien n'est envoyé), PPPoE, le réveil par le
  réseau (WOL).
- Essayé sans logiciel du CPC (pas de disque SymbOS ni de CP/M ici) : registres, DHCP, TCP dans les deux sens,
  UDP, ping, depuis les ports &FD20-&FD23 comme un pilote, et en BASIC (`OUT &FD20,3:OUT &FD21,0:OUT &FD22,&80:
  PRINT HEX$(INP(&FD23))` affiche 51).

**Cyboard** (github.com/salafek/cyboard-for-cpc : un clone du Symbiface II sans RAM ni ROM, avec un module Ethernet) :
*Réglages de la machine > Périphériques > Cyboard*, avec en dessous l'image de sa carte Compact Flash (*...* pour la
choisir, *Créer* pour en faire une de 128 ou 512 Mo, FAT32, dans le dossier `Cyboard` des réglages) et la carte
réseau du PC qui sert de réseau à son module. Ses périphériques sont sur les ports du Symbiface II :
- **la Compact Flash** (&FD06-&FD0F, en mode mémoire, IDE en LBA) : l'interface IDE de l'X-Mass, avec l'image
  choisie ; &FD06 rend le registre d'état (état alternatif). Le voyant d'accès de la barre d'état est celui de
  l'X-Mass ;
- **la souris PS/2** (&FD10) : la souris Symbiface II ; la souris du PC lui est donnée au démarrage de la machine
  (*Entrées > Souris comme souris Symbiface* se coche) quand aucun autre périphérique n'a la souris ;
- **l'horloge** (DS12887, &FD14 donnée, &FD15 registre) : celle du Symbiface II, toujours là avec la Cyboard ;
- **le module réseau** (W5100S, &FD20-&FD23) : celui de la Net4CPC (voir plus haut).

La Cyboard ne va ni avec l'X-Mass ni avec la Net4CPC (mêmes ports) : cocher l'une décoche les autres, et une machine
qui aurait les deux démarre avec la Cyboard seule (message). Sans image de Compact Flash, la carte fonctionne sans
carte (message au démarrage). Essayé depuis les ports (horloge à l'heure du PC, IDENTIFY de la Compact Flash, VERR =
&51 du W5100S) ; pas de SymbOS ici.

**Symbiface II** (carte de Dr.Zed, 2006) : *Réglages de la machine > Périphériques > Symbiface II*. Comme pour les
cartes M4, USIfAC II et Albireo, son stockage est **un dossier du PC** (*Dossier du disque*, par défaut
`Symbiface II disk` dans le dossier des réglages, créé au besoin) :
- **le disque dur IDE** (&FD06-&FD0F, l'interface IDE de l'X-Mass, LBA et CHS ; &FD06 rend l'état alternatif) : au
  démarrage de la machine, l'émulateur fait du dossier un disque FAT32 de 128 Mo, 512 Mo, 2 Go ou 8 Go (table de
  partitions et secteur de démarrage comme un disque formaté sur PC, noms longs, sous-dossiers, dates). Les secteurs
  des fichiers sont lus dans les fichiers eux-mêmes ; ce que le CPC écrit est gardé en mémoire puis, une seconde
  après la dernière écriture (et à l'arrêt de la machine), **réécrit dans le dossier** : fichiers et dossiers
  nouveaux, modifiés, renommés et effacés. Les changements faits sur le PC pendant que le CPC tourne sont vus au
  prochain démarrage de la machine (le système du CPC garde sa propre copie des tables du disque). Un formatage par
  le CPC avec d'autres valeurs arrête la réécriture (message) plutôt que de vider le dossier ; un fichier qui ne tient
  plus sur le disque, ou de 4 Go ou plus, est laissé de côté (message) ;
- **les 512 Ko de RAM** (&7Fxx, C0 à FF) : l'extension standard (dk'tronics), toujours là avec la carte ;
- **les 32 ROM réinscriptibles** (512 Ko de RAM statique gardée par une pile, ici le *Fichier des ROM*, par défaut
  `Symbiface II ROMs.bin` dans le dossier `Symbiface II` des réglages) : &DFxx (décodé en entier, seuls les 5 bits
  bas du numéro comptent : les 32 ROM reviennent tous les 32 numéros, à la place des ROM du CPC de mêmes numéros) ;
  `INP(&FD11)` les montre, `OUT &FD11` les cache ; `INP(&FD17)` montre la ROM choisie par &DFxx en &4000-&7FFF pour
  la lire et l'écrire (quels que soient les interrupteurs), `OUT &FD17` termine. Les ROM changées par le CPC
  (ROManager...) sont réécrites dans leur fichier. Dans les réglages, la liste montre ce que contient chaque ROM
  (*Charger une ROM...* y met une ROM du PC, en-tête AMSDOS de 128 octets enlevé ; *Vider* l'efface) ; les cases 0 à
  31 sont les interrupteurs (ROM 0-7) et le cavalier J2 (ROM 8-31) : les ROM vues par le CPC (par défaut celles qui
  contiennent une ROM). *Laisser la ROM 7 au CPC* garde AMSDOS même si la 7 de la carte est vue (sur une vraie
  carte, remplacer la 7 marche plus ou moins bien selon les CPC) ;
- **la souris PS/2** (&FD10) et **l'horloge** (DS12887, &FD14-&FD15) : comme pour la Cyboard (la souris du PC lui est
  donnée au démarrage quand aucun autre périphérique ne l'a).

Le Symbiface II ne va ni avec l'X-Mass, ni avec la Cyboard (mêmes ports IDE), ni avec l'X-Mem (même RAM, mêmes
numéros de ROM) : cocher l'un décoche les autres. Logiciels côté CPC : SymbOS, UniDOS, HDCPM, ROManager. Essayé
depuis le BASIC : lecture du MBR et d'un fichier du dossier, écriture d'un secteur revenue dans le fichier du PC,
écriture d'une ROM par &FD17 puis enregistrement, &FD11, horloge, RAM C4 ; création, renommage et effacement de
fichiers et de dossiers vérifiés avec un disque modifié par mtools ; pas de SymbOS ici. Attention : choisir depuis
le BASIC une ROM de la carte qui est vue (`OUT &DF00,n`) remplace le BASIC lui-même et plante, comme sur une vraie
machine — les gestionnaires de ROM le font depuis la RAM.

**RSF3 / Symbiface 3** (cartes de TMTlogic, 2018 et 2023) : *Réglages de la machine > Périphériques > RSF3*. Le
microcontrôleur ARM de la carte est remplacé par l'émulateur, d'après le manuel de la carte : le CPC écrit un numéro
de fonction sur &FD41 (0 à 7 : vide le tampon de &FD42+n), ses paramètres sur &FD42-&FD49, lit l'état sur &FD41
(0 fait, 2 erreur : F72,4 et F72,5 donnent le numéro et le texte) et la réponse sur &FD42 (&FD43 pour les secteurs,
&FD49 pour le Wi-Fi) ; &FD4F renvoie l'octet écrit, &FD4E est l'état du Wi-Fi. Deux dossiers du PC servent de
stockage (créés au besoin, par défaut `RSF3 USB` et `RSF3 SD` dans le dossier des réglages) :
- **la clé USB** : fichier par fichier (fonctions 47 à 49 : chemins de lecture et d'écriture, dossiers, chargement,
  sauvegarde, catalogue, effacement) et secteur par secteur (51 lecture, 53 écriture, 52 protection, 55 présence et
  taille), comme le disque du Symbiface II : un disque FAT32 fait du dossier, réécrit dans le dossier une seconde après
  la dernière écriture. Ce que le CPC écrit fichier par fichier n'est vu secteur par secteur qu'au démarrage suivant ;
- **la carte SD** : fichier par fichier (appareil 0) et la **table des ROM** `CPC/ROMTABLE/BANKnnn/ROMnnn.BIN`
  (`ROMnnn.TXT` leur nom, `BANKNAME.TXT`, la banque de démarrage dans `STARTBANK.TXT`) : au démarrage, les ROM de la
  banque sont chargées et vues par le CPC sur &DFxx (0 à 126) ; celles que le CPC change (F62, F63, F64, F66, la
  fenêtre &FD17) y sont réécrites. Une ROM activée ou désactivée (F62,3, `|ROMSET`) l'est au prochain reset ;
- **2 Mo de RAM** : l'extension étendue (port &78xx-&7Fxx, les premiers 512 Ko comme une extension standard, les blocs
  4 à 7 revenant sur 0 à 3), à la place des autres options de RAM ; case pour la couper ;
- **souris USB** (F20 : déplacements, boutons, molette ; F79) : la souris du PC, donnée à la carte au démarrage comme
  pour la Cyboard ; **horloge** (F100 à F111, en BCD par F103/F104, registres F105) : l'heure du PC, réglable ;
- **Wi-Fi** (fonction 90 : nom → adresse, canal libre, connexion TCP, envoi, octets reçus lus sur &FD45-&FD48,
  fermeture, configuration IP) : de vraies connexions par le réseau du PC si la case est cochée, sinon la carte est
  hors ligne ; sous la case, la carte réseau du PC qui sert de réseau (celle du système par défaut), comme pour la
  M4, la Net4CPC et la Cyboard ;
- **compatibilité Symbiface II** (F72,23) : souris &FD10, horloge &FD14-&FD15, ROM &FD11/&FD17 (sur les 128 ROM).

Système : F70, F71 (« System: Tmtlogic Symbiface RSF3... », que les logiciels testent), F72 (reset du CPC par F72,0,
date du firmware, mémoire totale de 4 Mo par F72,14/15...), F125 (mesures). Sans l'audio (VS1053, SE-ONE), l'écran
TFT, l'OLED, la télécommande, le FTP, TMTNET ni le mode M4 : ces fonctions répondent comme une carte qui
ne les a pas (ou hors ligne). La RSF3 ne va ni avec le Symbiface II (mêmes ports) ni avec l'X-Mem (mêmes numéros de
ROM). Essayé avec la ROM SF3-RSX de SOS dans la table des ROM (`|VER`, `|ROMS`, `|ROMSET`, `|MEASURE`, `|GERR`) et
depuis le BASIC : écho, horloge, lecture du MBR de la clé, lecture d'un fichier de la clé, écriture dans une ROM
réécrite dans la table, RAM de 2 Mo, connexion TCP à un serveur du PC et sa réponse. Son mode HD20 : sans HD20 coché
dans *Stockage*, l'image `HD20\HD20_01.IMG` de sa clé USB (s'il y en a une) est le disque d'un Dobbertin HD20 (voir
*Stockage*).

Mémoire (*Outils > Mémoire*, fenêtre à part, redimensionnable) : des lignes d'octets et leur texte, lues 3 fois par
seconde, autant de lignes que la hauteur de la fenêtre en contient, avec une barre de défilement verticale sur les
64 Ko et une horizontale quand les lignes sont plus larges que la fenêtre. *Octets par ligne* (16 par défaut, de 1
à 64) et *Groupe* (8 par défaut : deux espaces entre les groupes ; 0 : pas de groupes) sont gardés dans les réglages.
La liste « Mémoire : » choisit ce qui est montré : la mémoire vue par le Z80 (« 0 - 64 »), un bloc de 64 Ko de la
RAM elle-même (6128, extensions, même pendant que le CPC tourne), la ROM basse ou une ROM haute présente (modifiable
après une confirmation, voir *Modifier une ROM* ; *Enregistrer la ROM...* l'écrit dans un fichier). *Désassembler*
ouvre le débogueur Z80 sur la même mémoire (vue par le Z80, bloc de RAM ou ROM), depuis l'octet encadré ou la première
ligne affichée (la machine est mise en pause pour les autres blocs que la mémoire vue par le Z80). *Aller* (une adresse, ou un nom : label du débogueur, entrée du firmware, `SCREEN`), *Écrire* un octet à
une adresse, double-clic sur un octet : saisie en hexadécimal, dans le texte : saisie de caractères (Tab : changer,
Entrée/Échap : terminer), molette et flèches pour défiler. Sous les octets : ce que contient l'adresse pointée par
la souris (label, entrée du firmware, variable du système, place de l'écran). Elle s'ouvre aussi par un clic droit
sur un registre du débogueur Z80 et par « Voir en mémoire » des autres fenêtres (Action Replay, explorateur
graphique).

Sélection d'octets : clic (l'octet devient le curseur, encadré), glisser (la vue défile quand le pointeur passe
au-dessus ou au-dessous des lignes), Maj+clic et Maj+flèches pour l'étendre, Échap pour l'enlever ; la barre d'état
indique la plage et le nombre d'octets. *Copier* (clic droit ou Ctrl+C) met les octets sélectionnés dans le
presse-papiers en hexadécimal séparés par un espace (`C3 00 BB`). *Coller* (clic droit ou Ctrl+V) lit des valeurs
hexadécimales séparées ou non (`C3 00 BB`, `C300BB`, `&C3,&00`, `0xC3`, sur plusieurs lignes) et les écrit à la place
de la sélection (une sélection de plusieurs octets : ce qui la dépasse n'est pas collé) ou à partir du curseur
(l'octet en cours de saisie, sinon l'octet cliqué) ; une ROM demande la confirmation habituelle, et les octets collés
restent sélectionnés. *Copier le texte* / *Coller le texte* (clic droit, Ctrl+Maj+C / Ctrl+Maj+V) font de
même avec des caractères ASCII : copiés comme la colonne texte les montre (sans le bit 7, un point pour un octet non
imprimable), collés tels quels (codes Latin-1, retours à la ligne ignorés ; un caractère qui n'existe pas sur le CPC,
comme €, est signalé et rien n'est collé).

*Importer un binaire...* écrit les octets d'un fichier dans une mémoire choisie (vue par le Z80, bloc de RAM,
extension, ROM ou page de la cartouche), à partir d'une adresse choisie. Un en-tête AMSDOS est détecté : son nom,
son type, ses adresses de chargement et d'exécution sont affichés, l'adresse de chargement est proposée comme adresse
de début, et l'en-tête (128 octets) n'est écrit en mémoire que si on le demande ; seuls les octets annoncés par
l'en-tête sont importés (pas le remplissage du dernier enregistrement). Une ROM demande la confirmation habituelle et
les octets doivent tenir dans ses 16 Ko. *Exporter un binaire...* écrit dans un fichier les octets d'une mémoire, de
l'adresse de début à l'adresse de fin, avec ou sans en-tête AMSDOS (fichier binaire, adresse de chargement = début,
adresse d'exécution au choix, nom 8.3 tiré du nom du fichier).

*Rechercher* : un texte, ou des octets en hexadécimal (`C3 00 BB`, `??` pour n'importe quel octet), dans la mémoire
affichée et, avec *Inclure les ROM*, dans la ROM basse et les ROM supérieures présentes (la vue passe dans la ROM
où c'est trouvé). *Expression régulière* : la syntaxe .NET, en texte (`Ready|Bye`, `[A-Z]{4,}`) comme en hexadécimal
autour des octets (`3E (01|02) C9`, `CD .. BB`). *Respecter la casse* (texte), *Ignorer le bit 7* (les textes des
ROM finissent par leur dernier caractère + &80). *Suivant* / *Précédent* (Entrée / Maj+Entrée) repartent des
derniers octets trouvés et font le tour de la mémoire ; les octets trouvés sont colorés en vert.

Débogueur Z80 (*Outils > Débogueur Z80*) : désassemblage (désassembleur de l'original) qui suit PC,
registres et indicateurs (modifiables), pile, points d'arrêt en exécution, lecture ou écriture (liés à la ROM présente à l'adresse), pas à pas (F7),
pas par-dessus les CALL/RST/DJNZ/LDIR (F8), exécution jusqu'au curseur (F4), point d'arrêt sur la ligne (F9,
ou clic droit), continuer/pause (F5), attendre le prochain VBL (F6 : exécution jusqu'au
début de la synchro verticale du CRTC, l'écran montre l'image dessinée jusque-là). Les points d'arrêt sont
conservés lors d'un changement de machine. Dans le désassemblage, les flèches haut/bas font défiler au-delà de la
page, Page précédente/suivante affichent la page d'avant/d'après.
Liste « Mémoire : » en haut à droite : les blocs de 64 Ko de la RAM (« 0 - 64 » sur un 464, « 0 - 64 » et
« 64 - 128 » sur un 6128, plus avec une extension de RAM). « 0 - 64 » est la mémoire vue par le Z80 ; les autres
blocs montrent la RAM elle-même (désassemblage et assembleur), au choix seulement en
pause : la liste revient à « 0 - 64 » dès que le Z80 tourne (continuer, pas à pas...), puisqu'il ne peut pas
exécuter de code dans les autres blocs. Pas de PC ni de points d'arrêt dans les autres blocs.
La même liste propose aussi les ROMs, pour les déboguer : « ROM basse » et chaque ROM haute présente, nommée d'après
son en-tête (« ROM 0 : BASIC », « ROM 7 : CPM ROM »...), et sur CPC+ les pages de la cartouche (la page 0 à &0000,
les autres à &C000 ; un octet écrit dans la fenêtre *Mémoire* y change la cartouche). L'assembleur écrit dans la ROM
affichée (voir *Modifier une ROM*) ; un point d'arrêt posé dans
une ROM lui est attaché : il n'arrête le Z80 que si cette ROM est connectée à ce moment-là (un point d'arrêt en &0038
de la ROM basse ne s'arrête pas quand la RAM est visible à cette adresse).
- *Outils > Nouveau débogueur Z80* ouvre une nouvelle fenêtre du débogueur à chaque clic (« vue 1 », « vue 2 »…), ou
  le débogueur lui-même s'il n'est pas ouvert. Une vue a le désassemblage, l'assembleur, les registres, la pile, les
  labels, les observations, la pile d'appels et la couverture, sans les commandes du Z80 (continuer, pas à pas,
  points d'arrêt, retour en arrière, faisceau) : celles du débogueur, qui reste le seul à répondre aux points
  d'arrêt. Sa liste « Mémoire » est la sienne et peut être changée même quand le CPC tourne : deux vues peuvent
  montrer deux blocs de RAM, deux ROMs ou deux pages de cartouche en même temps (l'assembleur y écrit même quand le
  CPC tourne).
- Clic droit sur une ligne du désassemblage : pose ou enlève un point d'arrêt (comme F9).
- La pile est à droite des registres : 10 mots à partir de SP (le nom d'un label quand un mot en est un), avec une
  barre de défilement (et la molette) pour aller plus loin vers &FFFF.
- Sous les registres, deux onglets : *Points d'arrêt* et *Labels*. Dans la liste des points d'arrêt, Maj / Ctrl +
  clic en choisit plusieurs, Suppr (ou *Supprimer*) les supprime. L'onglet *Labels* liste les labels écrits dans le
  désassemblage, par adresse, avec la première ligne de leur commentaire (et leur bloc de RAM ou leur ROM quand ce
  n'est pas la mémoire vue par le Z80) : double-clic ou Entrée, le désassemblage va au label ; Suppr efface le
  label (son commentaire reste).
- Onglet *Espions* (après *Labels*) : une ligne par adresse espionnée, en trois colonnes : son nom (label,
  firmware, `SCREEN`) et son adresse, ses 2 octets et le mot qu'ils forment, ses 16 octets en texte (`.` pour un
  octet non affichable), lus dans la mémoire vue par le Z80 et relus à chaque rafraîchissement (pause, pas à pas,
  point d'arrêt). La dernière ligne est toujours vide : un clic, une adresse ou un nom, Entrée, et l'espion est
  ajouté (Échap efface la saisie). Suppr retire les espions choisis (Maj / Ctrl + clic : plusieurs). Les espions
  sont gardés dans les réglages.
- Points d'arrêt sur les ports : *Port (OUT)* s'arrête après une écriture vers le port, *Port (IN)* après une
  lecture. `&7F` vise tous les ports `&7Fxx` (comme le CPC les décode : Gate Array), `&7F00` ce port seul ; la barre
  d'état dit le port, l'octet écrit et l'adresse de l'instruction (`Port &7F00 écrit (OUT &8D) par l'instruction en
  &0879`), le PC est sur l'instruction suivante.
- Condition et passage (ligne sous le type et l'adresse) : un point d'arrêt ne s'arrête que si sa condition est
  vraie, et seulement à partir du passage donné ; la liste montre ses passages (`— 10 passage(s)`), *Modifier* donne
  la condition et le passage aux points d'arrêt choisis. Conditions : nombres (`&41`, `#41`, `65`, `%0101`),
  registres (`A`... `HL`, `IX`, `SP`, `PC`, `IXH`, `AF'`...), `PORT` et `VAL` (le port et l'octet écrit d'un OUT,
  l'octet de l'adresse pour la mémoire), `PEEK(x)` et `DEEK(x)`, les labels et les noms du firmware, les opérateurs
  `= <> < <= > >=`, `AND OR NOT`, `& | ^ + -` (un espace après un `&` opérateur : `A & &0F`). Exemples : `A = &41`,
  `HL >= &C000 AND B <> 0`, `VAL & &C0 = &40` (un OUT vers le Gate Array qui choisit une couleur).
- Traces (case *Trace (sans arrêt)* sous la condition) : le point d'arrêt ne s'arrête plus, il écrit une ligne dans
  l'onglet *Traces* (après *Espions*) à chaque passage où sa condition est vraie (et à partir du passage donné), et
  la machine continue. Chaque ligne donne les cycles depuis le reset, l'adresse de l'instruction et le message, où
  les valeurs entre accolades sont calculées à chaque passage : un registre (`{A}`, `{HL}`, `{IX}`, `{SP}`...),
  l'octet à une adresse ou à un label (`{[&C000]}`, `{[vies]}`, `{[KM_READ_CHAR]}`), le mot qui y est
  (`{[[&BE00]]}`, `{[[HL]]}` : le mot pointé par HL), ou toute expression des conditions (`{PEEK(IX+2)}`, `{VAL}`,
  `{PORT}`, `{HL+2}`). En hexadécimal par défaut (2 chiffres pour un octet, 4 pour un registre 16 bits ou un mot) ;
  `{[vies]:d}` en décimal, `{A:c}` en caractère, `{{` et `}}` pour des accolades. Message vide : tous les registres.
  Exemple : `A={A} HL={HL} vies={[vies]:d}`. L'onglet garde les 20 000 dernières lignes ; *Effacer*, *Copier* (les
  lignes choisies, ou toutes), *Suivre les dernières lignes*. Avec *Affichage en direct*, les traces arrivent pendant
  que le CPC tourne. La case et le message s'appliquent tout de suite aux points d'arrêt choisis dans la liste (le
  message à Entrée ou en quittant la zone), sans *Modifier* ; sans point d'arrêt choisi, ils vont au prochain point
  d'arrêt ajouté (*Ajouter*, F9, clic droit dans le désassemblage). *Ajouter* sur un point d'arrêt qui existe déjà au
  même endroit le remplace (nouvelle condition, passage, trace) au lieu d'en créer un second.
- Bouton *Historique d'exécution* (à droite de la pile) : tant que le débogueur est ouvert, les 16 384 dernières
  instructions exécutées par le Z80 sont gardées ; le bouton les montre dans une fenêtre, de la plus ancienne à la
  dernière avant l'arrêt (« comment est-on arrivé là ? »). Une ligne par instruction : sa place avant l'arrêt (-1 : la
  dernière), les cycles depuis le reset, l'adresse, les octets et l'instruction (désassemblée depuis ses octets tels
  qu'ils étaient quand elle a été exécutée : un code qui se modifie ou une ROM déconnectée depuis restent justes), les
  registres AF BC DE HL IX IY SP avant elle, et les noms (label de l'adresse, `→ KM_READ_KEY` pour l'appel d'une
  entrée du firmware). Une ligne marque chaque interruption prise (`── interruption : saut en &0038 ──`), la dernière
  ligne donne la prochaine instruction (le PC). Le texte est en lecture seule, on peut le sélectionner et le copier
  (Ctrl+C, ou *Copier tout*) ; *Actualiser* le relit après un pas à pas ou un nouvel arrêt.
- Onglet *Pile d'appels* (après *Traces*) : la chaîne des appels en cours, retrouvée dans la pile du Z80 (les 128
  mots à partir de SP ; arrêt à &C000 quand la pile est en dessous, l'écran est au-delà). Un mot qui suit un
  `CALL nn` / `CALL cc,nn`, ou un RST du firmware suivi de son adresse (`RST #08` LOW JUMP, `#10` SIDE CALL, `#18`
  FAR CALL, `#28` FIRM JUMP), est pris pour une adresse de retour ; les autres (PUSH, données) sont ignorés. En haut
  la routine en cours (le PC, « dans afficheScore »), puis une ligne par appel : l'adresse et l'instruction de
  l'appel, la routine appelée (`→ TXT_OUTPUT`, avec les labels et les noms du firmware), la routine qui appelle, la
  place de l'adresse de retour dans la pile (`&BFF6 (SP+0)`). Double-clic ou Entrée : le désassemblage va à la ligne
  de l'appel (au PC pour la première). Les appels sont probables : un mot de données peut ressembler à une adresse
  de retour, et une interruption ne laisse pas de CALL devant la sienne.
- Couverture de code : tant que le débogueur est ouvert, chaque instruction exécutée est marquée, avec le nombre de
  fois où elle a tourné et ses cycles, par page de la mémoire (banc de RAM, ROM : la même adresse peut être de la RAM
  ou une ROM). Le désassemblage montre la chaleur de chaque ligne exécutée juste avant l'adresse : `░` exécutée, `▒`
  au moins 0,01 % du temps, `▓` au moins 0,1 %, `█` au moins 1 % (ces trois seuils se règlent dans *Fichier >
  Préférences*, rubrique *Couverture de code du débogueur Z80* ; ils sont remis dans l'ordre croissant). Avec l'option *Couverture de code : les octets
  exécutés sont du code* des *Paramètres de l'assistant* (cochée par défaut), une instruction exécutée n'est jamais
  prise pour des données (ni `db`, ni texte, ni `ds`), et le désassemblage se recale sur elle : les octets d'avant
  qui la chevaucheraient deviennent des `db`. Le reste est désassemblé comme avant : la reconnaissance des données
  par l'assistant ne devine plus que là où le code n'a pas tourné.
- Onglet *Couverture* (après *Pile d'appels*) : la carte de chaleur des routines de la mémoire affichée, de celle qui
  prend le plus de temps à celle qui en prend le moins (part du temps, cycles, instructions exécutées et nombre
  d'exécutions). Une routine commence à une adresse appelée par un CALL ou un RST, ou nommée (labels, firmware) ; ses
  cycles sont ceux de ses instructions, sans les routines qu'elle appelle. Double-clic ou Entrée : le désassemblage
  va à la routine. *Réinitialiser* oublie la couverture et les temps (pour mesurer une seule partie d'un programme),
  *Chaleur dans le désassemblage* montre ou cache la colonne de chaleur.
- Double-clic sur un point d'arrêt de la liste des points d'arrêt : le désassemblage va à son adresse (avec
  quelques lignes au-dessus), dans la ROM concernée si elle n'est pas connectée ; pour un point d'arrêt en lecture
  ou en écriture, la mémoire va aussi à l'adresse. Seule la vue change : ni le PC ni les registres ne bougent, et
  *Suivre le PC* se décoche.
- Recocher *Suivre le PC* ramène tout de suite le désassemblage à l'endroit où le Z80 est arrêté.
- Clic droit sur un registre : la fenêtre *Mémoire* (ouverte s'il le faut) montre la mémoire à l'adresse qu'il
  contient (I : I × 256). Un double-clic sur un point d'arrêt en lecture ou en écriture y montre aussi son adresse,
  quand elle est ouverte.
- Annotations : Entrée sur une ligne du désassemblage ouvre une zone de saisie sur la ligne. « nom: » en première
  ligne en fait le label de l'adresse (« sousFonction1: »), « nom = &8000 » nomme une autre adresse (une variable :
  les vies du joueur...), le reste est un commentaire, affiché au-dessus de l'instruction (Maj+Entrée : nouvelle
  ligne, Entrée : valider, Échap : annuler, zone vidée : annotation effacée). Partout où l'adresse d'un label est
  utilisée (CALL, JP, JR, LD...), son nom remplace l'adresse, qui est rappelée entre parenthèses à la fin de
  l'instruction (`call sousFonction1 (#4000)`), avec la première ligne de son commentaire. Les zones d'adresse
  (*Aller*, mémoire, points d'arrêt) acceptent aussi un nom : label, entrée du firmware (`TXT_OUTPUT`), `SCREEN`.
  Les annotations sont gardées pour la session (fermer et rouvrir le débogueur les retrouve) et enregistrées à
  chaque changement dans le dossier `Debugger` à côté du programme (dans le dossier des réglages s'il ne peut pas
  y écrire), un fichier par jeu : nommé d'après la disquette du lecteur A, sinon la date. La barre *Annotations*
  donne le nom du fichier en cours, la liste des fichiers enregistrés, *Charger* et *Nouvelles* (annotations vides,
  la suivante crée un nouveau fichier). Chaque annotation garde les 4 octets de son adresse : quand le débogueur
  retrouve en mémoire ceux d'un fichier enregistré (au moins 2 annotations, 85 % identiques), il reprend ce fichier
  tout seul (débogueur ouvert sans annotations, ou annotations en cours qui ne correspondent plus à la mémoire).
- Données : une ligne `db 16` dans la zone d'une annotation montre les 16 octets à partir de son adresse comme des
  octets (`db #3E,#01...`, 8 par ligne), `dw 4` comme 4 mots (`dw #1234...`, 4 par ligne, avec le nom d'un label quand
  un mot en est un : tables d'adresses), `text 12` comme du texte (`db "Hello",#0D,#0A`) ; la longueur en décimal,
  ou en hexadécimal avec `&`, `#`, `$` ou `0x` (`db` seul : 8 octets, `dw` seul : un mot). `code` : des instructions
  à cette adresse (l'assistant n'y cherche pas de données). Avec l'assistant (option *Reconnaissance des chaînes de
  caractères et des tableaux d'octets*), il trouve aussi tout seul les textes (au moins 6 caractères, surtout des lettres, terminés par un 0 ou par leur dernier
  caractère + &80 comme dans les ROM du CPC, 12 caractères sans fin), montrés en `db "Ready",#00` ou
  `db "Loadin","g"+#80`, et les octets répétés (8 fois au moins, `ds 23,#C7`), jamais sur la ligne du PC.
- Références croisées (« Rechercher toutes les références ») : **X** sur une ligne du désassemblage cherche les
  instructions qui utilisent son adresse, **Maj+X** celles qui utilisent l'adresse de son opérande (cible d'un CALL,
  variable lue ou écrite), **X** ou le clic droit dans l'onglet *Labels* celles d'un label. La recherche parcourt les
  64 Ko du bloc affiché, comme le débogueur les désassemble (données `db` / `dw` / `text`, textes et octets répétés
  sautés), et garde les CALL, RST, JP, JR, DJNZ, les lectures et écritures `LD (nn)`, les adresses chargées
  (`LD HL,nn`...) et les `dw`. Chaque recherche ouvre un onglet à côté de *Points d'arrêt* et *Labels* (la même
  adresse réutilise son onglet ; croix rouge : fermé ; *Actualiser* : refait la recherche) : adresse, instruction,
  type (appel, saut, lecture, écriture, adresse, donnée) et label de la routine qui la contient ; double-clic ou
  Entrée : le désassemblage y va. Les adresses calculées par le programme (`JP (HL)`, tables) ne sont pas trouvées.
- *Exporter .asm...* (sous le désassemblage) : écrit une partie du désassemblage dans un fichier source `.asm`
  à réassembler (RASM, WinAPE). On choisit l'adresse de début, l'adresse de fin (comprise) et le point d'entrée
  (proposés : la ligne choisie, 256 octets), en hexadécimal ou par un nom, et l'assistant ou non.
  Le fichier reprend les lignes comme le débogueur les montre (bloc de mémoire affiché, données `db` / `dw` / `ds`,
  `rst #08` suivi de son `dw`, octet inconnu en `db`), avec les labels de l'utilisateur, un label `l_XXXX` pour
  chaque CALL / JP / JR / DJNZ vers une instruction de la zone qui n'en a pas, les noms utilisés dans les
  instructions, ceux qui sont hors de la zone (firmware, labels extérieurs, `SCREEN`) donnés par `equ`, les
  commentaires de l'utilisateur au-dessus de leur ligne et ceux de l'assistant en fin de ligne, puis `org` et `run`
  avec le point d'entrée (son label quand il en a un).
- *Importer .asm...* (à côté) : assemble un fichier source et l'écrit dans la mémoire choisie dans la liste
  « Mémoire » (en pause, ou CPC en marche si « Suivre PC » est décoché ; là où une ROM est connectée dans la mémoire
  vue par le Z80, dans cette ROM, avec la confirmation par ROM). Deux passes : un label peut servir avant d'être
  défini. Reconnus : `org` (plusieurs blocs), `label:` (ou un nom seul en début de ligne), `nom equ valeur` (ou
  `nom = valeur`), `db` / `defb` / `dm` (octets et "textes"), `dw` / `defw`, `ds` / `defs` nombre[,valeur], `run`,
  `end`, les instructions de l'assembleur en ligne ; expressions avec nombres (`&12`, `#12`, `$12`, `0x12`, `12h`,
  `%101`, `'A'`), noms, `$`, `+ - * / %`, `& | ^ << >> ~` et parenthèses. Les labels du fichier deviennent ceux du
  débogueur, les lignes de commentaire juste au-dessus d'une instruction son commentaire. Une erreur (nom inconnu,
  instruction non reconnue...) : rien n'est écrit, la liste des erreurs (ligne, texte, message) s'affiche. Le
  désassemblage va au point d'entrée (`run`), et en pause l'émulateur propose d'y mettre le PC. Un fichier exporté
  se réimporte tel quel. Pas encore : `include`, `incbin`, macros, `if`, `repeat`.
- Plusieurs lignes : Maj+clic, Ctrl+clic (Ctrl+A : toutes) ; Ctrl+C les copie telles qu'affichées (labels et
  commentaires compris). Les lignes choisies et la ligne courante sont gardées par leur adresse : faire défiler
  (molette, barre de défilement) ne les déplace pas ; un Maj+clic choisit depuis la première ligne choisie, même
  sortie de la vue, et Ctrl+C copie aussi les lignes choisies hors de la vue.
- *Affichage en direct* (à côté de *Point d'arrêt (F9)*, coché par défaut, gardé dans les réglages) : pendant
  l'exécution, la fenêtre (PC, registres, pile, désassemblage) est remise à jour à chaque image du CPC, comme dans
  Caprice Forever, au lieu de 3 fois par seconde ; la vitesse de l'émulation ne change pas.
- Temps entre deux arrêts : sous le désassemblage, à droite, « Depuis l'arrêt précédent : 3 120 cycles (780 µs) ».
  À chaque arrêt (point d'arrêt, pause, pas à pas, pas par-dessus, jusqu'à la ligne), les cycles du Z80 depuis
  l'arrêt d'avant : entre deux points d'arrêt, le temps d'un CALL passé par *Pas par-dessus*, d'une instruction faite
  par *Pas à pas*. Les cycles sont les T-states du CPC, attentes du Gate Array comprises (un NOP fait 4 cycles), les
  µs sont donc des NOP. Rien après un reset ou un retour arrière.
- *Position balayage vidéo* (à côté d'*Affichage en direct*, gardé dans les réglages) : machine en pause, une
  ligne en hauteur et une ligne en largeur traversent toute l'image du CPC et se croisent là où en est le balayage
  vidéo (le point que le moteur dessine ensuite ; l'image montre ce qui est dessiné jusque-là). Elles clignotent en
  blanc et noir toutes les 500 ms ; la ligne et le pixel sont écrits à côté de la case (« hors de l'image » dans
  les bords et la synchro non affichés : seule la ligne en hauteur est alors visible). Une pause (F5) s'arrête à la
  fin d'une image : le balayage est alors une trentaine de lignes au-dessus de l'image (environ 900 instructions
  avant la première ligne affichée). Le pixel vient de la position horizontale du moniteur du CRTC (16 pixels par
  caractère), connue aussi sur les lignes non dessinées. Rien pendant l'exécution.
- Boutons *<<* (Ctrl+F7) et *>>* (Ctrl+F8) (à droite de *Position balayage vidéo*), machine en pause : un état du retour arrière en
  arrière ou en avant, soit une image (1/50 s). Arrêté au milieu d'une image (point d'arrêt, pas à pas), *<<*
  revient d'abord au début de cette image. *>>* réavance jusqu'au dernier état gardé. La barre d'état du débogueur
  donne la position (images et secondes avant le dernier état gardé), celle de la fenêtre principale aussi ; F5
  relance la machine depuis là (ce qui venait après est oublié). L'image du CPC est redessinée sans déclencher les
  points d'arrêt ni les traces ; l'historique d'exécution est effacé. Désactivés pendant l'exécution, quand il n'y
  a pas d'état de ce côté, ou quand le retour arrière n'est pas possible (voir *Retour arrière*).
- Barres de défilement du désassemblage : la verticale parcourt les 64 Ko (flèches : une ligne, clic dans la
  barre : une page, curseur glissé : l'adresse sous lui), l'horizontale montre la fin des lignes longues.
- Assistant du désassemblage (des règles, pas une IA générative), activé par la case *Activer l'assistant*
  (à droite de *Suivre le PC*, gardée dans les réglages). Le bouton *Paramètres de l'assistant* (en haut à droite,
  sous *Mémoire :*) choisit ce qu'il fait, une case par option, toutes cochées par défaut et gardées dans les
  réglages : commentaires automatiques sur les appels au firmware (noms, descriptions, RST lus avec leur adresse),
  sur les références aux variables système (et l'écran, `SCREEN`), reconnaissance des chaînes de caractères et des
  tableaux d'octets (`db`, `ds`), commentaires automatiques sur le matériel et le code (ports, boucles, JP (HL),
  LDIR, HALT, IM 2, mémoire pointée au PC). Les labels, commentaires et données de l'utilisateur restent toujours
  affichés. Décochée, le désassemblage ne montre plus que ce que
  l'utilisateur a écrit : ses labels (et leurs noms dans les CALL, JP...), ses commentaires, et la première ligne
  du commentaire de la cible d'un saut ; les RST du firmware y sont lus comme une seule instruction :
  - le firmware : quand ses vecteurs sont en RAM, chaque entrée des blocs de sauts (&B900-&BDF7) et des restarts
    (&0000-&003F) a son nom (`TXT_OUTPUT:`) et une courte description ; un CALL ou un JP vers elle montre le nom
    et la description. Un RST &08, &10, &18 ou &28 des blocs de sauts est lu avec les 2 octets d'adresse qui le
    suivent (une seule ligne, `rst #08,#93FE ; LOW JUMP vers #13FE, ROM basse active...`) au lieu d'instructions
    sans sens ;
  - les variables du système (AMSDOS, BASIC, firmware, aux adresses du 464 ou du 664/6128) : un accès à leur
    adresse est commenté (`ld a,(#A701) ; AMSDOS : numéro d'utilisateur courant`) ;
  - l'écran : le premier octet de la mémoire vidéo (d'après les registres 12 et 13 du CRTC, &C000 par défaut) est
    le label `SCREEN` ; une adresse de l'écran est donnée par sa ligne, son octet et son trait dans le caractère ;
  - les noms et descriptions du firmware et les variables du système viennent de deux fichiers texte du dossier
    `symbols` à côté du programme : `firmware.txt` (`&BB5A | TXT_OUTPUT | français | English | 664+`, la dernière
    colonne pour une entrée absente du 464) et `system_variables.txt` (`&A701 | &A701 | 1 | français | English`,
    adresse 664/6128, adresse 464 ou `-`, taille). Les colonnes sont séparées par ` | `, les lignes qui commencent
    par `;` sont des commentaires. On peut y ajouter, modifier ou supprimer des lignes pour personnaliser
    l'assistant : ils sont relus à l'ouverture du débogueur, une ligne illisible est ignorée et signalée dans la
    barre d'état. Sans le dossier (Android, iOS, RetroArch), ceux intégrés au programme servent ;
  - les entrées-sorties : les registres sont suivis le long des lignes (`ld bc,#7F10` ... `out (c),c`), et le port
    d'un IN ou d'un OUT est expliqué avec l'octet envoyé : Gate Array (stylo, couleur et son nom, mode et ROM,
    configuration de la RAM), CRTC (registre choisi et son rôle), sélection de ROM, PPI (port C : PSG, ligne du
    clavier, moteur de la cassette), moteur des lecteurs, FDC, imprimante ;
  - sur la ligne du PC, les vraies valeurs des registres : adresse visée par (HL), (IX+d)..., JP (HL), et ce que
    fait un LDIR (nombre d'octets, source, destination) ;
  - un JR ou un DJNZ vers l'arrière est signalé comme une boucle ; HALT et IM 2 sont expliqués.
- Sous les registres : ceux qui pointent sur une adresse connue (label, `SCREEN`, variable du système, place de
  l'écran).
- Pas sortant (Maj+F8, bouton *Pas sortant*) : exécute jusqu'au retour de la procédure en cours. Le Z80 avance
  instruction par instruction et s'arrête juste après un retour effectué (RET, RET cc pris, RETI, RETN) avec la pile
  au niveau ou au-dessus de celle du moment où l'on a appuyé : les retours des sous-procédures et des interruptions
  sont ignorés, et ce que la procédure a empilé (PUSH) ne gêne pas. L'exécution se fait par paquets : la fenêtre
  reste utilisable, F5 l'interrompt, et un point d'arrêt rencontré en chemin l'arrête aussi.

Débogueur BASIC (*Outils > Débogueur BASIC*) : le BASIC Locomotive vu depuis la mémoire du CPC (BASIC 1.0 du 464 ou
1.1 des 664, 6128 et Plus, reconnu par la ROM 0). En haut : la ligne en cours d'exécution (aucune en mode direct),
la place restante (entre les tableaux et les chaînes, comme FRE(0)), la taille du programme, des variables et des
tableaux, HIMEM. *Rafraîchir* relit la mémoire ; *Rafraîchir en permanence* la relit 5 fois par seconde.
- Onglet *Variables* : nom (`%` entier, `$` chaîne, rien pour un réel), type, adresse et valeur ; une valeur
  entière de 32 à 255 est suivie de son caractère (`65  ('A')`) ; les `DEF FN` avec la ligne où elles sont définies.
- Onglet *Tableaux* : chaque tableau (`DIM` et taille) avec la valeur de chaque élément (2000 au plus par tableau).
- Onglet *Code BASIC* (l'onglet BASIC du Code explorer de l'original) : le programme en mémoire (de &0170) en texte,
  la ligne en cours marquée ►, *Suivre la ligne en cours* (le code défile jusqu'à elle quand elle est hors de
  vue), la langue des caractères (français : é è à ç ù à la
  place de { } @ \ |, espagnol : Ñ ñ), et *Charger* : met un fichier de la disquette A en mémoire comme LOAD
  (un programme protégé est déchiffré), sans le lancer.
Pointeurs lus (BASIC 1.1 / 1.0) : programme &AE64 / &AE81, variables &AE68 / &AE85, tableaux &AE6A / &AE87, place
libre &AE6C-&B071 / &AE89-&B08D, HIMEM &AE5E / &AE7B, ligne en cours &AE1D / &AE36.

Modifications (*Outils > Modifications*) : la liste de tout ce qui est modifié, relue deux fois par seconde. La liste
« Afficher » choisit *Mémoire* (la RAM modifiée par vous dans la fenêtre *Mémoire* ou le débogueur, les 64 premiers Ko
puis les extensions « RAM 64-128 Ko »…, et les ROMs modifiées) ou *Support* (les disquettes, comparées à la disquette
insérée ou enregistrée : lecteur, piste, face, secteur &C1… et sa position sur la piste ; la cartouche, comparée à son
fichier : banque). Une ligne : l'endroit, l'adresse (ou la position dans le secteur, dans la banque), l'octet d'avant
→ l'octet d'après ; des octets qui se suivent font une seule ligne avec la fourchette d'adresses (et le nombre
d'octets). Un secteur qui n'existait pas (piste reformatée, autre ID) apparaît en entier. Double-clic (ou Entrée) : la
fenêtre *Mémoire* à l'adresse (bloc de RAM ou ROM), *Disquette* au secteur (octets surlignés), l'explorateur de
cartouche à la banque. *Annuler la ligne* (ou Suppr) remet les octets de la ligne choisie à leur valeur d'avant : la RAM
et les ROMs à leur valeur avant votre modification, la disquette à celle insérée ou enregistrée, la cartouche à son
fichier (un secteur qui n'existait pas, piste reformatée, ne peut pas être annulé).

Disquette (*Outils > Disquette*) : le contenu des disquettes, secteur par secteur. Boutons Lecteur A: et Lecteur B:,
informations sur la disquette (fichier, DSK standard ou étendu, pistes et faces, format Data / Système / IBM ou non
standard avec le nombre et la taille des secteurs, pistes irrégulières, protection, modifiée ou non), liste des pistes
(avec la face et le nombre de secteurs), liste des secteurs de la piste dans leur ordre sur la piste (ID, position,
taille), ID C H R N, ST1 et ST2 du secteur (CRC, données effacées, secteurs faibles), puis ses octets en lignes de 16
avec leur texte. Comme dans la fenêtre Mémoire, un double-clic sur un octet ou sur son texte passe en saisie
(hexadécimal ou texte, Tab change de colonne, flèches, Page précédente/suivante, Entrée ou Échap termine) : la
disquette devient modifiée comme si le CPC l'avait écrite (à enregistrer avec le menu du lecteur), et la
modification est gardée dans une session SNR 2. La fenêtre est rafraîchie 4 fois par seconde : les écritures du CPC
s'y voient tout de suite.
Sélection et copie, comme dans un éditeur de texte : un clic sélectionne un octet, glisser une plage, Maj+clic va de
l'octet de départ jusqu'au clic, Ctrl+clic ajoute une autre plage (ou retire un octet déjà sélectionné), Maj+flèches
étend la sélection au clavier, Ctrl+A sélectionne tout le secteur, Échap l'annule. Ctrl+C ou un clic droit
(*Copier*) met la sélection dans le presse-papiers : les valeurs en hexadécimal (`5A 4F 52`) si la sélection a été
faite dans la colonne hexadécimale, le texte si elle a été faite dans la colonne texte ; une ligne par plage.
Coller : Ctrl+V ou clic droit (*Coller*). Le presse-papiers est lu en hexadécimal (`C3 00 BE`, `C300BE`, `&C3,&00`,
`0xC3`, sur une ou plusieurs lignes) si le curseur est dans la colonne hexadécimale, comme du texte dans la colonne
texte. Il est collé à l'octet en saisie, sinon au premier octet sélectionné ou au dernier octet cliqué. Une question
demande comment : *Insérer* ajoute les octets à cet endroit et décale ceux qui suivent (le secteur garde sa taille :
ses derniers octets sont perdus) ; *Remplacer* remplace autant d'octets que le presse-papiers en contient, à partir
de cet endroit, sans rien décaler. Les octets collés sont sélectionnés, et la disquette devient modifiée.
Supprimer : Suppr ou clic droit (*Supprimer*), après confirmation, retire les octets sélectionnés (une ou plusieurs
plages) ; ceux qui suivent sont décalés vers le début et, le secteur gardant sa taille, il est complété à la fin par
autant d'octets &00.
Boutons *Désassembler* et *Lire le BASIC* (à droite de l'ID du secteur) : le contenu du secteur s'ouvre dans une
nouvelle fenêtre, en texte non modifiable qu'on sélectionne et copie (Ctrl+C, Ctrl+A, clic droit, ou bouton
*Tout copier*), avec les couleurs du thème (Fichier > Préférences : adresses, octets, instructions, commentaires ;
en BASIC, numéros de ligne, mots du BASIC, chaînes et REM). Si le secteur commence par un en-tête AMSDOS (somme de
contrôle juste), l'en-tête n'est pas désassemblé et donne l'adresse de début, le type et l'adresse d'exécution ; si
c'est le premier secteur d'un fichier du catalogue, la case *Tout le fichier* (cochée) prend le fichier entier,
décochée ce secteur seulement. *Désassembler* : adresse de début modifiable, et la même case *Activer l'assistant*
(avec *Paramètres de l'assistant*) que dans le débogueur, les octets étant placés dans la mémoire du CPC (restarts
du firmware, variables système, écran, matériel). *Lire le BASIC* : les lignes du programme comme LIST les
afficherait ; un BASIC protégé (`SAVE "x",P`, chiffré sur la disquette) est déchiffré comme dans le Débogueur
BASIC ; un fichier qui n'est pas du BASIC ou des octets qui ne ressemblent pas à un programme sont signalés, et une
dernière ligne qui continue dans le secteur suivant est indiquée.
Case *Ordre physique* (décochée par défaut) : cochée, les secteurs sont listés dans leur ordre sur la piste ;
décochée, triés par ID. Des boutons `<` et `>` de part et d'autre des listes passent à la piste ou au secteur
d'avant ou d'après ; ceux des secteurs passent d'une piste à l'autre et sautent les pistes non formatées.
Bouton Rechercher (en haut à droite, ou Ctrl+F) : texte ou octets en hexadécimal (`C3 00 BE`, `C300BE`, `&C3,&00`,
`??` pour n'importe quel octet), en texte sans tenir compte des majuscules sauf si « Respecter la casse » est coché
(le bit 7 est ignoré, comme dans l'affichage : les noms du catalogue sont trouvés même avec leurs attributs).
Suivant / Précédent (Entrée, Maj+Entrée, F3, Maj+F3) parcourent toute la disquette dans l'ordre logique des données
(piste par piste, face 0 puis 1, secteurs par ID croissant), ce qui trouve aussi un texte à cheval sur deux secteurs
qui se suivent dans un fichier ; la recherche repart du début (ou de la fin) quand elle arrive au bout. Le résultat
est sélectionné et surligné dans les octets.

Fichiers (*Outils > Fichiers*) : les fichiers AMSDOS de la disquette du lecteur A ou B. À gauche : le lecteur, le
format (AMSDOS DATA, secteurs &C1-&C9, SYSTEM, &41-&49, ou ROMDOS D10 / ParaDOS, &11-&1A sur 2 faces ; reconnu
tout seul) et la piste du catalogue (0 en DATA et en ROMDOS D10, 2 en SYSTEM, ou une autre au choix : les pistes d'avant sont alors réservées), la liste des fichiers
(`utilisateur: NOM.EXT taille`, L = lecture seule, C = caché), la place libre et les entrées libres du catalogue,
l'en-tête AMSDOS du fichier choisi (type, chargement, longueur, exécution). À droite : la carte des secteurs, les
pistes en colonnes et les secteurs en lignes : gris libre, blanc occupé par un fichier, jaune le fichier choisi,
orange le catalogue, bleu les pistes réservées (en ROMDOS D10, une colonne par face, le numéro de la face sous
celui de la piste) ; un clic sur un secteur choisit son fichier et ouvre la fenêtre *Disquette* (si elle ne
l'est pas déjà) sur ce secteur : même lecteur, même piste, même face, même ID. Boutons :
- Importer : un fichier du PC, puis son nom AMSDOS (8 caractères + 3, majuscules au choix, utilisateur) ; un
  fichier qui a déjà un en-tête AMSDOS le garde (avec le nouveau nom), sinon un en-tête binaire peut être ajouté
  (adresses de chargement et d'exécution), sans lui le fichier est un fichier ASCII ;
- Exporter : les octets du fichier dans un fichier du PC, avec ou sans l'en-tête AMSDOS (case à cocher) ;
- Copier : vers le lecteur A ou B, sous le même nom ou un autre ;
- Supprimer : comme ERA (les entrées du catalogue reçoivent &E5).
Un fichier du même nom est remplacé après confirmation. La disquette devient modifiée (à enregistrer), refusé si elle
est protégée. Les écritures sont gardées dans une session SNR 2. Rafraîchie deux fois par seconde.
Glisser des fichiers du PC sur la fenêtre les importe, comme le bouton Importer (le nom AMSDOS est demandé pour
chacun).

Désassembler un binaire (*Outils > Désassembler un binaire...*) : trois boutons, *Désassembler un fichier du lecteur
A*, *... du lecteur B* (le catalogue s'affiche à gauche : nom, extension, taille ; un clic sur un fichier le
désassemble) et *Désassembler un fichier de l'ordinateur...* (sélecteur de fichiers). L'en-tête AMSDOS est reconnu
tout seul (somme de contrôle des octets 0 à 66) et n'est pas désassemblé ; ses adresses de début (octets 21-22) et
d'exécution (octets 26-27) sont mises en commentaire en première ligne (`; Début : &C000   Exécution : &C000`). Le
champ *Adresse de début* permet de redésassembler à partir d'une autre adresse, utile pour un fichier sans en-tête
(désassemblé à partir de &0000 par défaut). L'adresse d'exécution est repérée par une ligne de commentaire ; une
instruction coupée par la fin du fichier est donnée en `db`. Format des lignes : celui du débogueur (adresse,
octets, instruction). *Enregistrer...* écrit le texte dans un fichier (`.asm` proposé).

Explorateur graphique (*Outils > Explorateur graphique*) : la mémoire dessinée en tuiles, pour retrouver les
sprites, polices et décors d'un jeu (onglet « Tiles » de l'original). Réglages :
- Source : la mémoire du CPC, un fichier d'une disquette insérée (lecteur A ou B) ou un fichier du PC
  (« Choisir un fichier... », 4 Mo au plus) ; les fichiers d'une disquette sont listés selon son format (DATA,
  SYSTEM, ROMDOS D10 de ParaDOS), la liste est relue à chaque ouverture. On explore les données du fichier sans
  son en-tête AMSDOS quand il en a un (l'adresse de chargement et le type sont rappelés) :
  les adresses sont alors des positions dans le fichier, découpé en blocs de 64 Ko, l'accès est grisé. Une tuile
  éditée ne change que la copie du fichier (la disquette reste intacte). La source « Disquette entière » (lecteur A
  ou B) donne tous les secteurs de la disquette, piste après piste, face 0 puis face 1, les secteurs d'une piste dans
  l'ordre de leurs ID ; sous la souris et pour la tuile choisie, on lit la piste, la face, le secteur et la position
  dans le secteur. « Rafraîchir » relit la disquette (si elle a changé). La source « Cartouche » donne toutes les
  banques de la cartouche du CPC+ à la suite (sous la souris : la banque et la position dans la banque) ;
- Mode : celui de l'écran à cet instant, ou mode 0, 1, 2 (2, 4 ou 8 pixels par octet), avec les couleurs actuelles
  des stylos (palette de l'ASIC sur CPC+, moniteur choisi) ;
- Couleurs : les 16 stylos utilisés pour dessiner. Par défaut, ceux du CPC (suivis quand le programme les change) ;
  un clic sur un stylo choisit une autre des 27 couleurs, comme dans *Outils > Gate Array*, et ce sont alors les
  couleurs choisies qui servent (aussi dans l'éditeur de tuile, l'image enregistrée ou copiée) jusqu'à « Couleurs du
  CPC ». « Enregistrer .PAL... » et « Charger .PAL... » écrivent et lisent un fichier de palette d'Advanced OCP Art
  Studio (239 octets : mode, 16 stylos et bordure ; écrit avec un en-tête AMSDOS, adresse &8809 ; lu avec ou sans) ;
  le chargement choisit aussi le mode du fichier. L'animation des couleurs n'est pas reprise : la première image
  seulement, et les 12 images sont écrites avec la même couleur ;
- Couleurs changées pendant l'image (raster : une palette pour le haut de l'écran, une autre pour le bas) : la liste
  à côté de « Couleurs du CPC » propose « Couleurs actuelles » ou chaque partie de l'écran (« Lignes 0 à 173 »,
  « Lignes 174 à 271 »...), lignes de l'image affichée. Le bouton « ⌖ Viser » attend un clic sur l'écran du CPC
  (curseur en croix, Échap pour annuler ; le clic ne va pas au CPC) : il prend les couleurs de la partie visée et
  affiche la ligne et l'adresse de l'octet montré à cet endroit (mesurée pendant l'image suivante, comme pour le crayon
  optique : juste en overscan ou avec des changements du CRTC) ;
- Adressage : linéaire (les octets d'une tuile se suivent ligne après ligne, les tuiles se suivent colonne après
  colonne) ou écran (lignes d'une tuile espacées de &800, comme l'écran du CPC : 40 × 25 tuiles depuis &C000) ;
- Accès : lue par le Z80, écrite par le Z80 (ROM et banques de RAM du moment), ou RAM directe ;
- Mémoire (en haut à droite) : le bloc de 64 Ko de la RAM, comme dans le débogueur (« 0 - 64 », « 64 - 128 »
  sur un 6128, plus avec une extension) ; au-delà du premier bloc, l'accès est forcément la RAM directe ;
- Zoom, taille d'une tuile (octets × lignes), taille de la grille ou « Ajuster » pour remplir la fenêtre ;
- Quadrillage : les lignes de délimitation autour de chaque tuile (décoché : les tuiles se touchent).
La barre de défilement, la molette, Page préc./suiv., les boutons −1 / +1 (un octet), les boutons du pas (nombre
d'octets au choix, par exemple 80 pour une ligne de l'écran) et le champ d'adresse (hexadécimal ou décimal)
déplacent la première tuile. Un clic (ou les flèches) choisit une tuile, dessinée en
négatif ; on voit son adresse et son numéro, et sous la souris l'adresse et la valeur de l'octet. « Tuile en haut à
gauche » en fait la première tuile, « Voir en mémoire » ouvre ses octets dans la fenêtre *Mémoire*. « Surveiller »
redessine à chaque image (sinon « Rafraîchir »). « Enregistrer l'image » (PNG) et « Copier l'image » donnent les
tuiles sans le quadrillage, un pixel du CPC par point (8 points par octet en largeur, lignes doublées).

Onglet « Carte » (le Mapper de l'original) : pour voir la carte d'un niveau faite de tuiles. Première tuile (tuile
n° 0) et dernière tuile (ou le nombre de tuiles), début des données de la carte, taille en cases, sens de
remplissage (de droite à gauche, de bas en haut) et indexation : octets linéaires (un octet par case), compression
RL0 (un 0 suivi d'un nombre donne autant de cases de la tuile 0), mots big endian (deux octets par case, poids fort
d'abord), compression et linéaire (un octet de compte : bit 7 à 1, les compte & 127 octets suivants sont des tuiles ;
sinon l'octet suivant est répété compte fois). Les numéros sont pris modulo le nombre de tuiles. Les boutons
« = tuile choisie » reprennent l'adresse de la tuile sélectionnée dans l'onglet Tuiles. « Aperçu de la carte » montre
la carte dans la grille : la barre de défilement, la molette, −1 / +1 et le pas déplacent alors le début de la carte ;
un clic sur une case donne la tuile et l'adresse de sa donnée (« Voir en mémoire » montre cette donnée), un
double-clic ouvre l'éditeur sur la tuile de la case. « Enregistrer l'image » et « Copier l'image » donnent alors la
carte entière. Dans l'onglet Tuiles, le numéro d'une tuile est compté depuis la première tuile de la carte.

Éditeur de tuile (double-clic sur une tuile, ou « Modifier la tuile... ») : les pixels de la tuile en grand, dans
le mode de l'explorateur. Outils : pipette (prend le stylo d'un pixel), crayon (on peut glisser), remplissage (les
pixels du même stylo qui se touchent). Bouton gauche : couleur de gauche, bouton droit : couleur de droite ; un clic
gauche ou droit sur un stylo de la palette (16, 4 ou 2 selon le mode) le choisit. Avec « Modifier la palette », un
clic sur un stylo ouvre les 27 couleurs du CPC et change la couleur dans la machine, comme INK. Ajouts par rapport à
l'original : Défaire (Ctrl+Z), quadrillage au choix, aperçu à la taille réelle, pixel et octet sous la souris, zoom
de départ qui remplit la fenêtre. « Copier l'image » met la tuile dans le presse-papiers. Appliquer (Entrée) écrit
la tuile dans la mémoire choisie, Annuler (Échap) la laisse telle quelle.

Éditeur d'entrées/sorties (*Outils > Éditeur d'entrées/sorties*, « Input/Output decoder » de l'original) : ce que fait
un OUT ou un IN sur le CPC. Le port (A15 à A0) et la valeur (D7 à D0) se choisissent bit par bit (bouton enfoncé =
bit à 1) ou en hexadécimal. En dessous, les circuits choisis par les lignes d'adresse à 0 et l'opération, d'après
l'état actuel de la machine : Gate Array (stylo, couleur et INK, ROM, mode, configuration de RAM), CRTC (registre
choisi et sa valeur), choix de la ROM haute, imprimante, PPI (PSG, ligne du clavier, cassette, port B...),
contrôleur de disquette, extension 4 Mo, X-Mass, HD20, Albireo, Multiface 2. Pour un IN, la valeur est lue sur le port
(sauf la donnée du contrôleur de disquette et celle du HD20, que la lecture changerait). « Instruction à PC » reprend le IN ou le
OUT à l'adresse de PC (avec la valeur du registre) ; « Suivre PC » le fait à chaque image, et la fenêtre le fait
toute seule en pause, à chaque pas du débogueur.

Composants (*Outils*) : une fenêtre par circuit, rafraîchie 5 fois par seconde, les valeurs qui viennent de
changer en orange (pratique en pas à pas) :
- CRTC 6845 : registres R0-R17 (boutons − et + pour changer R0-R15 d'un cran à la volée), type, adresse de l'écran, fréquence de l'image, compteurs (HCC, VCC, VLC), synchros ;
- Gate Array : mode, ROM basse/haute, configuration RAM, mémoire vue par le Z80, compteur d'interruptions, encres (clic sur une couleur : choix parmi les 27 couleurs du CPC, appliqué à la volée ; sous BASIC les tables de couleurs du firmware suivent, comme avec INK). Un programme qui change ses couleurs pendant l'image (raster) a en plus une section par partie de l'écran (« Couleurs, lignes 0 à 173 », « lignes 174 à 271 »...), notées tant que la fenêtre est ouverte ; « ⌖ Viser l'écran » puis un clic sur l'écran du CPC montre la ligne, l'adresse de l'octet affiché là et marque la palette de cette partie (◄ point visé) ;
- PPI 8255 : ports A, B, C et contrôle, détail des bits (VBL, marque, 50/60 Hz, moteur, PSG...) ;
- PSG AY-3-8912 : registres, fréquence, mixeur et volume de chaque voie, bruit, enveloppe ; bouton devant chaque voie
  pour la couper ou l'activer (dans le son de l'émulateur, toutes réactivées à la fermeture de la fenêtre) et
  vu-mètre du niveau de chaque voie (dégradé blanc, jaune, rouge) ;
- contrôleur de disquette µPD765 : phase, moteur, MSR, commande et résultat, ST0-ST3, lecteurs ;
- ASIC (CPC+) : verrou, interruption programmable, écran coupé, défilement fin, DMA, sprites, palette 12 bits ;
  clic sur une couleur de la palette (stylos, bord, couleurs des sprites) : barres rouge/vert/bleu de 0 à 15, OK ou Annuler ;
  images des 16 sprites (4 x 4) à droite de leur liste, bouton devant chaque sprite (ou clic sur son image) pour le
  cacher sur l'écran du jeu, boutons « Afficher tous » et « Cacher tous » ;
  bouton et vu-mètre pour chaque canal DMA (canal coupé : ses écritures de volume dans le PSG sont mises à 0).
  Les sprites cachés et les canaux coupés reviennent à la fermeture de la fenêtre.

Assembleur en ligne : double-clic sur une ligne du désassemblage, machine en pause, ou pendant que le CPC tourne si
« Suivre PC » est décoché (ou dans une vue montrant un autre bloc) : les octets sont écrits entre deux images, le
programme prend le nouveau code tout de suite (il peut planter si on change ce qu'il exécute). La saisie s'ouvre à
droite de la ligne (qui reste visible). Le double-clic ne pose plus de point d'arrêt (clic droit ou F9). Entrée écrit l'instruction à l'adresse de la ligne (quelle que soit sa taille)
et passe à la ligne suivante ; Entrée sur une saisie vide ou Échap pour sortir ; flèches haut/bas pour changer
de ligne. Même syntaxe que le désassembleur, instructions non documentées comprises (`sll`, `ixh`, `out (c),0`...).
Nombres : `&12`, `#12`, `$12`, `0x12`, `12h`, décimal, `'A'` ; `$` = adresse de la ligne (`jr $-2`) ;
additions/soustractions simples (`ld hl,&C000+80`) ; directives `db` (octets et "texte") et `dw`.
Le désassemblage s'élargit avec la fenêtre.

Affichage : moniteur couleur (CTM644), vert (GT65) ou mode nuit (rouge), luminosité de 60 à 150 %, scanlines
(25, 50 ou 75 %), lissage, zoom en pixels entiers (tous les pixels du CPC de la même taille).
*Garder aspect ratio* (coché par défaut) garde les proportions de l'écran du CPC, avec des bandes noires si besoin.
Décochée, l'image est étirée sur toute la fenêtre, ou sur tout l'écran en plein écran. Le zoom en pixels entiers,
qui garde forcément les proportions, est alors grisé.

Sauvegarde rapide : F3 enregistre l'état complet de la machine, Maj+F3 le recharge (emplacements 1 à 9 dans
*Fichier > Emplacement de sauvegarde rapide*). Les fichiers vont dans `<dossier des snapshots>\<nom du jeu>\
Emplacement N.sna` ; le nom du jeu vient de la disquette A, sinon B, de la cassette, de la cartouche ou du
dernier snapshot chargé (nom de l'archive pour un fichier tiré d'un `.zip`, sans « Face A »/« Side B »).
Le dossier des snapshots se choisit dans *Fichier > Préférences* ; par défaut c'est `Snap` à côté de l'exe,
créé au démarrage s'il n'existe pas. Sur la même machine, le chargement rapide garde les disquettes et la
cassette insérées.

Chargements accélérés (*Fichier > Préférences*, ajout par rapport à l'original) : vitesse maximale automatique
pendant les accès disquette (moteur allumé et contrôleur actif) et/ou pendant le chargement d'une cassette
(PLAY + moteur), retour à 100 % ensuite ; son coupé pendant ce temps. Pour la cassette, une touche ou la
manette actionnée pendant que le moteur tourne arrête le turbo jusqu'au prochain démarrage du moteur (jeux qui
laissent le moteur allumé). L'option « Disquette rapide » de la machine (F4) ne fait que supprimer les
attentes du contrôleur, comme dans l'original : gain d'environ 25 % seulement.

Thème de l'interface (*Fichier > Préférences*, ajout par rapport à l'original) : quatre couleurs, le fond des
fenêtres, les menus et boutons (avec la barre d'état), le texte, et l'accent (cases à cocher, boutons radio,
sélections). Chaque couleur a sa case *Couleur accent* : elle prend la couleur d'accent de l'utilisateur (celle de
Windows ou du système, suivie quand elle change ; vide dans le fichier). Un clic sur une couleur ouvre
un choix : les 27 couleurs du CPC, rouge / vert / bleu ou `#RRGGBB`. Les couleurs changent tout de suite dans
toutes les fenêtres (Annuler revient aux précédentes) ; l'écran du CPC garde toujours ses propres couleurs.
Les thèmes sont les fichiers `.ini` du dossier `Themes` à côté de l'exe (dans le dossier des réglages sur
Android et iOS) : *Enregistrer sous* y ajoute le thème, la liste permet d'en choisir un, *Recharger* relit la
liste et le fichier du thème choisi (modifié à la main par exemple). Le thème `Defaut` (les couleurs d'origine)
est toujours là et ne peut pas être remplacé. Le thème choisi et ses couleurs sont retenus dans les préférences.
Le thème a aussi les 6 couleurs du désassemblage du débogueur Z80 (*Couleurs du désassemblage*) : labels (ambre
`#FFC857`), commentaires de l'utilisateur (vert `#7EE787`), commentaires automatiques (gris bleu `#8A9BB0`),
adresses (bleu clair `#79C0FF`), octets (gris `#8B8B8B`) et instructions (blanc `#F0F0F0`) ; clés `DasmLabel`,
`DasmComment`, `DasmAuto`, `DasmAddress`, `DasmBytes`, `DasmInstruction` du fichier (absentes : ces couleurs).
Les repères du désassemblage gardent leurs couleurs : point d'arrêt ● en rouge, PC ▶ en jaune.
Une septième couleur, *Octets modifiés* (rouge `#FF0000` par défaut, clé `Modified`), montre les octets modifiés :
- fenêtre *Mémoire* : un octet écrit par la fenêtre (ou par l'assembleur du débogueur) tant qu'il diffère de sa valeur
  d'avant ; sur les pages de la cartouche, un octet qui diffère de son fichier ;
- *Outils > Disquette* : un octet d'un secteur qui diffère de la disquette telle qu'elle a été insérée ou enregistrée
  (tout le secteur quand il n'existait pas : piste reformatée, autre ID) ;
- explorateur de cartouche : un octet qui diffère du fichier de la cartouche ;
- débogueur Z80 : les octets et l'instruction d'une ligne dont un octet est modifié (mêmes règles que la fenêtre
  *Mémoire*).
Un octet remis à sa valeur reprend sa couleur normale ; quand plus rien ne diffère, la disquette ou la cartouche n'est
plus modifiée : l'étoile de la barre d'état disparaît et rien n'est demandé à l'éjection.

```ini
[Theme]
Background=#000080
Controls=#0000FF
Text=#FFFF80
Accent=
```

## Retour arrière

Comme sur les émulateurs récents, on peut remonter le temps. La machine garde son état après chaque image (la
mémoire, le Z80, le CRTC, le Gate Array, le PSG, le contrôleur de disquette, la cassette...), sous forme de
différences avec l'image précédente (souvent moins de 1 Ko par image : 5 minutes tiennent dans 15 Mo environ).
- La touche pour reculer (PageUp par défaut), maintenue, met la machine en pause et rembobine : lentement au
  début, puis de plus en plus vite (jusqu'à 6 fois), avec des bandes parasites à l'écran et le son d'une bande
  qui rembobine. Relâchée, l'image s'arrête là, nette.
- La touche pour réavancer (PageDown), maintenue, revient vers le présent si on est allé trop loin.
- La touche Pause relance la machine depuis l'image affichée ; tout ce qui venait après est oublié.
- Les boutons ◀◀ et ▶▶ de la barre d'état, maintenus, font de même (souris ou doigt, pour les téléphones).
- Dans le débogueur, les boutons *<<* et *>>* avancent ou reculent d'une seule image (voir *Débogueur Z80*).

La durée gardée (0 : pas de retour arrière, 300 secondes par défaut, jusqu'à une heure) et les trois touches (reculer,
réavancer, pause) se choisissent dans *Paramètres de la machine* (F4). Les touches choisies ne vont plus au CPC. Pas
de retour arrière pendant une partie en réseau, une session SNR, ni pendant l'enregistrement d'une vidéo, du son ou
d'une cassette. Insérer ou éjecter une disquette ou une cassette efface ce qui était gardé (ce n'est plus la même
machine). Les écritures du CPC sur une disquette ne sont pas annulées par le retour arrière.

## Insérer, cataloguer et lancer

**Disquettes > Lecteur A** (ou **Lecteur B**) **> Insérer, cataloguer et lancer...** insère la disquette choisie puis
affiche ses fichiers (nom, extension, taille ; le programme de démarrage est présélectionné). Le format (DATA / SYSTEM /
ROMDOS D10, pour les disquettes 800 Ko de ParaDOS) et la piste du catalogue se choisissent dans la fenêtre, comme dans Outils > Fichiers. Un double-clic sur un
fichier tape `|A` (ou `|B`, ùA / ùB sur un clavier français) puis `RUN"FICHIER` au clavier du CPC, sans
redémarrage : le CPC doit être au BASIC. Si la disquette utilise d'autres utilisateurs que 0, `|USER,n` est tapé aussi.
Une disquette qui se lance par `|CPM` (détectée comme dans **Fichier > Ouvrir et lancer**) n'a pas de fichier à
choisir : `|CPM` est tapé directement. Depuis le lecteur B, un message rappelle que `|CPM` démarre toujours sur le lecteur A.

## Fichiers récents

Chaque menu garde ses 10 derniers fichiers, le dernier utilisé en premier :
**Disquettes > Lecteur A > Fichiers récents**, **Disquettes > Lecteur B > Fichiers récents**,
**Cassette > Fichiers récents**, **Cartouche > Fichiers récents** et **Fichier > Snapshots récents**.
Un clic insère le fichier (ou charge le snapshot), sans le lancer. Le chemin complet s'affiche en infobulle.
Un fichier qui n'existe plus est retiré de la liste. **Vider la liste** efface la liste du menu.
Les listes sont gardées dans les paramètres de l'utilisateur (`settings.json`).

## Mises à jour

*Aide > Vérifier les mises à jour* (Windows et Linux ; sur macOS l'application est un paquet signé, et Android et
iOS passeront par leurs magasins) regarde la dernière release de GitHub (son tag `vX.Y`, par l'API de GitHub, ou à
défaut par la redirection de `releases/latest`) et la compare à la version en cours. Si elle est plus récente, il
propose de l'installer : le paquet de ce système est celui dont le nom contient `win` ou `linux` et `x64` ou `arm`
(`.zip` pour Windows, `.tar.gz` pour Linux, comme les donnent `packaging/windows` et `packaging/linux` : à garder
pour les releases). Il est téléchargé, décompressé, et ses fichiers remplacent ceux du dossier de l'émulateur : un
fichier en cours d'utilisation ne peut pas être écrasé mais peut être renommé, chaque ancien fichier devient donc
`nom.old-update` (effacé au démarrage suivant), et en cas d'erreur tout est remis comme avant. Les autres fichiers
du dossier (`Snap`, thèmes ajoutés...) restent. L'émulateur se ferme ensuite comme par *Fichier > Quitter*
(disquettes modifiées, réglages) et redémarre tout seul. Si le dossier ne peut pas être modifié (`C:\Program Files`
sans droits d'administrateur), un message le dit et donne la page de la release pour une installation à la main.

## Jeu à deux en réseau

*Réseau > Créer une partie* : l'ordinateur attend le second joueur (port 6128 par défaut) et affiche ses adresses
sur le réseau local. *Réseau > Rejoindre une partie* : le second joueur donne l'adresse de cet ordinateur. Dès qu'il
est là, l'hôte lui envoie tout l'état de sa machine (modèle, ROMs, mémoire, puces, disquettes, cassette : le format
des sessions SNR 2), et les deux machines repartent de cet état (l'hôte aussi, par le même chemin, pour qu'elles
soient identiques). Ensuite chacun joue avec son clavier, ses manettes, le clavier comme joystick ou le joystick
tactile : à chaque image, les touches des deux joueurs vont aux deux CPC.

J'ai utilisé un système qui s'apparrente à ce que j'ai fait pour mon jeu Open Fire Department (disponible dans un autre de mes dépôts)

Rien d'autre n'est envoyé : l'émulation est déterministe (comme le montrent les sessions SNR), les deux machines
font exactement la même chose, « hasard » des jeux compris (registre R, compteurs, moment des touches). Les touches
de l'image n sont envoyées 3 images à l'avance (60 ms) et appliquées des deux côtés au début de la même image : le
réseau a le temps de les porter, et le jeu attend l'autre joueur s'il est en retard (ou en pause). Toutes les
secondes, chaque côté envoie une empreinte de sa mémoire et du Z80 : si elles diffèrent, la barre d'état l'indique.

Seul l'hôte change la machine. Ce qu'il fait sur la machine (insérer ou éjecter une disquette, inverser les
disquettes, cassette, reset, *Lancer*, bouton STOP et RESET de la Multiface II, débogueur...) n'est pas fait tout de
suite : l'action part avec ses touches d'une image à venir, et les deux machines l'appliquent au début de cette même
image (les actions sont celles que les sessions SNR 2 enregistrent déjà). Un jeu sur deux faces se joue donc à deux :
l'hôte change de face, l'invité la reçoit. Ce qui relance sa machine (snapshot, sauvegarde rapide, cartouche,
réglages de la machine) renvoie tout son état, comme au début, et les deux machines repartent de lui. L'invité
ne peut rien de tout cela (un message le dit).

La vitesse est celle de l'hôte : quand il en choisit une (pourcentage prédéfini ou saisi), l'invité la prend aussi,
et retrouve la sienne à la fin. La vitesse maximale (F9) et le turbo automatique des chargements sont refusés : les
deux machines doivent aller au même pas. Le volume et la coupure du son restent ceux de chacun. Les sessions SNR et
le bouton du Hacker (sa ROM n'est pas envoyée) restent refusés. *Réseau > Quitter la partie* la termine pour les
deux ; chaque machine continue seule.

*Réseau > Remapper les touches envoyées* permet à chacun de jouer avec sa manette quand le jeu attend des touches
du clavier. Exemple : le second joueur de Double Dragon joue avec A, Q, O, P et ESPACE ; on met en face de
« Joystick haut » la touche A, de « Joystick bas » la touche Q, etc. La colonne de gauche est ce que le joueur
appuie (touche, direction ou bouton de la manette, clavier comme joystick), celle de droite la touche du CPC envoyée
à la place : un clic sur une case attend la touche ou la manette. Une case de droite vide : la touche part telle
quelle (par défaut, rien n'est remappé). « + » ajoute une ligne, « Vider » enlève le remappage d'une ligne. Le
remappage est fait juste avant l'envoi, sur les touches de ce joueur : les deux machines reçoivent la même chose.

Le lien est en TCP : rien n'est perdu ni dans le désordre, ce qui suffit sur un réseau local ou une bonne connexion.
Sur une liaison Internet qui perd des paquets, un paquet perdu retient les deux jeux le temps qu'il soit renvoyé (de
l'UDP avec les touches des dernières images répétées dans chaque paquet, comme GGPO ou RetroArch, tiendrait mieux).

Sur Internet, l'hôte doit ouvrir le port (6128, en TCP) de sa box vers son ordinateur, et donner l'adresse de sa
box. `tests/CapriceForever.NetTest` relie deux émulateurs dans le même programme et vérifie qu'ils restent
identiques pendant une partie de Double Dragon à deux (chaque image, le second joueur au joystick remappé sur
A Q O P ESPACE), avec en cours de partie une disquette insérée
en B, deux inversions, une éjection, un changement de vitesse et l'envoi de toute la machine de l'hôte.

## Langues

*Fichier > Langue* : français, anglais, allemand ou espagnol, changée tout de suite (les menus, la barre d'état et
les fenêtres d'outils ouvertes, qui sont refermées et rouvertes dans la nouvelle langue) et retenue dans les
réglages. Au premier lancement, c'est la langue du système si elle existe, sinon l'anglais.

Tous les textes de l'application (menus, fenêtres, messages, et ceux du moteur : erreurs, descriptions des circuits
et des blocs de cassette...) sont dans des fichiers `languages/<code>.ini` à côté du programme, un par langue :
`fr.ini`, `en.ini`, `de.ini`, `es.ini`. Le code n'en contient plus : il les demande par leur clé,
`Lang.T("Main.File")` ou `Lang.F("Main.QuickSave", slot, nom)` pour un texte avec des valeurs ({0}, {1}...),
et `{v:Tr Menu.File}` dans le XAML. Format :

```
[Language]
Name=English                   nom montré dans Fichier > Langue
[Texts]
Menu.File=_File                clé=texte ; _ devant la lettre de l'accès clavier (Alt+F)
Main.QuickSave2=Quick save {0}: {1}
```
`\n` est un retour à la ligne ; les espaces au début et à la fin d'un texte comptent. Pour ajouter une langue :
copier `en.ini` sous un autre nom (`it.ini`, `nl.ini`...), traduire les textes et le nom ; elle apparaît dans le
menu au lancement suivant. Une clé absente d'un fichier est prise dans le français. Les fichiers sont aussi intégrés
à `CapriceForever.Core.dll` (Android, iOS, ou dossier `languages` supprimé) ; ceux du dossier les remplacent.
Les sources sont dans `src/CapriceForever.Core/Languages`, copiés à côté du programme à la compilation.
Les fichiers langues pour allemand et espagnol ont été générés par une IA. Si vous avez des suggestions, vue des erreurs, n'hésitez pas à me le signaler, merci.

`python3 tools/i18n/scan.py` liste les textes en français qui resteraient dans le code.

## Compiler et tester

Prérequis : SDK .NET 10 (ou plus récent). Le programme démarre avec le runtime .NET 10, ou à défaut avec un
runtime plus récent (.NET 11...) : `RollForward` vaut `Major` dans `CapriceForever.Desktop.csproj`.

```
dotnet build -c Release
dotnet run -c Release --project tests/CapriceForever.BootTest -- <dossier Roms> 150 boot.png
dotnet run -c Release --project tests/CapriceForever.BootTest -- <dossier Roms> 150 basic.png "PRINT 2+2\n"
dotnet run -c Release --project tests/CapriceForever.BootTest -- <dossier Roms> 10 x.png zex:zexdoc.com
```

Arguments : dossier des ROMs (`OS6128.ROM`, `BASIC1-1.ROM`, `AMSDOS.ROM`), nombre d'images à émuler,
fichier PNG de capture, puis éventuellement un texte à taper (`\n` = touche Return) ou `zex:<fichier .com>`
pour lancer le test d'instructions Z80 ZEXDOC/ZEXALL (long : de l'ordre d'une heure).
Variable `CPC_PROFILE=<fichier .ini>` : démarre la machine décrite par un profil de Caprice Forever.

## Version Windows redistribuable

```
packaging\windows\build.cmd                 (x64 et ARM64 ; ou : build.cmd win-x64, build.cmd win-arm64)
```
Le script produit `dist/CapriceForever-<version>-win-x64.zip` pour les PC Intel/AMD sous Windows 10 et 11, et
`dist/CapriceForever-<version>-win-arm64.zip` pour les PC ARM sous Windows 11 (Snapdragon, Surface Pro X...).
Chaque archive est autonome, sans .NET à installer (environ 43 Mo). Elle contient `CapriceForever.exe` et ses
bibliothèques, ainsi que `LISEZMOI.txt` (installation, ouverture des fichiers par double-clic, SmartScreen, ligne de
commande) et la licence. L'archive est assemblée par `tools/PackWindows`. On peut aussi la produire depuis Linux
(`sh packaging/windows/build.sh`), mais l'exe n'a alors ni icône ni numéro de version dans ses propriétés : le SDK
.NET ne sait les écrire que sous Windows.

## Version macOS (GitHub)

Le workflow `.github/workflows/macos.yml` fabrique la version macOS sur un Mac de GitHub. On le lance de deux
façons :
- à la main, dans l'onglet *Actions > macOS > Run workflow* : les `.dmg` sont ensuite dans les *Artifacts* de
  l'exécution ;
- en poussant une étiquette de version (`git tag v1.0` puis `git push origin v1.0`) : les `.dmg` sont aussi
  publiés dans la *Release* GitHub du même nom.

Il produit `CapriceForever-<version>-osx-arm64.dmg` (Mac à puce Apple, M1 à M4) et `...-osx-x64.dmg` (Mac Intel),
pour macOS 12 ou plus récent. Chaque `.dmg` contient l'application « Caprice Forever .NET », à glisser sur le
dossier Applications, avec le lien vers ce dossier, un `LISEZMOI.txt` et la licence. Comme sous Windows et Linux,
.NET est inclus. Le workflow vérifie aussi que le programme démarre et reste lancé 10 s.

Le travail est fait par `packaging/macos/build.sh`, utilisable aussi sur un Mac :
- il assemble le paquet `.app` (`Info.plist`, icône `CapriceForever.icns`) ;
- il signe l'application « ad hoc », signature qu'exigent les Mac à puce Apple ;
- il crée l'image disque avec `hdiutil`.

L'application n'est pas signée par un développeur Apple identifié. Au premier lancement, macOS la bloque : il
faut passer par *Réglages Système > Confidentialité et sécurité > Ouvrir quand même*, ou taper
`xattr -cr "/Applications/Caprice Forever .NET.app"` (expliqué dans `LISEZMOI.txt`).

Les `.dsk`, `.cdt`, `.sna`, `.cpr`, `.xpr` et `.cro` s'ouvrent par double-clic dans le Finder ou en les déposant sur l'icône du
Dock. macOS transmet ces fichiers par un événement, pas par la ligne de commande : `App.axaml.cs` les reçoit et
`MainWindow.OpenFromSystem` les charge une fois la machine démarrée.

## Version Linux

```
packaging\linux\build.cmd                 (depuis Windows)
sh packaging/linux/build.sh               (depuis Linux)
```
Ces scripts produisent `dist/CapriceForever-<version>-linux-x64.tar.gz` et `...-linux-arm64.tar.gz` (Raspberry Pi
4/5 et autres machines ARM 64 bits). On peut n'en demander qu'une : `build.cmd linux-x64`. Chaque archive est
autonome, sans .NET à installer (environ 40 Mo). L'archive est assemblée par `tools/PackLinux`, qui donne aux
programmes et aux scripts leurs droits d'exécution Linux, même quand elle est faite sous Windows. Elle contient :
- `app/` : le programme ;
- `capriceforever` : lancement sans installation, par exemple `./capriceforever jeu.dsk` ;
- `install.sh` : installe pour soi dans `~/.local`, ou pour tous les utilisateurs avec `sudo ./install.sh --system`
  (dans `/opt/capriceforever`). Il ajoute le menu des applications (Jeux), l'icône, la commande `capriceforever` et
  l'ouverture des `.dsk`, `.cdt`, `.sna`, `.cpr`, `.xpr` et `.cro` par double-clic ;
- `uninstall.sh` : désinstalle, en gardant les réglages ;
- `LISEZMOI.txt` : mode d'emploi.

Particularités sous Linux :
- **Ligne de commande** : `-Turbo` et `--Turbo` valent `/Turbo`. Un argument qui est un fichier ou un dossier
  existant, comme `/home/moi/jeu.dsk`, reste un fichier. Une commande BASIC avec guillemets se met entre
  apostrophes : `'/Command=RUN"DISC'`.
- **Chemins venus de Windows** : les ROMs, cartouches et fichiers cités dans un profil `.ini` ou un script
  (`Roms\Utopia.rom`, `disques\jeu.dsk`) sont trouvés sans tenir compte de la casse ni des `\`. Un chemin
  `C:\...` est cherché par son seul nom de fichier dans le dossier des ROMs.
- **Boîtes d'ouverture de fichiers** : celles de GTK 3 ou du portail du bureau. Les filtres acceptent les
  extensions en majuscules (`JEU.DSK`).
- **Presse-papiers** : *Copier l'image* donne un PNG que GIMP, LibreOffice, etc. savent coller. Les atomes X11 du
  presse-papiers sont créés au démarrage (`LinuxX11.cs`), pour que la copie marche aussi dans une session X où
  l'émulateur tourne seul, sur une borne par exemple.
- **Son** : OpenAL Soft (fourni), qui passe par PulseAudio, PipeWire ou ALSA.
- **Manettes** : SDL2 (fourni).
- **Wayland** : le programme passe par XWayland.

## Core RetroArch (libretro)

`src/CapriceForever.Libretro` : le moteur en core pour RetroArch, sans rien réécrire. NativeAOT compile le C# en une
bibliothèque native qui exporte les fonctions `retro_*` de l'API libretro (`LibretroCore.cs`) ; le runtime .NET est
dedans : un seul fichier, rien à installer sur la machine qui le reçoit (les ROMs aussi sont dedans : pas de BIOS
à fournir à RetroArch).

```
dotnet publish src/CapriceForever.Libretro -c Release -r win-x64      # capriceforever_libretro.dll
dotnet publish src/CapriceForever.Libretro -c Release -r linux-x64    # capriceforever_libretro.so
```

NativeAOT compile pour le système où il tourne (pas de version Windows depuis Linux, ni l'inverse). Sous Windows il
lui faut l'éditeur de liens de Visual Studio : charge de travail « Développement Desktop en C++ » (Visual Studio
2022 ou ses Build Tools) ; sous Linux, clang et zlib. Le fichier se trouve dans
`bin/Release/net10.0/<rid>/publish/` ; seul `capriceforever_libretro.dll` (ou `.so`) est à copier dans le dossier
`cores` de RetroArch (les fichiers `.pdb`/`.dbg` sont les symboles de débogage, `libSystem.IO.Ports.Native` n'est
pas utilisé par le core).

Le workflow GitHub *Libretro* (`.github/workflows/libretro.yml`, lancé à la main par *Actions > Libretro > Run
workflow*, ou par un tag `v*` qui met aussi les fichiers dans une release) compile le core sur les machines de
GitHub : Windows x64 (`.dll`), Linux x64 et arm64 (`.so`, Ubuntu 22.04 : glibc 2.35 ou plus récente), macOS
universel Apple Silicon et Intel (`.dylib`). Chacun dans un `.zip` avec le fichier `.info`.

`.gitlab-ci.yml` (à la racine) : un brouillon de recette pour le serveur de compilation de libretro
(git.libretro.com), à discuter avec l'équipe libretro pour que le core soit proposé par le *Online Updater* de
RetroArch. Le core ne se compile pas avec make comme les autres : chaque job installe le SDK .NET 10 et fait le
`dotnet publish`, sur une machine du système visé (Linux x64 et arm64, Windows x64, macOS universel ; les tags des
machines arm64, Windows et macOS sont à demander à l'équipe libretro).

Copier aussi `src/CapriceForever.Libretro/capriceforever_libretro.info` dans le dossier `info` de RetroArch : sans
lui, RetroArch croit que le core ne sait pas sauvegarder son état et refuse les sauvegardes d'état, le rembobinage
et le run-ahead (ou activer *Réglages > Cœurs > Ignorer les capacités de sauvegarde instantanée du cœur*). Si
RetroArch ne le prend pas en compte, supprimer `core_info.cache` dans ce même dossier `info` (il le refait).

Dans RetroArch : *Charger un core > Caprice Forever*, puis *Charger du contenu* (ou un `.zip` qui en contient un :
RetroArch le sort de l'archive). Le contenu démarre comme dans l'émulateur :
- **DSK** : dans le lecteur A, `RUN"` du programme trouvé sur la disquette (sinon `CAT`), après un reset ;
- **M3U** : une liste de disquettes (un fichier par ligne, chemin depuis le dossier de la liste, `fichier|nom` pour
  le nom montré, `#` pour un commentaire), pour les jeux sur plusieurs disquettes ou faces : la première démarre,
  *Disk Control* de RetroArch (menu rapide) éjecte, choisit une autre disquette de la liste, la met dans le
  lecteur, en ajoute (*Charger un nouveau disque*) ; RetroArch se souvient de la disquette en cours (fichier
  `.ldci`). Ce que le CPC écrit sur une disquette reste avec elle tant que RetroArch tourne, pas dans son fichier ;
- **SNA** : sur la machine du snapshot (464, 664, 6128, 464 ou 6128 Plus), ou sur le modèle des options ;
- **CPR**, **XPR**, **CRO** : un 6128 Plus (ou le Plus choisi dans les options) avec la cartouche ;
- **CDT** : dans le lecteur de cassettes, `|TAPE` (si le CPC a un lecteur de disquettes) puis `RUN"` avec PLAY
  enfoncé ;
- sans contenu (*Démarrer le core*) : le CPC en BASIC.

L'image fait 768 × 272 (la zone visible de l'émulateur, rapport d'aspect 1,41 : une ligne du CPC fait 2 pixels de
haut), à 50,08 images par seconde ; le son 62 500 Hz stéréo (celui de l'émulateur avec les périphériques
sonores). Les ROMs sont celles intégrées au Core (machines anglaises).
- **Clavier** : la touche du PC à l'endroit d'une touche du CPC (comme dans l'émulateur), le pavé numérique est
  celui du CPC, Alt gauche = COPY (la langue des options donne le clavier du CPC : AZERTY en français). Activer le *mode jeu* de RetroArch (touche Arrêt défil, *Game Focus*), sinon ses
  raccourcis prennent des touches.
- **Manettes** : les ports 1 et 2 de RetroArch sont les joysticks 0 et 1 du CPC (la croix, B = feu 1, A = feu 2 ;
  le joystick 1 partage les touches 6, 5, R, T, G, F du CPC). Chaque port est « Joystick » ou « Keyboard only »
  (*Contrôles > Port 1 > Type de périphérique*) : en « Keyboard only », la manette n'est pas lue, et les touches du
  PC que RetroArch donne à la manette (les flèches, X, Z…) ne sont plus que celles du CPC.
- **Sauvegardes d'état** (et le retour arrière, le run-ahead de RetroArch) : l'état exact de la machine (les blocs
  de mémoire du retour arrière de l'émulateur : RAM, Z80, CRTC, Gate Array, PSG, FDC, cassette, ASIC), avec un
  snapshot SNA du même moment : relu dans la même session, l'état exact ; après un redémarrage de RetroArch, le
  snapshot. Les disquettes elles-mêmes ne sont pas dans l'état.
- **Options du core** (*Menu rapide > Options du cœur*, en français si RetroArch est en français) :
  - *Machine* : modèle (Auto : 6128, la machine du snapshot, un 6128 Plus pour une cartouche ; 464, 464 + DDI-1,
    664, 6128, 464 Plus, 6128 Plus), langue et clavier (ROMs et clavier du CPC : anglais QWERTY, français AZERTY,
    espagnol ; Auto : la langue de RetroArch ; les touches du PC agissent au même endroit sur le clavier du CPC :
    avec un clavier AZERTY, choisir français), marque (Amstrad, Orion,
    Schneider... : le nom affiché au démarrage), mémoire (celle du modèle, 128 Ko, 320 Ko, 4 Mo), CRTC (type 0 à 4,
    CPC classiques), lecteur de disquettes rapide, PlayCity. Elles servent à la prochaine mise en route : un
    changement est appliqué par *Redémarrer* (le CPC est refait et le contenu relancé ; les disquettes gardent ce
    que le CPC a écrit) ou au prochain contenu ;
  - *Vidéo* : moniteur (couleur, vert, nuit) et luminosité, appliqués tout de suite ;
  - *Médias* : démarrage automatique des disquettes et cassettes (sans lui, la disquette est dans le lecteur, la
    cassette dans le lecteur avec PLAY enfoncé, et le CPC attend en BASIC).

Essayé : RetroArch 1.18 sous Linux (le core charge, DSK, ZIP, M3U avec son *Disk Control* étendu, BASIC sans
contenu) et un petit frontal libretro en C : clavier, son, changement de disquette d'une liste M3U (`CAT` montre
la deuxième), ports « Joystick » / « Keyboard only » (`JOY(0)`), état exact et état relu par le snapshot, SNA,
CPR (menu du 6128 Plus), CDT (1942 se charge), options (6128 et 464 français : la touche Q du PC donne A, 6128
Plus espagnol, 664 anglais pour l'espagnol, moniteur vert tout de suite, 464 Schneider après
*Redémarrer*, Gunfright sur 6128 Plus, 1942 sur 464, cartouche sur 464 Plus, options lues par RetroArch).

## Version Android

Le projet `src/CapriceForever.Android` se compile avec Visual Studio : charge de travail « Développement .NET
Multi-platform App UI » (ou la charge « android » de `dotnet workload install android`), puis *Déployer* sur un
téléphone branché ou un émulateur. Android 7 ou plus récent, processeur 64 bits (ARM64, ou x64 pour l'émulateur
Android du PC).

Le projet vise la version de .NET du SDK installé (`net$(BundledNETCoreAppTargetFrameworkVersion)-android`), et non
.NET 10 comme le PC (la charge android de .NET 8, elle, n'est plus prise en charge : erreur NETSDK1202).
**Il faut le SDK .NET 11
ou plus récent** : à partir de .NET 11, le code tourne sur CoreCLR, le moteur du PC, et le Z80 va à pleine vitesse ;
avec .NET 10 et avant, c'est le moteur Mono, et l'émulation plafonne vers 30 % de la vitesse réelle, même compilée
d'avance (AOT, LLVM). Les réglages étant lus par réflexion (JSON), le code n'est pas élagué, donc pas précompilé
(ReadyToRun) : il est compilé au démarrage. CoreCLR n'existe pas en ARM 32 bits : les très vieux téléphones sont
exclus.

Pages mémoire de 16 Ko (téléphones récents, Android 15 et plus, exigé par Google Play) : le projet Android remplace
le SkiaSharp 2.88.9 d'Avalonia 11 par SkiaSharp 3.119.4 et HarfBuzzSharp 8.3.1.5, dont les bibliothèques natives
(`libSkiaSharp.so`, `libHarfBuzzSharp.so`) sont alignées sur 16 Ko ; elles marchent aussi sur les téléphones à pages
de 4 Ko (API 21 minimum : Android 7 reste le minimum de l'application). Le build signale par l'avertissement XA0141
toute bibliothèque qui ne le serait pas.

Pour publier :
```
packaging\android\build.cmd              .apk signé avec la clé de débogage de .NET, sans mot de passe
packaging\android\build.cmd signe        .apk signé avec la clé des publications (mot de passe demandé)
packaging\android\build.cmd aab          .apk et .aab (Google Play), signés avec cette clé
sh packaging/android/build.sh [signe|aab] (depuis Linux ou macOS)
```
Le script produit `dist/CapriceForever-<version>-android.apk`, un seul fichier pour tous les téléphones (ARM 64 bits,
et x64 pour l'émulateur Android du PC), à installer directement, plus son `LISEZMOI.txt`. Il lui faut la charge de travail android de .NET
(Visual Studio : « Développement .NET Multi-platform App UI », ou `dotnet workload install android`).
- **Signature** : sans argument, l'`.apk` est signé avec la clé de débogage que .NET crée sur chaque PC (comme les
  compilations de Visual Studio) : aucun mot de passe, pratique pour essayer ou pour soi. Avec `signe` ou `aab`, il
  l'est avec la clé des publications `packaging/android/capriceforever.keystore` : à sa première utilisation, le
  script la crée (avec `keytool`, fourni avec le JDK qu'installe Visual Studio) et demande deux fois son mot de passe ;
  ensuite, il vérifie le mot de passe avant de compiler et s'arrête s'il est faux (variable `CAPRICE_KEYSTORE_PASS` :
  le mot de passe sans le demander). Cette clé reste hors du dépôt (`.gitignore`) : il faut la sauvegarder avec son
  mot de passe. Android refuse de mettre à jour une application avec un `.apk` signé par une autre clé : une version
  signée avec la clé de débogage et une signée avec celle des publications ne se remplacent pas sur un téléphone
  (désinstaller d'abord). Pour diffuser, la clé des publications ; c'est aussi elle qu'enregistrera la vérification
  des développeurs de Google.
- **Numéro de version** : celui de l'application (`ApplicationDisplayVersion` du projet, 1.3), d'où le script
  tire le code de version d'Android, qui doit augmenter d'une publication à l'autre : 1.3 donne 10300, 1.3.2 donne
  10302. Il suffit donc de changer la version dans `CapriceForever.Android.csproj`.

Il n'y a pas de copie du code : le projet compile les fichiers de `CapriceForever.Desktop` avec le symbole
`MOBILE`, sauf ce qui n'existe que sur PC (`Program.cs`, `LinuxX11.cs`, le son OpenAL). Le son passe par
`AudioTrack` (`AndroidAudioOutput.cs`). Sur un téléphone il n'y a qu'une vue, pas de fenêtres : `Window` y désigne
`Mobile/MobileWindow.cs` (`GlobalUsings.cs`), qui garde les membres utilisés (`Title`, `Show`, `ShowDialog`,
`Close`, `Closing`...), si bien que les fenêtres de l'émulateur n'ont pas changé.

Particularités :
- **Plein écran** : au démarrage, l'écran du CPC occupe tout l'écran du téléphone (sans barre d'état ni de
  navigation, qui reviennent un instant en glissant depuis le bord).
- **Touche Retour** : affiche le menu et le clavier visuel du CPC ; un nouvel appui les cache. Deux
  appuis en moins d'une seconde quittent l'émulateur (avec la même proposition d'enregistrer une disquette
  modifiée que sur PC). Les touches ◀ et ▶ (*Machine > Afficher raccourcis pour voir le menu et le clavier*) font
  la même chose au doigt.
- **Barre d'état** : juste sous l'image du CPC (qui rapetisse en gardant ses proportions, l'ensemble centré), menu
  affiché ou non ; *Affichage > Voir la barre d'état* l'affiche ou la cache (le CPC reprend alors toute la place).
- **Fenêtres** (Débogueur Z80, Réglages, messages...) : elles s'ouvrent dans des onglets sous l'écran du CPC en
  portrait, à sa droite en paysage, à la place du clavier ; le clavier est le premier onglet, chaque fenêtre a son
  ✕ pour la fermer. Les fenêtres rouvertes au démarrage ne sortent pas du plein écran ; un message ou un point
  d'arrêt affiche le menu et les onglets.
- **Garder l'aspect ratio** : coché par défaut, comme sur PC. Décoché, l'écran du CPC prend toute la place,
  moins celle du menu et des onglets quand ils sont affichés.
- **Clavier visuel du CPC** : affiché par défaut (*Entrées > Afficher le clavier visuel du CPC*). En portrait aussi, le
  pavé f0 à f9 et les flèches sont sous le bloc principal (comme en paysage) : les touches sont plus grandes que si
  les trois blocs se partageaient la largeur du téléphone.
- **Clavier du téléphone** : le bouton *⌨ Clavier du téléphone*, en bas du clavier visuel, cache le clavier visuel
  (l'écran du CPC reprend sa place) et ouvre le clavier du téléphone, celui des messages. Ce que vous tapez va au CPC,
  un caractère après l'autre, dans la langue du CPC (un « é » tapé devient la bonne touche du CPC français, ou un
  « e » sur un CPC anglais) ; Retour arrière est DEL, Entrée est RETURN. Les suggestions, la correction et les
  majuscules automatiques du téléphone sont coupées. Le clavier du téléphone n'a pas les flèches, COPY, CTRL ni f0 à
  f9 : pour elles, réaffichez le clavier visuel (*Entrées > Afficher le clavier visuel du CPC*) ; il ne revient pas
  tout seul quand on ferme le clavier du téléphone.
- **Fichiers** : les boîtes d'ouverture sont celles d'Android (téléphone, carte SD, Google Drive...). L'émulateur
  travaille sur une copie dans son dossier, et ce que le CPC écrit (disquette modifiée, snapshot, enregistrement)
  est recopié dans le fichier choisi. Les disquettes insérées le sont à nouveau au démarrage suivant.
- **Mise en arrière-plan** (touche Accueil, appel) : le CPC se met en pause et reprend au retour.
- **Manettes** : celles du PC passent par SDL, absent d'Android ; le joystick tactile (*Entrées*) les remplace
  pour l'instant.
- Pas de *Plein écran* ni de *Voir le menu* dans *Affichage* (c'est la touche Retour), ni de choix de la sortie
  audio, ni d'ouverture du dossier des snapshots.

`tests/CapriceForever.MobileTest` compile le même code pour PC avec `MOBILE`, dans une fenêtre de la taille d'un
téléphone : il vérifie sans téléphone le plein écran, la touche Retour, les onglets en portrait et en paysage.

## Version iOS (GitHub)

Une application iOS (iPhone, iPad, iOS 15 ou plus récent) ne se compile que sur un Mac, avec Xcode : c'est GitHub
qui la fait, sur ses Mac, avec `.github/workflows/ios.yml` (comme la version macOS). *Actions > iOS > Run
workflow* : le fichier `CapriceForever-ios-<version>-nonsignee.ipa` est dans les *Artifacts* de l'exécution ; un tag
`v*` le met aussi dans la *Release* du même nom. Sur un Mac : `packaging/ios/build.sh` (SDK .NET 11, Xcode,
`dotnet workload install ios`).

Apple n'installe que des applications signées. Sans compte développeur payant, le `.ipa` est signé à son
installation, depuis un PC Windows, par Sideloadly (ou AltStore) avec un identifiant Apple : l'application dure
alors 7 jours, puis se réinstalle (réglages gardés). Avec un compte payant (un an), GitHub peut la signer lui-même :
secrets `IOS_CERTIFICATE_P12`, `IOS_CERTIFICATE_PASSWORD`, `IOS_PROVISIONING_PROFILE`. Le détail est dans
`packaging/ios/LISEZMOI.txt`.

Comme pour Android, le projet `src/CapriceForever.iOS` compile les fichiers de `CapriceForever.Desktop` avec
`MOBILE` (vue unique, fenêtres en onglets). Ce qui lui est propre :
- **Code natif** : iOS interdit le code fabriqué à l'exécution (pas de JIT) ; l'application est compilée en code
  natif (NativeAOT), l'émulation tourne à pleine vitesse. Les fichiers JSON (réglages, clavier) sont donc lus par
  du code écrit à la compilation (`AppJson.cs`, `CoreJson.cs`), sur toutes les plateformes (mêmes fichiers).
- **Son** : une file audio d'iOS (`IOSAudioOutput.cs`), entendue même avec le bouton silencieux.
- **Pas de touche Retour** : les touches ◀ et ▶ sont toujours là ; *Affichage > Voir le menu* (ou F1 au clavier
  d'un iPad) cache ou affiche aussi le menu et le clavier. Pas de *Fichier > Quitter* (une application iOS ne se
  quitte pas elle-même) : le CPC se met en pause quand l'application n'est plus au premier plan.
- **Écran** : sans barre d'état, l'écran du CPC tenu hors de l'encoche et des coins arrondis.
- **Fichiers** : ouverture par le sélecteur de l'app Fichiers (copie de travail comme sur Android). Ce que
  l'émulateur enregistre va dans le dossier Documents de l'application, visible dans l'app Fichiers (*Sur mon
  iPhone > Caprice Forever*) : la boîte « Enregistrer » d'iOS n'exporte qu'une copie, que l'émulateur ne pourrait
  plus écrire. Un `.dsk`, `.cdt`, `.sna`, `.cpr`, `.xpr`, `.cro`... touché dans l'app Fichiers s'ouvre dans l'émulateur.
- **Manettes** : pas de SDL sur iOS ; le joystick tactile les remplace. Les touches d'un clavier branché sur un iPad
  sont celles du CPC.

Le projet n'est pas dans `CapriceForever.sln` : Visual Studio sous Windows ne compile pas pour iOS sans Mac.

## Régénérer le code traduit

Prérequis : Python 3 et `pip install libclang==18.1.1`.

```
tools\regenerate.cmd            (Windows)
sh tools/regenerate.sh          (Linux)
```
