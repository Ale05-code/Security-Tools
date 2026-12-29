// PUNTO DI PARTENZA DELL'ESTENSIONE: collega Visual Studio (menu, salvataggio, soluzione aperta) alle altre parti.
//
//   Controllore.cs      fa partire i controlli              Elenco.cs          i pannelli con le segnalazioni
//   Controllo.cs        il controllo con Opengrep            Dettagli.cs        "Come si corregge"
//   Programma.cs        lancio dei programmi esterni        Sottolineature.cs  le righe colorate nel codice
//   Archivio.cs         cosa e' stato trovato               Lampadina.cs       le azioni accanto alla riga
//   Raccolta.cs         quali file controllare              Barra.cs           la scritta sotto il file
//   Schede.cs           i testi delle spiegazioni           Avvisi.cs          la striscia in alto
//   Installazione.cs    verifica dei programmi              ElencoErrori.cs    l'Elenco errori di Visual Studio
//   Opzioni.cs          le impostazioni                     Progetto.cs        cosa e' aperto in Visual Studio

using System;
using System.ComponentModel.Design;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using EventiSoluzione = Microsoft.VisualStudio.Shell.Events.SolutionEvents;

namespace SecurityTools
{
    // Queste righe dicono a Visual Studio cosa contiene l'estensione: menu, finestre e impostazioni.
    // ShellInitialized + BackgroundLoad = si accende da sola all'avvio, ma senza rallentarlo
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [Guid(Comandi.Pacchetto)]
    [InstalledProductRegistration("Security Tools", "Segnala vulnerabilità e password nel codice mentre lo scrivi", "0.5.0")]
    [ProvideAutoLoad(VSConstants.UICONTEXT.ShellInitialized_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideOptionPage(typeof(Opzioni), "Security Tools", "Generale", 0, 0, true)]
    [ProvideToolWindow(typeof(PannelloLaterale), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.SolutionExplorer)]
    [ProvideToolWindow(typeof(SchedaSicurezza), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.ErrorList)]
    [ProvideToolWindow(typeof(RiquadroDettagli), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.SolutionExplorer)]
    public sealed class Estensione : AsyncPackage, IVsRunningDocTableEvents
    {
        // Quanto aspettare prima di controllare un file appena aperto: chi sfoglia i file non ne fa partire dieci
        private static readonly TimeSpan AttesaApertura = TimeSpan.FromSeconds(1);

        // Dove si salvano le segnalazioni ignorate: una cartella dell'utente, fuori dal progetto
        private static readonly string CartellaDati = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SecurityTools.VisualStudio");

        private Controllore _controllore;
        private ElencoErrori _elencoErrori;
        private RunningDocumentTable _documenti;
        private uint _iscrizione;
        private bool _daDisegnare;


        // ACCENSIONE: Visual Studio chiama questo metodo una volta sola

        protected override async System.Threading.Tasks.Task InitializeAsync(CancellationToken segnale, IProgress<ServiceProgressData> avanzamento)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(segnale);

            // PASSO 1 - Il registro: una voce nella finestra Output
            IVsOutputWindowPane registro = null;
            if (await GetServiceAsync(typeof(SVsOutputWindow)) is IVsOutputWindow output)
            {
                var codice = Comandi.Gruppo;
                output.CreatePane(ref codice, "Security Tools", 1, 0);
                output.GetPane(ref codice, out registro);
            }

            // PASSO 2 - Le parti dell'estensione
            var opzioni = (Opzioni)GetDialogPage(typeof(Opzioni));
            var menu = (OleMenuCommandService)await GetServiceAsync(typeof(IMenuCommandService));
            _controllore = new Controllore(this, opzioni, menu, registro, CartellaDati);
            Stato.Controllore = _controllore;
            _elencoErrori = new ElencoErrori(this);
            Stato.Archivio.ApriProgetto(Progetto.Radice(), CartellaDati);
            _controllore.ApplicaFiltro();
            CollegaComandi(menu);

            // PASSO 3 - Gli eventi
            Stato.Archivio.Cambiato += PrenotaElencoErrori;
            opzioni.Cambiate += _controllore.ApplicaFiltro;
            FileAperti.QuandoSiApre += FileAperto;
            FileAperti.QuandoSiChiude += _controllore.FileChiuso;
            EventiSoluzione.OnAfterOpenSolution += SoluzioneCambiata;
            EventiSoluzione.OnAfterOpenFolder += CartellaCambiata;
            EventiSoluzione.OnAfterCloseSolution += SoluzioneCambiata;
            _documenti = new RunningDocumentTable(this);
            _iscrizione = _documenti.Advise(this);

            // PASSO 4 - La prima volta si apre il pannello, altrimenti nessuno saprebbe che c'e'. Poi la verifica dei programmi
            var primaVolta = Path.Combine(CartellaDati, "gia-aperto.txt");
            if (!File.Exists(primaVolta))
            {
                Directory.CreateDirectory(CartellaDati);
                File.WriteAllText(primaVolta, "Il pannello di Security Tools si apre da solo una volta. Cancella questo file per rivederlo.");
                _controllore.MostraPannello();
            }
            _controllore.VerificaAllAvvio();
        }


        // COMANDI: gli stessi dichiarati in Comandi.vsct

        private void CollegaComandi(OleMenuCommandService menu)
        {
            void Collega(int numero, Action fai, Func<bool> spuntato = null)
            {
                var comando = new OleMenuCommand((chi, evento) => fai(), new CommandID(Comandi.Gruppo, numero));
                if (spuntato != null)
                {
                    comando.BeforeQueryStatus += (chi, evento) => comando.Checked = spuntato();
                }
                menu.AddCommand(comando);
            }

            Collega(Comandi.ControllaFile, _controllore.ControllaFileAperto);
            Collega(Comandi.ControllaDalCodice, _controllore.ControllaFileAperto);
            Collega(Comandi.ControllaModificati, _controllore.ControllaModificati);
            Collega(Comandi.ControllaCartella, _controllore.ControllaSoluzione);
            Collega(Comandi.CancellaSegnalazioni, _controllore.CancellaSegnalazioni);
            Collega(Comandi.RipristinaIgnorate, _controllore.RipristinaIgnorate);
            Collega(Comandi.VerificaInstallazione, _controllore.VerificaInstallazione);
            Collega(Comandi.MostraRegistro, _controllore.MostraRegistro);
            Collega(Comandi.ApriPannello, _controllore.MostraPannello);
            Collega(Comandi.ApriElenco, _controllore.MostraElenco);

            // Quali mostrare: la scelta attuale ha la spunta
            void CollegaFiltro(int numero, Mostrare quali) =>
                Collega(numero, () => _controllore.Filtra(quali), () => _controllore.Opzioni.QualiMostrare == quali);
            CollegaFiltro(Comandi.FiltroTutte, Mostrare.Tutte);
            CollegaFiltro(Comandi.FiltroRosseGialle, Mostrare.RosseEGialle);
            CollegaFiltro(Comandi.FiltroRosse, Mostrare.SoloRosse);

            // Dal tasto destro sull'elenco
            Collega(Comandi.ComeSiCorregge, () => SuSegnalazione(_controllore.ComeSiCorregge));
            Collega(Comandi.Ignora, () => SuSegnalazione(_controllore.Ignora));
            Collega(Comandi.Ricontrolla, () => _controllore.ControllaFile(_controllore.Scelta?.Percorso));

            // Dal tasto destro in Esplora soluzioni. Di un progetto arriva il file .csproj: serve la sua cartella
            Collega(Comandi.ControllaSceltoFile, () => _controllore.ControllaFile(Progetto.Scelti().FirstOrDefault(File.Exists)));
            Collega(Comandi.ControllaSceltaCartella, () =>
            {
                var cartelle = Progetto.Scelti().Select(percorso => File.Exists(percorso) ? Path.GetDirectoryName(percorso) : percorso)
                    .Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (cartelle.Count > 0)
                {
                    _controllore.ControllaCartelle(cartelle);
                }
            });
        }

        private void SuSegnalazione(Action<Segnalazione> fai)
        {
            if (_controllore.Scelta?.Segnalazione != null)
            {
                fai(_controllore.Scelta.Segnalazione);
            }
        }


        // EVENTI

        // File salvato. Si controllano quelli aperti nell'editor e, se sono codice, anche quelli salvati dalla finestra
        // di progettazione. I file di progetto (.csproj, .sln) li salva Visual Studio da solo: non interessano
        public int OnAfterSave(uint numero)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Stato.Archivio.TogliSpariti();
            var percorso = _documenti.GetDocumentInfo(numero).Moniker;
            if (_controllore.Opzioni.ControllaAlSalvataggio && File.Exists(percorso)
                && (FileAperti.Trova(percorso) != null || Controllo.GruppoDi(percorso) != Controllo.SoloSegreti))
            {
                _controllore.ControllaDaSolo(percorso);
            }
            return VSConstants.S_OK;
        }

