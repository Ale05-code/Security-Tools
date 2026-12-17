// LE SOTTOLINEATURE NEL CODICE e i segni nella barra di scorrimento: rosso, giallo o blu secondo la gravita'.

using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Windows.Media;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Adornments;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;

namespace SecurityTools
{
    // I TRE COLORI. Si possono cambiare in Strumenti > Opzioni > Ambiente > Tipi di carattere e colori

    internal static class Colori
    {
        public const string Rosso = "SecurityTools.Rosso";
        public const string Giallo = "SecurityTools.Giallo";
        public const string Blu = "SecurityTools.Blu";

        [Export, Name(Rosso)]
        internal static ErrorTypeDefinition TipoRosso = null;

        [Export, Name(Giallo)]
        internal static ErrorTypeDefinition TipoGiallo = null;

        [Export, Name(Blu)]
        internal static ErrorTypeDefinition TipoBlu = null;

        public static string Di(Gravita gravita)
        {
            return gravita == Gravita.ERROR ? Rosso : gravita == Gravita.WARNING ? Giallo : Blu;
        }
    }

    [Export(typeof(EditorFormatDefinition)), Name(Colori.Rosso), UserVisible(true), Order(After = Priority.High)]
    internal sealed class FormatoRosso : EditorFormatDefinition
    {
        public FormatoRosso()
        {
            DisplayName = "Security Tools: da guardare subito";
            ForegroundColor = Color.FromRgb(0xF1, 0x4C, 0x4C);
            BackgroundCustomizable = false;
        }
    }

    [Export(typeof(EditorFormatDefinition)), Name(Colori.Giallo), UserVisible(true), Order(After = Priority.High)]
    internal sealed class FormatoGiallo : EditorFormatDefinition
    {
        public FormatoGiallo()
        {
            DisplayName = "Security Tools: da controllare";
            ForegroundColor = Color.FromRgb(0xCC, 0xA7, 0x00);
            BackgroundCustomizable = false;
        }
    }

    [Export(typeof(EditorFormatDefinition)), Name(Colori.Blu), UserVisible(true), Order(After = Priority.High)]
    internal sealed class FormatoBlu : EditorFormatDefinition
    {
        public FormatoBlu()
        {
            DisplayName = "Security Tools: da verificare a mano";
            ForegroundColor = Color.FromRgb(0x37, 0x94, 0xFF);
            BackgroundCustomizable = false;
        }
    }

    // Visual Studio chiede qui chi disegna le sottolineature di un testo
    [Export(typeof(ITaggerProvider))]
    [ContentType("text")]
    [TagType(typeof(IErrorTag))]
    [TagType(typeof(OverviewMarkTag))]
    internal sealed class CreaSottolineature : ITaggerProvider
    {
        [Import]
        internal ITextDocumentFactoryService Documenti { get; set; }

        public ITagger<T> CreateTagger<T>(ITextBuffer testo) where T : ITag
        {
            // Solo per il testo vero di un file, non per i pezzi in cui Visual Studio divide le pagine .aspx
            return Documenti.TryGetTextDocument(testo, out var documento)
                ? Sottolineature.Di(testo, documento) as ITagger<T>
                : null;
        }
    }

    // Le sottolineature di un file aperto
    internal sealed class Sottolineature : ITagger<IErrorTag>, ITagger<OverviewMarkTag>
    {
        private readonly ITextBuffer _testo;
        private readonly ITextDocument _documento;

        // Dove si trova ogni segnalazione. ITrackingSpan si sposta da solo quando si aggiungono righe sopra.
        // La lista non si modifica mai, si sostituisce: la lampadina puo' leggerla mentre si scrive
        private IReadOnlyList<(Segnalazione Segnalazione, ITrackingSpan Zona)> _zone = new (Segnalazione, ITrackingSpan)[0];

        public event EventHandler<SnapshotSpanEventArgs> TagsChanged;

        public static Sottolineature Di(ITextBuffer testo, ITextDocument documento)
        {
            return testo.Properties.GetOrCreateSingletonProperty(() => new Sottolineature(testo, documento));
        }

