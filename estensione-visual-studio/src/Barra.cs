// LA SCRITTA SOTTO IL FILE: parla sempre del file di quell'editor. In VS Code sta nella barra in basso;
// in Visual Studio quella barra e' di tutti e le scritte si cancellano a vicenda, quindi sta sotto il codice.

using System;
using System.Collections.Concurrent;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace SecurityTools
{
    internal enum Fase { InCorso, Finito, Superato, Errore }

    // A che punto e' il controllo di ogni file
    internal sealed class Fasi
    {
        private readonly ConcurrentDictionary<string, (Fase Fase, string Nota)> _fasi =
            new ConcurrentDictionary<string, (Fase, string)>(StringComparer.OrdinalIgnoreCase);

        public event Action Cambiate;

        // 'nota' = per esempio "poche regole", oppure il motivo dell'errore
        public void Segna(string percorso, Fase fase, string nota = "")
        {
            _fasi[percorso] = (fase, nota);
            Cambiate?.Invoke();
        }

        // Il file torna "non controllato"
        public void Togli(string percorso)
        {
            _fasi.TryRemove(percorso, out _);
            Cambiate?.Invoke();
        }

        public void Svuota()
        {
            _fasi.Clear();
            Cambiate?.Invoke();
        }

        public (Fase Fase, string Nota)? Di(string percorso)
        {
            return _fasi.TryGetValue(percorso, out var fase) ? fase : ((Fase, string)?)null;
        }
    }

    // Visual Studio chiama questa classe per ogni editor e mette la scritta in fondo
    [Export(typeof(IWpfTextViewMarginProvider))]
    [Name("SecurityTools.Barra")]
    [Order(After = PredefinedMarginNames.HorizontalScrollBarContainer)]
    [MarginContainer(PredefinedMarginNames.Bottom)]
    [ContentType("text")]
    [TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
    internal sealed class CreaBarra : IWpfTextViewMarginProvider
    {
        [Import]
        internal ITextDocumentFactoryService Documenti { get; set; }

        public IWpfTextViewMargin CreateMargin(IWpfTextViewHost editor, IWpfTextViewMargin contenitore)
        {
            return Documenti.TryGetTextDocument(editor.TextView.TextDataModel.DocumentBuffer, out var documento)
                ? new Barra(documento) : null;
        }
    }

    internal sealed class Barra : Border, IWpfTextViewMargin
    {
        private readonly ITextDocument _documento;
        private readonly CrispImage _icona = new CrispImage { Width = 16, Height = 16, Margin = new Thickness(6, 0, 4, 0) };
        private readonly TextBlock _scritta = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        private Action _alClic;

        public Barra(ITextDocument documento)
        {
            _documento = documento;
            Height = 20;
            Cursor = Cursors.Hand;
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            Grafica.SfondoIcone(this);
            _scritta.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _icona, _scritta } };
            MouseLeftButtonUp += (chi, evento) => _alClic?.Invoke();

            Stato.Archivio.Cambiato += Disegna;
            Stato.Fasi.Cambiate += Disegna;
            Disegna();
        }

        private void Disegna()
        {
            var percorso = _documento.FilePath;
            var nome = Path.GetFileName(percorso);
            var stato = Stato.Fasi.Di(percorso);
            // Segnalazioni dimenticate (file rinominato o cambiato): non si puo' piu' dire "0"
            if (stato?.Fase == Fase.Finito && !Stato.Archivio.Controllato(percorso))
            {
                stato = null;
            }
            switch (stato?.Fase)
            {
                case null:
                    Scrivi(KnownMonikers.StatusSecurityWarning, "Sicurezza: non controllato", $"{nome}: clic per controllarlo adesso",
                        () => Stato.Controllore?.ControllaFile(percorso));
                    break;
                case Fase.InCorso:
                    Scrivi(KnownMonikers.StatusRunning, "Controllo sicurezza...", nome, () => Stato.Controllore?.MostraElenco());
                    break;
                case Fase.Superato:
                    Scrivi(KnownMonikers.StatusSecurityWarning, "Sicurezza: salva per ricontrollare",
                        $"{nome} è cambiato durante il controllo", () => Stato.Controllore?.MostraElenco());
                    break;
                case Fase.Errore:
                    Scrivi(KnownMonikers.StatusWarning, "Sicurezza: controllo non riuscito",
                        $"{stato.Value.Nota}\n\nClic per aprire il registro", () => Stato.Controllore?.MostraRegistro());
                    break;
                case Fase.Finito:
                    // Le note dicono se il controllo e' stato parziale: uno "0" da solo sembrerebbe "file sicuro"
                    var visibili = Stato.Archivio.Visibili(percorso);
                    var note = string.Join(", ", new[] { stato.Value.Nota, Archivio.TestoNascoste(Stato.Archivio.QuanteNascoste(percorso)) }
                        .Where(nota => nota.Length > 0));
                    var coda = note.Length > 0 ? $" ({note})" : "";
                    Scrivi(visibili.Count == 0 ? KnownMonikers.StatusSecurityOK : Grafica.Icona(visibili.Max(voce => voce.Problema.Gravita)),
                        $"Sicurezza: {visibili.Count}{coda}", $"{nome}: {visibili.Count} segnalazioni{coda}\n\nClic per aprire l'elenco",
                        () => Stato.Controllore?.MostraElenco());
                    break;
            }
        }

        private void Scrivi(ImageMoniker icona, string testo, string spiegazione, Action alClic)
        {
            _icona.Moniker = icona;
            _scritta.Text = testo;
            ToolTip = spiegazione;
            AutomationProperties.SetName(this, testo);
            _alClic = alClic;
        }

        // Quello che Visual Studio vuole sapere di questa barra
        public FrameworkElement VisualElement => this;
        public double MarginSize => ActualHeight;
        public bool Enabled => true;
        public ITextViewMargin GetTextViewMargin(string nome) => nome == "SecurityTools.Barra" ? this : null;

        public void Dispose()
        {
            Stato.Archivio.Cambiato -= Disegna;
            Stato.Fasi.Cambiate -= Disegna;
        }
    }
}