        private void FileAperto(ITextDocument documento)
        {
            // Se era stato controllato da chiuso e intanto e' cambiato, le righe non corrispondono piu'
            var percorso = documento.FilePath;
            if (Stato.Archivio.Controllato(percorso) && !Stato.Archivio.Aggiornato(percorso, documento.TextBuffer.CurrentSnapshot.GetText()))
            {
                _controllore.Dimentica(percorso);
            }
            // Controllo all'apertura, se attivo: parte solo se dopo un attimo il file e' ancora aperto
            if (_controllore.Opzioni.ControllaAllApertura && File.Exists(percorso))
            {
                JoinableTaskFactory.RunAsync(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(AttesaApertura, DisposalToken);
                    await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
                    if (FileAperti.Trova(percorso) == documento && !Stato.Archivio.Controllato(percorso) && !_controllore.Controllando(percorso))
                    {
                        _controllore.ControllaDaSolo(percorso);
                    }
                }).FileAndForget("SecurityTools/apertura");
            }
        }

        // Aperta o chiusa una soluzione: si riparte da zero, con le segnalazioni ignorate di quella
        private void SoluzioneCambiata(object chi, EventArgs evento)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            _controllore.CancellaSegnalazioni();
            Stato.Archivio.ApriProgetto(Progetto.Radice(), CartellaDati);
        }

        private void CartellaCambiata(object chi, Microsoft.VisualStudio.Shell.Events.FolderEventArgs evento) => SoluzioneCambiata(chi, evento);

        // Un controllo di tanti file cambia l'archivio molte volte di fila: l'Elenco errori si riscrive una volta sola
        private void PrenotaElencoErrori()
        {
            if (_daDisegnare)
            {
                return;
            }
            _daDisegnare = true;
            JoinableTaskFactory.RunAsync(async () =>
            {
                await System.Threading.Tasks.Task.Delay(200, DisposalToken);
                await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
                _daDisegnare = false;
                _elencoErrori.Disegna();
            }).FileAndForget("SecurityTools/elenco-errori");
        }

        // Gli altri avvisi di Visual Studio sui documenti non servono, ma vanno dichiarati
        public int OnAfterFirstDocumentLock(uint numero, uint tipo, uint lettura, uint modifica) => VSConstants.S_OK;
        public int OnBeforeLastDocumentUnlock(uint numero, uint tipo, uint lettura, uint modifica) => VSConstants.S_OK;
        public int OnAfterAttributeChange(uint numero, uint attributi) => VSConstants.S_OK;
        public int OnBeforeDocumentWindowShow(uint numero, int prima, IVsWindowFrame finestra) => VSConstants.S_OK;
        public int OnAfterDocumentWindowHide(uint numero, IVsWindowFrame finestra) => VSConstants.S_OK;


        // SPEGNIMENTO: i controlli in corso si fermano da soli, perche' sono legati a DisposalToken
        protected override void Dispose(bool davvero)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (davvero && _controllore != null)
            {
                Stato.Controllore = null;
                Stato.Archivio.Cambiato -= PrenotaElencoErrori;
                FileAperti.QuandoSiApre -= FileAperto;
                FileAperti.QuandoSiChiude -= _controllore.FileChiuso;
                EventiSoluzione.OnAfterOpenSolution -= SoluzioneCambiata;
                EventiSoluzione.OnAfterOpenFolder -= CartellaCambiata;
                EventiSoluzione.OnAfterCloseSolution -= SoluzioneCambiata;
                _documenti?.Unadvise(_iscrizione);
                _elencoErrori?.Dispose();
            }
            base.Dispose(davvero);
        }
    }
}
