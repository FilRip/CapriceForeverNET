// Text of the Instructions window of Cheats > Scripts: the documentation of the scripts of Caprice Forever
// (list of the commands), in French, with the commands found in its sources (TFormCheatScripts.cpp) as well.
namespace CapriceForever.Desktop.Scripts;

public static class ScriptInstructions
{
    public const string Text =
@"SCRIPTS — les instructions reconnues
====================================

Une commande par ligne, en minuscules ou majuscules. « ; » commence un commentaire
(sauf dans autotype, qui prend tout jusqu'à la fin de la ligne). Une ligne « :nom »
donne l'étiquette « nom » à la commande qui suit : c'est la cible des branchements.
Le script s'exécute au rythme du CPC : une étape par image (50 par seconde) ; les
commandes immédiates s'enchaînent dans la même image, wait, autotypeandwait et
pause attendent.
Nombres : en décimal, ou en hexadécimal avec & (&BF00).
Fichiers : chemin complet, ou nom seul cherché à côté du script, puis à côté des
disquettes et de la cassette insérées.


Frappe automatique
------------------
autotype=XXX
autotypeandwait=XXX
    Tape le texte XXX (jusqu'à la fin de la ligne) au clavier du CPC.
    autotypeandwait attend la fin de la frappe pour passer à la suite.
    \n dans le texte = touche RETURN (ajout de cette version).


Tester un octet de la RAM et sauter à une étiquette s'il est différent
----------------------------------------------------------------------
diff=XXXX,YY,ZZ:etiquette
    XXXX l'adresse, YY la valeur, ZZ le masque : saute si (octet AND ZZ) <> YY.

Tester un octet de la RAM et sauter à une étiquette s'il est égal
-----------------------------------------------------------------
equal=XXXX,YY,ZZ:etiquette
    Saute si (octet AND ZZ) = YY.


Copier un fichier de A vers B
-----------------------------
copyfile=NOMFICH.EXT
    Copie un fichier AMSDOS de la disquette du lecteur A sur celle du lecteur B.


Disquettes
----------
drivea=fichier        Insère une disquette dans le lecteur A.
driveb=fichier        Insère une disquette dans le lecteur B.
ejecta                Éjecte la disquette du lecteur A.
ejectb                Éjecte la disquette du lecteur B.
flipsides             Retourne la disquette du lecteur A (l'autre face).
swapdrives            Inverse les disquettes des lecteurs A et B.
savedrivea            Enregistre la disquette A (avec ce que le CPC y a écrit) dans son
savedriveb            fichier ; savedrivea=fichier l'enregistre sous un autre nom (et la
                      disquette devient celle de ce fichier). Ajout de cette version :
                      drivea= / driveb= remplacent la disquette sans l'enregistrer,
                      il faut donc faire savedrivea avant pour garder ses modifications.
drivea_wp=0|1         Protection en écriture de la disquette A (1 = protégée).
driveb_wp=0|1         Protection en écriture de la disquette B.
drivemotor=on|off:etiquette
                      Saute si le moteur du lecteur est dans cet état.
sectorflagsa=C,H,R,N:ST1,ST2
                      Donne les octets d'état ST1 et ST2 (erreurs lues par le
                      contrôleur) aux secteurs d'ID C H R N de la disquette A, sur
                      toutes les pistes (pour les protections).
creatediskdata=fichier
                      Crée une disquette vierge au format DATA et l'insère en A.


Sauter à une étiquette
----------------------
goto etiquette        Continue à l'étiquette, sans condition (ajout de cette version ;
                      goto=etiquette est accepté aussi).


Fin du script
-------------
end                   Termine le script.

Quitter l'émulateur
-------------------
exit=XX               Quitte l'émulateur avec le code de retour XX.


Vitesse
-------
fullspeed             Vitesse maximale.
realspeed             Vitesse réelle (100 %).
customspeed=XX        Vitesse de XX % (de 5 à 1000).


Clavier
-------
keydown=XX            Appuie sur une touche (numéro de touche du CPC : ligne x 8 + bit,
                      comme dans le manuel : 18 = RETURN, 47 = ESPACE, 21 = SHIFT...).
keyup=XX              Relâche une touche ; keyup=all relâche toutes les touches.
cpckeypressed=XX,etiquette
                      Saute si la touche XX n'est PAS appuyée.
pressedkeyscount=N,etiquette
                      Saute si le nombre de touches appuyées est différent de N.
keyshiftpressed=0|1,etiquette
keyctrlpressed=0|1,etiquette
                      Saute si SHIFT (ou CTRL) n'est pas dans l'état donné.
winkeydown=VK,MOD
winkeyup=VK,MOD       Appuie / relâche une touche du PC, comme au clavier (avec la
                      disposition des touches et les raccourcis de l'émulateur).
                      VK : code de touche virtuelle de Windows (0x41 = A, 0x0D =
                      Entrée, 0x20 = Espace, 0x70 = F1...) ; MOD (facultatif) :
                      1 = Shift, 2 = Ctrl, 4 = Alt, additionnés.


Multiface 2
-----------
mf2reset              Bouton RESET du Multiface 2.
mf2stop               Bouton STOP du Multiface 2.


Pause
-----
pause                 Met l'émulateur en pause ; le script attend qu'il reparte.


Mémoire
-------
poke=XXXX,YY          Écrit l'octet YY à l'adresse XXXX.


Réinitialiser
-------------
reset                 Réinitialise le CPC.


Captures d'écran
----------------
screenshot=fichier          Enregistre l'écran (384 x 272, PNG ; BMP si .bmp).
screenshotmode2=fichier     Enregistre l'écran en résolution mode 2 (768 x 544).
noscreenshot                Les commandes screenshot suivantes sont ignorées.
screendiff=fichier:etiquette
screendiffmode2=fichier:etiquette
                            Compare l'écran avec l'image du fichier et saute à
                            l'étiquette s'il est différent.


Cassette
--------
tape=fichier          Insère une cassette.
tapeplay              Lecture (PLAY).
tapestop              Stop.
tapecounter=XXX       Place la cassette au compteur XXX (3 secondes par unité).
taperecord=fichier    Crée une cassette vierge (WAV) et appuie sur REC.
tapemotor=on|off:etiquette
                      Saute si le moteur de la cassette est dans cet état.
tape2wav=fichier
tape2csw=fichier
tape2ppi=fichier      Convertit la cassette insérée en WAV (8 bits, 44 100 Hz),
                      CSW ou PPI (un octet par échantillon).
notape                Débranche le port cassette.


Snapshots
---------
loadsna=fichier       Charge un snapshot.
savesna=fichier       Enregistre un snapshot.


Machine et son
--------------
loadprofile=nom       Change de machine : un modèle intégré (« CPC 464 UK »...) ou un
                      profil .ini du dossier des profils.
audiovolume=XX        Volume du son, de 0 à 300 % (100 = normal).
resumescriptatreset   Un reset fait par l'utilisateur (menu, F5) n'arrête plus le
                      script (sans cette commande, il l'arrête, comme l'original).


Souris
------
mouse=lightpen|magnum|gunstick|westphaser|none
                      Souris comme crayon optique / pistolet (ou souris Symbiface).
mousepos=X,Y          Place la souris.
mousedown=X,Y         Bouton gauche appuyé à cet endroit.
mouseup=X,Y           Bouton gauche relâché.
                      X de 0 à 767, Y de 0 à 271 : pixels de l'écran du CPC
                      (largeur du mode 2, une ligne par pixel).


Divers
------
refreshdisplay        Sans effet ici (l'écran se rafraîchit tout seul).
noprinter             Débranche l'imprimante.
wait=XX               Attend XX millisecondes (par pas de 20 ms, une image du CPC).


Exemple
-------
; lance le jeu de la disquette, attend qu'il ait fini de charger, puis appuie sur ESPACE
drivea=jeu.dsk
reset
wait=2000
autotypeandwait=run""disc\n
wait=1000
:charge                 ; tant que le lecteur tourne, on attend
wait=200
drivemotor=on:charge
keydown=47
wait=100
keyup=47
end
";
}
