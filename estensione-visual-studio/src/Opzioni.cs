// LE IMPOSTAZIONI: Strumenti > Opzioni > Security Tools. Sono le stesse dell'estensione per VS Code.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.Shell;

namespace SecurityTools
{
    [TypeConverter(typeof(NomiMostrare))]
    public enum Mostrare { Tutte, RosseEGialle, SoloRosse }

    // Nella finestra delle opzioni si vede "Rosse e gialle" invece di "RosseEGialle"
    internal sealed class NomiMostrare : EnumConverter
    {
        private static readonly Dictionary<Mostrare, string> Nomi = new Dictionary<Mostrare, string>
        {
            [Mostrare.Tutte] = "Tutte", [Mostrare.RosseEGialle] = "Rosse e gialle", [Mostrare.SoloRosse] = "Solo rosse"
        };

        public NomiMostrare() : base(typeof(Mostrare)) { }

        public override object ConvertTo(ITypeDescriptorContext contesto, CultureInfo lingua, object valore, Type tipo)
        {
            // Solo nella finestra: quando si salva (contesto vuoto) serve il nome vero
            return contesto != null && tipo == typeof(string) && valore is Mostrare scelta && Nomi.TryGetValue(scelta, out var nome)
                ? nome : base.ConvertTo(contesto, lingua, valore, tipo);
        }

        public override object ConvertFrom(ITypeDescriptorContext contesto, CultureInfo lingua, object valore)
        {
            var trovata = Nomi.Where(voce => voce.Value.Equals(valore as string, StringComparison.OrdinalIgnoreCase)).ToList();
            return trovata.Count > 0 ? trovata[0].Key : base.ConvertFrom(contesto, lingua, valore);
        }
    }

    public sealed class Opzioni : DialogPage
    {
        private const string Controlli = "1. Controlli";
        private const string Elenco = "2. Segnalazioni";
        private const string Percorsi = "3. Programmi";

        // Avvisa quando l'utente cambia qualcosa
        public event Action Cambiate;

        [Category(Controlli), DisplayName("Controlla al salvataggio"), DefaultValue(true)]
        [Description("Controlla il file ogni volta che viene salvato.")]
        public bool ControllaAlSalvataggio { get; set; } = true;

        [Category(Controlli), DisplayName("Controlla all'apertura"), DefaultValue(false)]
        [Description("Controlla il file anche quando lo apri, la prima volta.")]
        public bool ControllaAllApertura { get; set; }

        [Category(Controlli), DisplayName("Usa le regole standard"), DefaultValue(true)]
        [Description("Oltre alle regole dell'estensione usa anche quelle standard di Opengrep per il linguaggio del file. "
            + "Serve internet: vengono scaricate le regole, il codice non viene inviato.")]
        public bool UsaRegoleStandard { get; set; } = true;

        [Category(Controlli), DisplayName("Cartelle ignorate"), DefaultValue("node_modules;lib;bin;obj;packages;roslyn;CKEditor;CKeditorDemo")]
        [Description("Cartelle da saltare nei controlli automatici e in quelli di più file (librerie di terzi, file compilati), "
            + "separate da punto e virgola. Accetta anche percorsi, per esempio js/plugins/tinymce.")]
        public string CartelleIgnorate { get; set; } = "node_modules;lib;bin;obj;packages;roslyn;CKEditor;CKeditorDemo";

        [Category(Elenco), DisplayName("Avviso a fine controllo"), DefaultValue(true)]
        [Description("Dopo un salvataggio mostra un avviso in alto se nel file ci sono segnalazioni nuove.")]
        public bool AvvisoAFineControllo { get; set; } = true;

        [Category(Elenco), DisplayName("Quali mostrare"), DefaultValue(Mostrare.Tutte)]
        [Description("Le segnalazioni meno gravi non vengono mostrate. Rosse = da guardare subito, gialle = da controllare, "
            + "blu = da verificare a mano.")]
        public Mostrare QualiMostrare { get; set; } = Mostrare.Tutte;

        [Category(Percorsi), DisplayName("Opengrep"), DefaultValue("opengrep")]
        [Description("Comando o percorso completo di Opengrep. Da cambiare solo se non viene trovato.")]
        public string PercorsoOpengrep { get; set; } = "opengrep";

        [Category(Percorsi), DisplayName("Gitleaks"), DefaultValue("gitleaks")]
        [Description("Comando o percorso completo di Gitleaks (versione 8.19 o successiva). Da cambiare solo se non viene trovato.")]
        public string PercorsoGitleaks { get; set; } = "gitleaks";

        [Category(Percorsi), DisplayName("Python"), DefaultValue("python")]
        [Description("Comando o percorso completo di Python 3. Da cambiare solo se non viene trovato.")]
        public string PercorsoPython { get; set; } = "python";

        internal string[] ElencoIgnorate => (CartelleIgnorate ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

        // Un campo svuotato vale come il comando normale
        internal Programmi Programmi => new Programmi
        {
            Opengrep = Valore(PercorsoOpengrep, "opengrep"),
            Gitleaks = Valore(PercorsoGitleaks, "gitleaks"),
            Python = Valore(PercorsoPython, "python")
        };

        private static string Valore(string scritto, string normale)
        {
            var pulito = (scritto ?? "").Trim().Trim('"');
            return pulito.Length > 0 ? pulito : normale;
        }

        public override void SaveSettingsToStorage()
        {
            base.SaveSettingsToStorage();
            Cambiate?.Invoke();
        }
    }
}
