# Duck Me 🦆

**Duck Me** baisse automatiquement le son des autres applis Windows (Spotify, navigateur, Discord…) dès que tes logiciels de travail (Ableton Live, DaVinci Resolve…) jouent du son, comme un compresseur sidechain branché sur toute la machine.

## Installation

1. Va dans [Releases](https://github.com/arthurpetit2809-hue/duck-me/releases/latest).
2. Télécharge **`DuckMe-win-Setup.exe`** et lance-le.
3. Duck Me démarre, et se lancera ensuite tout seul avec Windows (icône de canard dans la zone de notification).

Les mises à jour sont vérifiées à chaque démarrage : un bandeau te propose de les installer en un clic.

## Utilisation

- **À gauche, « Se référer au son de »** : les programmes qui déclenchent le ducking (par défaut Ableton Live et DaVinci Resolve).
- **À droite, « Ducker la sortie son de »** : les programmes qui baissent (par défaut, tous sauf ceux de gauche).
- **Thresh Int** : dès que le son de référence dépasse ce seuil, le ducking s'active.
- **Thresh Ext** (case à cocher) : un programme n'est baissé que si son propre son dépasse ce seuil. La zone bleue est protégée.
- **Ratio** : 50 % donne 1 dB de réduction par dB au-dessus du seuil, 100 % coupe complètement.
- **Attack / Release** : de 20 ms à 10 s.
- **Mode Pause / Play** : au lieu de baisser le son, Duck Me met en pause les lecteurs, puis relance la lecture après un temps de silence réglable.
- **Presets** : enregistrer, nouveau, renommer, supprimer.
- Glisser pour régler, **Shift** pour un réglage fin, **double-clic** pour revenir à la valeur par défaut.

> ⚠️ Duck Me agit sur le volume de chaque application (comme le mélangeur de volume Windows). Il ne voit donc pas le son d'Ableton en mode **ASIO** : utilise le driver MME/DirectX ou WASAPI partagé.

## Développement

- C# / .NET 10 / WPF, audio via NAudio (WASAPI), mises à jour via Velopack.
- `ATELIER.bat` : petit outil local qui compile, lance et empaquette le logiciel.
