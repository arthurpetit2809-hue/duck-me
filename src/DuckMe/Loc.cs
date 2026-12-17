using System.Collections.Generic;
using System.ComponentModel;

namespace DuckMe
{
    /// <summary>Traductions FR / EN. Dans le XAML : {Binding [Cle], Source={x:Static local:Loc.I}}</summary>
    public sealed class Loc : INotifyPropertyChanged
    {
        public static readonly Loc I = new Loc();
        public event PropertyChangedEventHandler PropertyChanged;

        public string Lang { get; private set; } = "fr";

        public void SetLang(string lang)
        {
            Lang = lang == "en" ? "en" : "fr";
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Lang)));
        }

        public string this[string key] => T(key);

        public static string T(string key)
        {
            if (D.TryGetValue(key, out var v)) return I.Lang == "en" ? v.en : v.fr;
            return key;
        }

        static readonly Dictionary<string, (string fr, string en)> D = new()
        {
            ["RefTitle"] = ("Se référer au son de :", "Follow the sound of:"),
            ["DuckTitle"] = ("Ducker la sortie son de :", "Duck the sound of:"),
            ["SelOnly"] = ("Des programmes suivants :", "The following programs:"),
            ["SelExcept"] = ("Tous les programmes sauf :", "All programs except:"),
            ["Thresh"] = ("Thresh", "Thresh"),
            ["Int"] = ("Int", "Int"),
            ["Ext"] = ("Ext", "Ext"),
            ["GR"] = ("GR", "GR"),
            ["Out"] = ("Out", "Out"),
            ["Ratio"] = ("Ratio", "Ratio"),
            ["Attack"] = ("Attack", "Attack"),
            ["Release"] = ("Release", "Release"),
            ["Resume"] = ("Reprise", "Resume"),
            ["Mute"] = ("MUTE", "MUTE"),
            ["ModeDuck"] = ("Ducking", "Ducking"),
            ["ModePause"] = ("Pause / Play", "Pause / Play"),
            ["On"] = ("Activé", "On"),
            ["Off"] = ("Désactivé", "Off"),
            ["Preset"] = ("Preset", "Preset"),
            ["Save"] = ("Enregistrer", "Save"),
            ["New"] = ("Nouveau", "New"),
            ["Rename"] = ("Renommer", "Rename"),
            ["Delete"] = ("Supprimer", "Delete"),
            ["DefaultPreset"] = ("Par défaut", "Default"),
            ["PresetNamePrompt"] = ("Nom du preset :", "Preset name:"),
            ["ConfirmDelete"] = ("Supprimer le preset « {0} » ?", "Delete preset \"{0}\"?"),
            ["NameTaken"] = ("Ce nom existe déjà.", "This name already exists."),
            ["LastPreset"] = ("Il faut garder au moins un preset.", "You need at least one preset."),
            ["StartWithWindows"] = ("Lancer avec Windows", "Start with Windows"),
            ["Ok"] = ("OK", "OK"),
            ["Cancel"] = ("Annuler", "Cancel"),
            ["Yes"] = ("Oui", "Yes"),
            ["No"] = ("Non", "No"),
            ["PickTitle"] = ("Ajouter un programme", "Add a program"),
            ["Search"] = ("Rechercher…", "Search…"),
            ["Browse"] = ("Parcourir…", "Browse…"),
            ["Add"] = ("Ajouter", "Add"),
            ["Playing"] = ("♪ son en cours", "♪ playing"),
            ["Running"] = ("ouvert", "running"),
            ["Loading"] = ("Chargement…", "Loading…"),
            ["SystemSounds"] = ("Sons système", "System sounds"),
            ["TrayOpen"] = ("Ouvrir Duck Me", "Open Duck Me"),
            ["TrayEnabled"] = ("Activé", "Enabled"),
            ["TrayPresets"] = ("Presets", "Presets"),
            ["TrayQuit"] = ("Quitter", "Quit"),
            ["TrayHint"] = ("Duck Me continue de tourner en arrière-plan. Clique sur l'icône pour le rouvrir.", "Duck Me keeps running in the background. Click the icon to reopen it."),
            ["UpdateAvailable"] = ("Mise à jour {0} disponible", "Update {0} available"),
            ["UpdateNow"] = ("Mettre à jour", "Update now"),
            ["Updating"] = ("Téléchargement… {0} %", "Downloading… {0}%"),
            ["UpdateFailed"] = ("La mise à jour a échoué.", "Update failed."),
            ["Version"] = ("Version {0}", "Version {0}"),
            ["Remove"] = ("Retirer", "Remove"),

            ["TipAdd"] = ("Ajouter un programme", "Add a program"),
            ["TipRefMode"] = ("Choisis si le son de référence vient des programmes listés, ou de tous les programmes sauf ceux listés.",
                              "Choose whether the reference sound comes from the listed programs, or from every program except those."),
            ["TipDuckMode"] = ("Choisis quels programmes vont baisser : ceux listés, ou tous sauf ceux listés. Les programmes de référence ne sont jamais duckés.",
                               "Choose which programs get ducked: the listed ones, or all except those. Reference programs are never ducked."),
            ["TipThreshInt"] = ("Seuil de déclenchement.\nDès que le son des programmes de gauche dépasse cette ligne, les programmes de droite baissent.\n\nGlisser : régler · Shift : précis · Molette · Double-clic : réinitialiser",
                                "Trigger threshold.\nAs soon as the left programs go above this line, the right programs get ducked.\n\nDrag: adjust · Shift: fine · Wheel · Double-click: reset"),
            ["TipThreshExt"] = ("Seuil de protection (case cochée).\nUn programme n'est baissé que si son propre son dépasse cette ligne : les sons plus doux (zone bleue) ne sont jamais touchés.\n\nGlisser : régler · Shift : précis · Molette · Double-clic : réinitialiser",
                                "Protection threshold (box checked).\nA program is only ducked if its own sound goes above this line: softer sounds (blue zone) are never touched.\n\nDrag: adjust · Shift: fine · Wheel · Double-click: reset"),
            ["TipExtCheck"] = ("Activer le seuil de protection Ext", "Enable the Ext protection threshold"),
            ["TipGr"] = ("Réduction de gain appliquée en ce moment aux programmes duckés.", "Gain reduction currently applied to the ducked programs."),
            ["TipOut"] = ("Son des programmes duckés, après réduction.", "Sound of the ducked programs, after reduction."),
            ["TipRatio"] = ("Intensité de la réduction.\n50 % : 1 dB au-dessus du seuil = 1 dB de réduction.\n100 % : coupure totale dès que le seuil est franchi.\n\nShift : précis · Double-clic : réinitialiser",
                            "Reduction strength.\n50%: 1 dB above threshold = 1 dB of reduction.\n100%: full mute as soon as the threshold is crossed.\n\nShift: fine · Double-click: reset"),
            ["TipAttackPause"] = ("Temps pendant lequel le son de référence doit dépasser le seuil avant de mettre en pause.", "How long the reference must stay above the threshold before pausing."),
            ["TipResume"] = ("Temps de silence avant de relancer la lecture.", "Silence time before playback resumes."),
            ["TipMode"] = ("Ducking : les programmes baissent comme avec un compresseur sidechain.\nPause / Play : ils se mettent en pause, puis reprennent après un temps de silence.",
                           "Ducking: programs go down like with a sidechain compressor.\nPause / Play: they pause, then resume after some silence."),
            ["TipPower"] = ("Activer / désactiver Duck Me", "Enable / disable Duck Me"),
            ["TipLang"] = ("Langue", "Language"),
            ["AudioInput"] = ("🎤 entrée audio (micro)", "🎤 audio input (mic)"),
            ["Mic"] = ("Mic", "Mic"),
            ["TipThreshMic"] = ("Seuil du micro.\nDès que ton micro dépasse cette ligne, les programmes de droite baissent (en plus des programmes de référence : l'un OU l'autre suffit).\n\nGlisser : régler · Shift : précis · Molette · Double-clic : réinitialiser",
                                "Mic threshold.\nAs soon as your mic goes above this line, the right programs get ducked (on top of the reference programs: either one is enough).\n\nDrag: adjust · Shift: fine · Wheel · Double-click: reset"),
            ["TipCurve"] = ("Forme de la courbe (niveau de la musique pendant la durée réglée).\nGlisser vers le haut / le bas pour la courber, comme Alt+glisser dans Ableton.\nShift : précis · Double-clic : ligne droite",
                            "Curve shape (music level over the set time).\nDrag up / down to bend it, like Alt+drag in Ableton.\nShift: fine · Double-click: straight line"),
            ["TipAttack"] = ("Durée de la descente du son (20 ms à 10 s).", "How long the sound takes to go down (20 ms to 10 s)."),
            ["TipRelease"] = ("Durée de la remontée du son (20 ms à 10 s).", "How long the sound takes to come back (20 ms to 10 s)."),
            ["GrMax"] = ("max −{0} dB", "max −{0} dB"),
            ["TipGrLimit"] = ("Limite de réduction : quels que soient le Ratio, l'Attack, le Release et les seuils, le son ne descend jamais plus bas que ce curseur.\nTout en bas = pas de limite.\n\nGlisser : régler · Shift : précis · Molette · Double-clic : pas de limite",
                              "Reduction limit: whatever the Ratio, Attack, Release and thresholds, the sound never goes lower than this cursor.\nAll the way down = no limit.\n\nDrag: adjust · Shift: fine · Wheel · Double-click: no limit"),
            ["TipSources"] = ("Programmes de référence qui sortent du son en ce moment.", "Reference programs currently playing sound."),
            ["TipLocked"] = ("{0}\nSource de référence : jamais duckée (se gère à gauche).", "{0}\nReference source: never ducked (managed on the left)."),
            ["CheckUpdate"] = ("Rechercher une mise à jour", "Check for updates"),
        };
    }
}