        private Sottolineature(ITextBuffer testo, ITextDocument documento)
        {
            _testo = testo;
            _documento = documento;
            Aggiorna();

            // Riferimento "debole": chiuso il file questo oggetto deve poter sparire, anche se l'archivio resta
            var debole = new WeakReference<Sottolineature>(this);
            void QuandoCambia()
            {
                if (debole.TryGetTarget(out var ancora))
                {
                    ancora.Aggiorna();
                }
                else
                {
                    Stato.Archivio.Cambiato -= QuandoCambia;
                }
            }
            Stato.Archivio.Cambiato += QuandoCambia;
        }

        // L'archivio e' cambiato: si rifanno le zone. Se intanto il testo e' stato modificato, per le segnalazioni
        // gia' disegnate si tiene la posizione di prima, che si e' spostata insieme al codice
        private void Aggiorna()
        {
            var tutte = Stato.Archivio.Tutte(_documento.FilePath);
            if (tutte.Count == 0 && _zone.Count == 0)
            {
                return;
            }
            var vecchie = _zone.ToDictionary(voce => voce.Segnalazione, voce => voce.Zona);
            var foto = _testo.CurrentSnapshot;
            Righe righe = null;
            if (tutte.Any(voce => !vecchie.ContainsKey(voce)))
            {
                var testo = foto.GetText();
                righe = Stato.Archivio.Aggiornato(_documento.FilePath, testo) ? new Righe(testo) : null;
            }

            var nuove = new List<(Segnalazione, ITrackingSpan)>();
            foreach (var voce in tutte)
            {
                if (vecchie.TryGetValue(voce, out var zona))
                {
                    nuove.Add((voce, zona));
                }
                else if (righe != null)
                {
                    var (inizio, lunghezza) = righe.Zona(voce.Problema);
                    nuove.Add((voce, foto.CreateTrackingSpan(inizio, lunghezza, SpanTrackingMode.EdgeExclusive)));
                }
            }
            _zone = nuove;
            TagsChanged?.Invoke(this, new SnapshotSpanEventArgs(new SnapshotSpan(foto, 0, foto.Length)));
        }

        // Le segnalazioni visibili che toccano una zona, con la loro posizione di adesso
        public IEnumerable<(Segnalazione Segnalazione, SnapshotSpan Zona)> In(SnapshotSpan zona)
        {
            var zone = _zone;
            if (zone.Count == 0)
            {
                yield break;
            }
            var visibili = new HashSet<Segnalazione>(Stato.Archivio.Visibili(_documento.FilePath));
            foreach (var (segnalazione, posizione) in zone.Where(voce => visibili.Contains(voce.Segnalazione)))
            {
                var adesso = posizione.GetSpan(zona.Snapshot);
                if (adesso.Length > 0 && adesso.IntersectsWith(zona))
                {
                    yield return (segnalazione, adesso);
                }
            }
        }

        private IEnumerable<(Segnalazione Segnalazione, SnapshotSpan Zona)> In(NormalizedSnapshotSpanCollection zone)
        {
            return zone.Count == 0 ? Enumerable.Empty<(Segnalazione, SnapshotSpan)>()
                : In(new SnapshotSpan(zone[0].Start, zone[zone.Count - 1].End));
        }

        // La riga ondulata, con il messaggio che compare passandoci sopra
        IEnumerable<ITagSpan<IErrorTag>> ITagger<IErrorTag>.GetTags(NormalizedSnapshotSpanCollection zone)
        {
            return In(zone).Select(voce => new TagSpan<IErrorTag>(voce.Zona, new ErrorTag(
                Colori.Di(voce.Segnalazione.Problema.Gravita),
                $"{voce.Segnalazione.Problema.Messaggio}\nSecurity Tools ({voce.Segnalazione.Problema.Regola})")));
        }

        // Il segno colorato nella barra di scorrimento
        IEnumerable<ITagSpan<OverviewMarkTag>> ITagger<OverviewMarkTag>.GetTags(NormalizedSnapshotSpanCollection zone)
        {
            return In(zone).Select(voce => new TagSpan<OverviewMarkTag>(voce.Zona,
                new OverviewMarkTag(Colori.Di(voce.Segnalazione.Problema.Gravita))));
        }
    }
}
