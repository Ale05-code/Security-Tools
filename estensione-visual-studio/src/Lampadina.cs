// LA LAMPADINA accanto a una riga sottolineata (Ctrl+.): "Come si corregge" e "Ignora".

using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace SecurityTools
{
    [Export(typeof(ISuggestedActionsSourceProvider))]
    [Name("Security Tools")]
    [ContentType("text")]
    internal sealed class Lampadina : ISuggestedActionsSourceProvider
    {
        [Import]
        internal ITextDocumentFactoryService Documenti { get; set; }

        public ISuggestedActionsSource CreateSuggestedActionsSource(ITextView editor, ITextBuffer testo)
        {
            return testo != null && Documenti.TryGetTextDocument(testo, out var documento)
                ? new Azioni(Sottolineature.Di(testo, documento), documento) : null;
        }

        // Dice quali azioni ci sono nel punto in cui sta il cursore
        private sealed class Azioni : ISuggestedActionsSource
        {
            private readonly Sottolineature _sottolineature;
            private readonly ITextDocument _documento;

            public Azioni(Sottolineature sottolineature, ITextDocument documento)
            {
                _sottolineature = sottolineature;
                _documento = documento;
                _sottolineature.TagsChanged += QuandoCambia;
            }

            public event EventHandler<EventArgs> SuggestedActionsChanged;

            private void QuandoCambia(object chi, SnapshotSpanEventArgs evento) => SuggestedActionsChanged?.Invoke(this, EventArgs.Empty);

            // Vale tutta la riga, non solo il pezzo sottolineato
            private static SnapshotSpan RigaIntera(SnapshotSpan zona)
            {
                return new SnapshotSpan(zona.Start.GetContainingLine().Start, zona.End.GetContainingLine().End);
            }

            public Task<bool> HasSuggestedActionsAsync(ISuggestedActionCategorySet categorie, SnapshotSpan zona, CancellationToken segnale)
            {
                return Task.FromResult(_sottolineature.In(RigaIntera(zona)).Any());
            }

            public IEnumerable<SuggestedActionSet> GetSuggestedActions(ISuggestedActionCategorySet categorie, SnapshotSpan zona, CancellationToken segnale)
            {
                var aggiornato = Stato.Archivio.Aggiornato(_documento.FilePath, zona.Snapshot.GetText());
                foreach (var (segnalazione, posizione) in _sottolineature.In(RigaIntera(zona)))
                {
                    // Se sulla riga ci sono piu' segnalazioni, il nome della regola dice di quale si parla
                    var regola = $" ({segnalazione.Problema.Regola})";
                    var azioni = new List<ISuggestedAction>
                    {
                        new Azione("Sicurezza: come si corregge" + regola, KnownMonikers.StatusHelp,
                            () => Stato.Controllore?.ComeSiCorregge(segnalazione))
                    };
                    // "Ignora" solo se il testo e' quello controllato: altrimenti si rischia di ignorare la riga sbagliata
                    if (aggiornato)
                    {
                        azioni.Add(new Azione("Sicurezza: ignora questa segnalazione" + regola, KnownMonikers.CloakOrHide,
                            () => Stato.Controllore?.Ignora(segnalazione)));
                    }
                    yield return new SuggestedActionSet(PredefinedSuggestedActionCategoryNames.CodeFix, azioni, "Security Tools",
                        SuggestedActionSetPriority.Medium, posizione.Span);
                }
            }

            public bool TryGetTelemetryId(out Guid codice)
            {
                codice = Guid.Empty;
                return false;
            }

            public void Dispose() => _sottolineature.TagsChanged -= QuandoCambia;
        }

        // Una voce del menu della lampadina
        private sealed class Azione : ISuggestedAction
        {
            private readonly Action _fai;

            public Azione(string testo, ImageMoniker icona, Action fai)
            {
                DisplayText = testo;
                IconMoniker = icona;
                _fai = fai;
            }

            public string DisplayText { get; }
            public ImageMoniker IconMoniker { get; }
            public string IconAutomationText => null;
            public string InputGestureText => null;
            public bool HasActionSets => false;
            public bool HasPreview => false;

            public Task<IEnumerable<SuggestedActionSet>> GetActionSetsAsync(CancellationToken segnale) =>
                Task.FromResult(Enumerable.Empty<SuggestedActionSet>());

            public Task<object> GetPreviewAsync(CancellationToken segnale) => Task.FromResult<object>(null);

            public void Invoke(CancellationToken segnale) => _fai();

            public bool TryGetTelemetryId(out Guid codice)
            {
                codice = Guid.Empty;
                return false;
            }

            public void Dispose() { }
        }
    }
}
