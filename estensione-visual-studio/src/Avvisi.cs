// GLI AVVISI: la striscia gialla in alto di Visual Studio, con i pulsanti. In VS Code stanno in basso a destra.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace SecurityTools
{
    internal sealed class Avvisi
    {
        // Dopo quanto spariscono da soli quelli che non chiedono di fare qualcosa
        private static readonly TimeSpan Durata = TimeSpan.FromSeconds(12);

        private readonly AsyncPackage _pacchetto;

        // Un avviso nuovo sostituisce quello vecchio: cosi' non si accumulano strisce sopra il codice
        private Avviso _aperto;

        public Avvisi(AsyncPackage pacchetto)
        {
            _pacchetto = pacchetto;
        }

        // Mostra l'avviso. Restituisce il pulsante premuto, oppure null se l'avviso si chiude da solo o con la X.
        // 'resta' = true se deve restare finche' l'utente non risponde
        public async Task<string> MostraAsync(ImageMoniker icona, string testo, bool resta, params string[] pulsanti)
        {
            await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
            _aperto?.Chiudi();
            _aperto = null;

            // PASSO 1 - Dove si mettono gli avvisi nella finestra principale
            var finestra = await _pacchetto.GetServiceAsync(typeof(SVsShell)) as IVsShell;
            var fabbrica = await _pacchetto.GetServiceAsync(typeof(SVsInfoBarUIFactory)) as IVsInfoBarUIFactory;
            if (finestra == null || fabbrica == null
                || ErrorHandler.Failed(finestra.GetProperty((int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost, out var posto))
                || !(posto is IVsInfoBarHost contenitore))
            {
                return null;
            }

            // PASSO 2 - Si mostra e si aspetta la risposta
            var modello = new InfoBarModel(new[] { new InfoBarTextSpan(testo) },
                pulsanti.Select(pulsante => new InfoBarHyperlink(pulsante, pulsante)).ToArray(), icona, true);
            var avviso = new Avviso(fabbrica.CreateInfoBar(modello));
            _aperto = avviso;
            contenitore.AddInfoBar(avviso.Striscia);
            if (!resta)
            {
                _pacchetto.JoinableTaskFactory.RunAsync(async () =>
                {
                    await Task.Delay(Durata, _pacchetto.DisposalToken);
                    await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
                    avviso.Chiudi();
                }).FileAndForget("SecurityTools/avvisi");
            }
#pragma warning disable VSTHRD003    // la risposta arriva da un clic, non da un altro lavoro in corso: non si puo' bloccare
            // Con un avviso ancora aperto Visual Studio deve potersi chiudere: DisposalToken interrompe l'attesa
            return await avviso.Risposta.WithCancellation(_pacchetto.DisposalToken);
#pragma warning restore VSTHRD003
        }

        // Una striscia aperta: si segna cosa ha premuto l'utente
        private sealed class Avviso : IVsInfoBarUIEvents
        {
            private readonly TaskCompletionSource<string> _risposta =
                new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly uint _iscrizione;
            private bool _chiuso;

            public IVsInfoBarUIElement Striscia { get; }
            public Task<string> Risposta => _risposta.Task;

            public Avviso(IVsInfoBarUIElement striscia)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Striscia = striscia;
                striscia.Advise(this, out _iscrizione);
            }

            public void OnActionItemClicked(IVsInfoBarUIElement striscia, IVsInfoBarActionItem pulsante)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                _risposta.TrySetResult(pulsante.Text);
                Chiudi();
            }

            public void OnClosed(IVsInfoBarUIElement striscia)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (!_chiuso)
                {
                    _chiuso = true;
                    striscia.Unadvise(_iscrizione);
                }
                _risposta.TrySetResult(null);
            }

            public void Chiudi()
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (!_chiuso)
                {
                    Striscia.Close();
                }
            }
        }
    }
}
