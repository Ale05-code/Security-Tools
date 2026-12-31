// CHI COMANDA I CONTROLLI: riceve "controlla questo file", lancia Controllo.cs, salva i risultati in archivio e avvisa.
//
//   salvi un file -> ControllaFileAsync() -> Controllo.cs lancia Opengrep e Gitleaks -> Archivio.cs ricorda i risultati
//                                                                  -> editor, pannelli e barra si aggiornano
//
// I metodi si chiamano dal "thread principale", quello che disegna Visual Studio. I controlli girano a parte,
// cosi' Visual Studio non si blocca mentre Opengrep lavora.

using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.TextManager.Interop;

namespace SecurityTools
{
    internal sealed class Controllore
    {
        // Quanti file passare a Opengrep in una volta quando sono tanti. Pochi = avanzamento piu' preciso ma piu' lento
        private const int FilePerVolta = 25;

        // Dove si cercano solo i segreti si puo' andare a blocchi piu' grandi: Gitleaks e' velocissimo
        private const int FilePerVoltaSegreti = 300;

        // Oltre questo numero di file si chiede conferma prima di partire
        private const int TantiFile = 200;

        // Ogni quanti millisecondi si guarda se qualche file dell'elenco e' stato eliminato
        private const int AttesaEliminati = 2000;

        private const string MostraElencoTesto = "Mostra elenco";

        private static Archivio Archivio => Stato.Archivio;

        private readonly AsyncPackage _pacchetto;
        private readonly IVsOutputWindowPane _registro;
        private readonly Installazione _installazione;
        private readonly string _risorse = Path.Combine(Path.GetDirectoryName(typeof(Controllore).Assembly.Location), "risorse");

        // I controlli in corso, uno per file: se il file viene salvato di nuovo, quello vecchio si ferma
        private readonly Dictionary<string, CancellationTokenSource> _inCorso =
            new Dictionary<string, CancellationTokenSource>(StringComparer.OrdinalIgnoreCase);

        // Il controllo di piu' file. Uno solo alla volta: due insieme rallenterebbero troppo il PC
        private CancellationTokenSource _controlloGrande;

        // Le regole trovate in ogni file all'ultimo avviso: serve a non ripetere lo stesso avviso a ogni salvataggio.
        // Si confrontano le regole e non le righe: aggiungere una riga in alto sposta tutto, ma non e' una novita'
        private readonly Dictionary<string, string> _giaAvvisate = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Opzioni Opzioni { get; }
        public Avvisi Avvisi { get; }
        public OleMenuCommandService Menu { get; }
        public Voce Scelta { get; set; }    // la riga dell'elenco su cui si e' aperto il menu del tasto destro

        public Controllore(AsyncPackage pacchetto, Opzioni opzioni, OleMenuCommandService menu, IVsOutputWindowPane registro, string cartellaDati)
        {
            _pacchetto = pacchetto;
            _registro = registro;
            Opzioni = opzioni;
            Menu = menu;
            Avvisi = new Avvisi(pacchetto);
            _installazione = new Installazione(this, cartellaDati);
        }

        // Fa partire un lavoro senza bloccare Visual Studio. Un errore imprevisto finisce nel registro
        private void Parti(Func<Task> lavoro)
        {
            _pacchetto.JoinableTaskFactory.RunAsync(async () =>
            {
                try
                {
                    await lavoro();
                }
                catch (OperationCanceledException)
                {
                    // Fermato da noi, o Visual Studio si sta chiudendo
                }
                catch (Exception errore)
                {
                    Registra("ERRORE imprevisto: " + errore);
                }
            }).FileAndForget("SecurityTools/lavoro");
        }

        public void Registra(string riga)
        {
#pragma warning disable VSTHRD010    // questo metodo, al contrario degli altri del registro, si puo' chiamare da ovunque
            _registro?.OutputStringThreadSafe(riga + Environment.NewLine);
#pragma warning restore VSTHRD010
        }

        // "1 possibile vulnerabilità" oppure "4 possibili vulnerabilità"
        private static string Contate(int quante) => $"{quante} {(quante == 1 ? "possibile" : "possibili")} vulnerabilità";

        // " (nota, altra nota)" oppure niente
        private static string Coda(params string[] note)
        {
            var piene = string.Join(", ", note.Where(nota => !string.IsNullOrEmpty(nota)));
            return piene.Length > 0 ? $" ({piene})" : "";
        }

        private static string RegoleDi(string percorso)
        {
            return string.Join(",", Archivio.Visibili(percorso).Select(voce => voce.Problema.Regola).OrderBy(regola => regola, StringComparer.Ordinal));
        }


        // AVVISI

        // Mostra l'avviso con l'icona della segnalazione piu' grave e, se si preme il pulsante, apre l'elenco
        private async Task AvvisaTrovateAsync(string testo, List<Segnalazione> segnalazioni)
        {
            var icona = Grafica.Icona(segnalazioni.Max(voce => voce.Problema.Gravita));
            if (await Avvisi.MostraAsync(icona, testo, false, MostraElencoTesto) == MostraElencoTesto)
            {
                MostraElenco();
            }
        }

        // L'avviso dopo il controllo di un file
        private void AvvisaFile(string percorso, string nota, bool richiesto)
        {
            var trovate = Archivio.Visibili(percorso);
            var regole = RegoleDi(percorso);
            _giaAvvisate.TryGetValue(percorso, out var prima);
            var novita = trovate.Count > 0 && prima != regole;
            _giaAvvisate[percorso] = regole;

            // Al salvataggio si avvisa solo se c'e' una novita'. Se l'ha chiesto l'utente si risponde sempre
            if (!richiesto && !(novita && Opzioni.AvvisoAFineControllo))
            {
                return;
            }
            // Se qualcosa e' nascosto va detto: "nessuna vulnerabilità" da solo sarebbe falso
            var coda = Coda(nota, Archivio.TestoNascoste(Archivio.QuanteNascoste(percorso)));
            var nome = Path.GetFileName(percorso);
            Parti(() => trovate.Count == 0
                ? Avvisi.MostraAsync(KnownMonikers.StatusOK, $"{nome}: nessuna vulnerabilità trovata{coda}.", false)
                : AvvisaTrovateAsync($"{nome}: ho trovato {Contate(trovate.Count)}{coda}.", trovate));
        }

        // Un controllo e' andato in errore: si scrive nel registro e, se serve, si avvisa
        private void SegnalaErrore(string cosa, Exception errore, bool richiesto)
        {
            Registra($"{cosa}: ERRORE - {errore.Message}");
            if (errore is ProgrammaNonTrovato mancante)
            {
                Parti(() => _installazione.AvvisaAsync($"\"{mancante.Programma}\"", richiesto, _pacchetto.DisposalToken));
            }
            else if (richiesto)
            {
                Parti(async () =>
                {
                    const string registro = "Mostra il registro";
                    if (await Avvisi.MostraAsync(KnownMonikers.StatusError, $"Security Tools: controllo di {cosa} non riuscito.", false, registro) == registro)
                    {
                        MostraRegistro();
                    }
                });
            }
        }


        // CONTROLLO DI UN FILE

        // "Controlla questo file": vale anche per le cartelle ignorate, perche' l'utente lo ha chiesto.
        // Il file va mostrato: il controllo di un file solo dimentica i risultati quando il file si chiude
        public void ControllaFile(string percorso)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (string.IsNullOrEmpty(percorso) || !File.Exists(percorso))
            {
                Parti(() => Avvisi.MostraAsync(KnownMonikers.StatusWarning, "Security Tools: apri prima un file da controllare.", false));
                return;
            }
            if (FileAperti.Trova(percorso) == null)
            {
                Apri(percorso);
            }
            Parti(() => ControllaFileAsync(percorso, true));
        }

        public void ControllaFileAperto()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ControllaFile(Progetto.FileAperto());
        }

        // Controllo automatico: solo file fuori dalle cartelle ignorate
        public void ControllaDaSolo(string percorso)
        {
            if (!Raccolta.InCartellaIgnorata(Archivio.Relativo(percorso), Opzioni.ElencoIgnorate))
            {
                Parti(() => ControllaFileAsync(percorso, false));
            }
        }

        public bool Controllando(string percorso) => _inCorso.ContainsKey(percorso);

        private void FermaFile(string percorso)
        {
            if (_inCorso.TryGetValue(percorso, out var interruttore))
            {
                _inCorso.Remove(percorso);
                interruttore.Cancel();
            }
        }

        // 'richiesto' = true se l'ha chiesto l'utente con il comando
        private async Task ControllaFileAsync(string percorso, bool richiesto)
        {
            await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
            var nome = Path.GetFileName(percorso);

            // PASSO 1 - Un solo controllo alla volta per ogni file
            FermaFile(percorso);
            var interruttore = CancellationTokenSource.CreateLinkedTokenSource(_pacchetto.DisposalToken);
            var segnale = interruttore.Token;
            _inCorso[percorso] = interruttore;
            Stato.Fasi.Segna(percorso, Fase.InCorso);
            var orologio = Stopwatch.StartNew();

            try
            {
                // PASSO 2 - Si ricorda la versione del testo: se intanto l'utente scrive ancora, le righe non
                // corrispondono piu' e il risultato si butta. Arrivera' quello giusto al prossimo salvataggio
                var aperto = FileAperti.Trova(percorso)?.TextBuffer;
                var versione = aperto?.CurrentSnapshot.Version.VersionNumber;
                var testo = aperto?.CurrentSnapshot.GetText() ?? Raccolta.LeggiTesto(percorso);
                bool Superato() => aperto != null && aperto.CurrentSnapshot.Version.VersionNumber != versione;

                // PASSO 3 - Il controllo vero, a parte. I risultati arrivano a ogni gruppo di regole finito: i primi si vedono
                // senza aspettare tutti gli altri. 'ultimi' contiene sempre i piu' recenti
                List<Problema> ultimi = null;
                var finito = false;
                void Salva()
                {
                    if (!finito && !segnale.IsCancellationRequested && !Superato())
                    {
                        Archivio.Registra(percorso, testo, ultimi, aperto == null);
                    }
                }
                var richiesta = new Richiesta
                {
                    File = new[] { new FileDaControllare { Percorso = percorso, Testo = testo } },
                    Risorse = _risorse,
                    Programmi = Opzioni.Programmi,
                    RegoleStandard = Opzioni.UsaRegoleStandard
                };
                var nota = await Task.Run(() => Controllo.ControllaAsync(richiesta, segnale, problemi =>
                {
                    ultimi = problemi[0];
                    Parti(async () =>
                    {
                        await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
                        Salva();
                    });
                }, Registra), segnale);

                // PASSO 4 - Fine: si salva l'elenco completo e si scrive l'esito nella barra e nel registro
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(segnale);
                Salva();
                finito = true;
                if (Superato())
                {
                    Stato.Fasi.Segna(percorso, Fase.Superato);
                    Registra($"{nome}: modificato durante il controllo, risultato scartato");
                    return;
                }
                Stato.Fasi.Segna(percorso, Fase.Finito, nota);
                Registra($"{nome}: {Archivio.Visibili(percorso).Count} segnalazioni in {orologio.Elapsed.TotalSeconds:0.0} secondi{Coda(nota)}");
                AvvisaFile(percorso, nota, richiesto);
            }
            catch (OperationCanceledException)
            {
                // Fermato da noi (file chiuso o salvato di nuovo): non e' un errore da mostrare
            }
            catch (Exception errore)
            {
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
                if (segnale.IsCancellationRequested)
                {
                    return;
                }
                // PASSO 5 - Errore vero. Si tolgono le vecchie segnalazioni: lasciarle farebbe credere
                // che il file sia stato controllato
                Archivio.Togli(percorso);
                _giaAvvisate.Remove(percorso);
                Stato.Fasi.Segna(percorso, Fase.Errore, errore.Message);
                SegnalaErrore(nome, errore, richiesto);
            }
            finally
            {
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync();
                // Si toglie dall'elenco solo se e' ancora il nostro: potrebbe essere gia' partito un controllo nuovo
                if (_inCorso.TryGetValue(percorso, out var attuale) && attuale == interruttore)
                {
                    _inCorso.Remove(percorso);
                }
                interruttore.Dispose();
            }
        }

        // File chiuso: si ferma il suo controllo. Le segnalazioni si tolgono, a meno che il file sia stato
        // controllato insieme ad altri: in quel caso l'elenco deve restare completo
        public void FileChiuso(string percorso)
        {
            var fermato = Controllando(percorso);
            FermaFile(percorso);
            if (fermato || !Archivio.RestaDaChiuso(percorso))
            {
                Dimentica(percorso);
            }
        }

        public void Dimentica(string percorso)
        {
            Archivio.Togli(percorso);
            _giaAvvisate.Remove(percorso);
            Stato.Fasi.Togli(percorso);
        }

        // Toglie dall'elenco i file eliminati o rinominati, da Visual Studio o da fuori (Esplora file, git...):
        // le vecchie segnalazioni non portano piu' da nessuna parte. Continua finche' Visual Studio e' aperto
        public void TogliEliminati() => Parti(async () =>
        {
            var fine = _pacchetto.DisposalToken;
            while (true)
            {
                await Task.Delay(AttesaEliminati, fine);
                // Si guarda a parte, per non rallentare Visual Studio. Due volte, perche' alcuni programmi
                // per salvare cancellano il file e lo ricreano subito dopo
                var spariti = await Task.Run(() => Archivio.Spariti(), fine);
                if (spariti.Count == 0)
                {
                    continue;
                }
                await Task.Delay(300, fine);
                spariti = await Task.Run(() => spariti.Where(percorso => !File.Exists(percorso)).ToList(), fine);
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(fine);
                foreach (var percorso in spariti)
                {
                    FermaFile(percorso);
                    _giaAvvisate.Remove(percorso);
                    Stato.Fasi.Togli(percorso);
                }
                Archivio.Togli(spariti);
            }
        });


        // CONTROLLO DI TANTI FILE INSIEME (una cartella, la soluzione o i file modificati)

        public void ControllaSoluzione()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var cartelle = Progetto.Cartelle();
            if (cartelle.Count == 0)
            {
                Parti(() => Avvisi.MostraAsync(KnownMonikers.StatusWarning, "Security Tools: apri prima una soluzione o una cartella.", false));
                return;
            }
            ControllaCartelle(cartelle);
        }

        public void ControllaCartelle(List<string> cartelle)
        {
            Parti(async () =>
            {
                var ignorate = Opzioni.ElencoIgnorate;
                var file = await Task.Run(() => cartelle.SelectMany(cartella => Raccolta.FileNellaCartella(cartella, Archivio.Relativo, ignorate))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList());
                if (file.Count == 0)
                {
                    await Avvisi.MostraAsync(KnownMonikers.StatusInformation,
                        "Security Tools: qui non ci sono file da controllare, oppure la cartella è tra quelle ignorate nelle impostazioni.", false);
                    return;
                }
                await ControllaTantiAsync(file, string.Join(", ", cartelle.Select(cartella => Path.GetFileName(cartella.TrimEnd('\\', '/')))));
            });
        }

        // I file cambiati dall'ultimo commit
        public void ControllaModificati()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var cartella = Progetto.Radice();
            Parti(async () =>
            {
                // Se git non e' installato si usa quello che sta dentro Visual Studio
                var git = Programma.Trova("git") ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    @"CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe");
                List<string> file = null;
                if (cartella != null)
                {
                    var ignorate = Opzioni.ElencoIgnorate;
                    file = await Task.Run(() => Raccolta.FileModificatiAsync(cartella, git, Archivio.Relativo, ignorate, _pacchetto.DisposalToken));
                }
                if (file == null)
                {
                    await Avvisi.MostraAsync(KnownMonikers.StatusWarning, "Security Tools: la cartella aperta non usa git.", false);
                }
                else if (file.Count == 0)
                {
                    await Avvisi.MostraAsync(KnownMonikers.StatusInformation, "Security Tools: nessun file modificato da controllare.", false);
                }
                else
                {
                    await ControllaTantiAsync(file, "file modificati");
                }
            });
        }

        private async Task ControllaTantiAsync(List<string> file, string titolo)
        {
            await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
            if (_controlloGrande != null)
            {
                await Avvisi.MostraAsync(KnownMonikers.StatusWarning, "Security Tools: c'è già un controllo di più file in corso.", false);
                return;
            }
            var interruttore = _controlloGrande = CancellationTokenSource.CreateLinkedTokenSource(_pacchetto.DisposalToken);
            try
            {
                // PASSO 1 - Se sono tanti si chiede conferma
                if (file.Count > TantiFile && VsShellUtilities.ShowMessageBox(_pacchetto,
                    $"Ci sono {file.Count} file da controllare: possono servire diversi minuti. Continuare?", "Security Tools",
                    OLEMSGICON.OLEMSGICON_QUERY, OLEMSGBUTTON.OLEMSGBUTTON_OKCANCEL, OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) != 1)
                {
                    return;
                }

                // PASSO 2 - L'avanzamento, col pulsante per fermare, si vede nei pannelli
                MostraElenco();
                var (controllati, note) = await ControllaABlocchiAsync(file, titolo, interruttore.Token);

                // PASSO 3 - Il riassunto. Dice sempre quanti file NON sono stati controllati
                var trovate = controllati.SelectMany(Archivio.Visibili).ToList();
                var saltati = file.Count - controllati.Count;
                var coda = Coda(string.Join(", ", note.Select(nota => nota + " per alcuni file")),
                    saltati > 0 ? $"{saltati} file non controllati" : "",
                    Archivio.TestoNascoste(controllati.Sum(uno => Archivio.QuanteNascoste(uno))));
                var inizio = interruttore.IsCancellationRequested ? "Controllo fermato" : "Controllo finito";
                var testo = $"{inizio}, {controllati.Count} file: ";
                Registra($"{titolo}: {controllati.Count} file, {trovate.Count} segnalazioni{coda}");
                if (trovate.Count > 0)
                {
                    Parti(() => AvvisaTrovateAsync($"{testo}ho trovato {Contate(trovate.Count)}{coda}.", trovate));
                }
                else if (controllati.Count > 0)
                {
                    Parti(() => Avvisi.MostraAsync(KnownMonikers.StatusOK, $"{testo}nessuna vulnerabilità trovata{coda}.", false));
                }
            }
            catch (Exception errore) when (!(errore is OperationCanceledException))
            {
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);
                SegnalaErrore(titolo, errore, true);
            }
            finally
            {
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync();
                Avanzamento.Segna(null);
                _controlloGrande = null;
                interruttore.Dispose();
            }
        }

        // Divide i file in blocchi e li controlla uno dopo l'altro. Restituisce quelli controllati davvero
        private async Task<(List<string> Controllati, List<string> Note)> ControllaABlocchiAsync(List<string> file, string titolo, CancellationToken segnale)
        {
            // PASSO 1 - Si raggruppano i file con le stesse regole, poi ogni gruppo si taglia in blocchi
            var blocchi = new List<List<string>>();
            foreach (var gruppo in file.GroupBy(Controllo.GruppoDi))
            {
                var quanti = gruppo.Key == Controllo.SoloSegreti ? FilePerVoltaSegreti : FilePerVolta;
                blocchi.AddRange(gruppo.Select((percorso, numero) => (percorso, numero)).GroupBy(voce => voce.numero / quanti)
                    .Select(blocco => blocco.Select(voce => voce.percorso).ToList()));
            }

            var controllati = new List<string>();
            var note = new List<string>();
            var fatti = 0;
            var falliti = 0;
            foreach (var blocco in blocchi)
            {
                if (segnale.IsCancellationRequested)
                {
                    break;
                }
                Avanzamento.Segna(titolo, $"{fatti} di {file.Count} file", 100.0 * fatti / file.Count);
                var letti = await LeggiAsync(blocco);
                if (letti.Count > 0)
                {
                    try
                    {
                        // PASSO 2 - Un solo Opengrep per tutto il blocco. I risultati si salvano alla fine, quando sono completi
                        List<Problema>[] risultati = null;
                        var richiesta = new Richiesta
                        {
                            File = letti, Risorse = _risorse, Programmi = Opzioni.Programmi, RegoleStandard = Opzioni.UsaRegoleStandard
                        };
                        var nota = await Task.Run(() => Controllo.ControllaAsync(richiesta, segnale, nuovi => risultati = nuovi, Registra), segnale);
                        await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(segnale);
                        for (var numero = 0; numero < letti.Count; numero++)
                        {
                            var (percorso, testo) = (letti[numero].Percorso, letti[numero].Testo);
                            // Se intanto il file e' stato modificato nell'editor le righe non corrispondono: si salta
                            var aperto = FileAperti.Trova(percorso);
                            if (aperto != null && aperto.TextBuffer.CurrentSnapshot.GetText() != testo)
                            {
                                Registra($"{percorso}: modificato durante il controllo, risultato scartato");
                                continue;
                            }
                            Archivio.Registra(percorso, testo, risultati[numero], true);
                            Stato.Fasi.Segna(percorso, Fase.Finito, nota);
                            _giaAvvisate[percorso] = RegoleDi(percorso);
                            controllati.Add(percorso);
                        }
                        if (nota.Length > 0 && !note.Contains(nota))
                        {
                            note.Add(nota);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    // Se manca un programma non funzionerebbe nemmeno il resto: ci si ferma.
                    // Per gli altri errori si va avanti col blocco successivo
                    catch (Exception errore) when (!(errore is ProgrammaNonTrovato))
                    {
                        falliti += letti.Count;
                        SegnalaErrore($"{letti.Count} file", errore, false);
                    }
                }
                fatti += blocco.Count;
            }
            await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync(_pacchetto.DisposalToken);

            // PASSO 3 - Se non e' andato bene niente e' un errore, non un controllo finito
            if (controllati.Count == 0 && falliti > 0)
            {
                throw new InvalidOperationException("nessun file controllato, i motivi sono nelle righe sopra.");
            }
            return (controllati, note);
        }

        // Legge i file: se uno e' aperto si usa il testo dell'editor, anche non salvato.
        // Quelli illeggibili o troppo grandi si saltano, scrivendolo nel registro
        private async Task<List<FileDaControllare>> LeggiAsync(List<string> percorsi)
        {
            var aperti = percorsi.ToDictionary(percorso => percorso, percorso => FileAperti.Trova(percorso)?.TextBuffer.CurrentSnapshot);
            return await Task.Run(() =>
            {
                var letti = new List<FileDaControllare>();
                foreach (var percorso in percorsi)
                {
                    try
                    {
                        var testo = aperti[percorso]?.GetText() ?? Raccolta.LeggiTesto(percorso);
                        if (Controllo.TroppoGrande(testo))
                        {
                            Registra($"{percorso}: più grande di 1 MB, saltato");
                        }
                        else
                        {
                            letti.Add(new FileDaControllare { Percorso = percorso, Testo = testo });
                        }
                    }
                    catch (Exception errore) when (errore is IOException || errore is UnauthorizedAccessException)
                    {
                        Registra($"{percorso}: non si riesce a leggere, saltato ({errore.Message})");
                    }
                }
                return letti;
            });
        }

        public void Ferma() => _controlloGrande?.Cancel();


        // LE ALTRE AZIONI

        // Nasconde la segnalazione, con la possibilita' di ripensarci subito
        public void Ignora(Segnalazione segnalazione)
        {
            Archivio.Ignora(segnalazione);
            _giaAvvisate[segnalazione.Percorso] = RegoleDi(segnalazione.Percorso);
            Parti(async () =>
            {
                const string annulla = "Annulla";
                if (await Avvisi.MostraAsync(KnownMonikers.StatusInformation,
                    "Segnalazione ignorata solo su questo PC: la pipeline continuerà a mostrarla.", false, annulla) == annulla)
                {
                    Archivio.Ripristina(segnalazione);
                    _giaAvvisate[segnalazione.Percorso] = RegoleDi(segnalazione.Percorso);
                }
            });
        }

        // Tornano visibili tutte quelle del progetto
        public void RipristinaIgnorate()
        {
            var quante = Archivio.QuanteIgnorate;
            Archivio.Ripristina();
            Parti(() => Avvisi.MostraAsync(KnownMonikers.StatusInformation, quante == 0
                ? "Security Tools: non ci sono segnalazioni ignorate."
                : $"Security Tools: segnalazioni ripristinate: {quante}. Quelle dei file non ancora controllati compariranno al prossimo controllo.", false));
        }

        // Cambia quali segnalazioni si vedono e lo salva nelle impostazioni dell'utente
        public void Filtra(Mostrare quali)
        {
            Opzioni.QualiMostrare = quali;
            Opzioni.SaveSettingsToStorage();
        }

        // Il filtro e' cambiato, dal menu o dalle impostazioni: si applica subito, senza rifare i controlli
        public void ApplicaFiltro()
        {
            Archivio.Minima = (Gravita)(int)Opzioni.QualiMostrare;    // stesso ordine: tutte, rosse e gialle, solo rosse
            foreach (var percorso in _giaAvvisate.Keys.ToList())
            {
                _giaAvvisate[percorso] = RegoleDi(percorso);
            }
        }

        // Ferma tutto e toglie le sottolineature
        public void CancellaSegnalazioni()
        {
            _inCorso.Keys.ToList().ForEach(FermaFile);
            Ferma();
            Archivio.Svuota();
            _giaAvvisate.Clear();
            Stato.Fasi.Svuota();
        }

        public void VerificaInstallazione() => Parti(() => _installazione.VerificaAsync(true, _pacchetto.DisposalToken));

        public void VerificaAllAvvio() => Parti(() => _installazione.VerificaAsync(false, _pacchetto.DisposalToken));


        // FINESTRE

        public void MostraElenco() => Parti(() => MostraAsync(typeof(SchedaSicurezza)));

        public void MostraPannello() => Parti(() => MostraAsync(typeof(PannelloLaterale)));

        private async Task<ToolWindowPane> MostraAsync(Type finestra)
        {
            return await _pacchetto.ShowToolWindowAsync(finestra, 0, true, _pacchetto.DisposalToken);
        }

        public void ComeSiCorregge(Segnalazione segnalazione)
        {
            Parti(async () =>
            {
                var riquadro = (RiquadroDettagli)await MostraAsync(typeof(RiquadroDettagli));
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync();
                riquadro.Caption = "Come si corregge";
                riquadro.Dettagli.MostraProblema(segnalazione.Problema);
            });
        }

        public async Task MostraGuidaAsync()
        {
            var riquadro = (RiquadroDettagli)await MostraAsync(typeof(RiquadroDettagli));
            await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync();
            riquadro.Caption = "Come si installa";
            riquadro.Dettagli.MostraInstallazione();
        }

        public async Task MostraOpzioniAsync()
        {
            await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync();
            _pacchetto.ShowOptionPage(typeof(Opzioni));
        }

        // Il registro sta nella finestra Output, alla voce "Security Tools"
        public void MostraRegistro()
        {
            Parti(async () =>
            {
                await _pacchetto.JoinableTaskFactory.SwitchToMainThreadAsync();
                _registro?.Activate();
                if (await _pacchetto.GetServiceAsync(typeof(SVsUIShell)) is IVsUIShell shell)
                {
                    var output = new Guid(ToolWindowGuids80.Outputwindow);
                    if (ErrorHandler.Succeeded(shell.FindToolWindow((uint)__VSFINDTOOLWIN.FTW_fForceCreate, ref output, out var finestra)))
                    {
                        finestra?.Show();
                    }
                }
            });
        }

        // Apre il file come testo: per un .aspx la pagina, non il suo codice .cs
        private IVsTextView Apri(string percorso)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            VsShellUtilities.OpenDocument(_pacchetto, percorso, VSConstants.LOGVIEWID.TextView_guid, out _, out _, out var finestra);
            finestra?.Show();
            return finestra == null ? null : VsShellUtilities.GetTextView(finestra);
        }

        // Porta l'editor sulla riga di una segnalazione
        public void VaiA(Segnalazione segnalazione)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!File.Exists(segnalazione.Percorso))
            {
                Dimentica(segnalazione.Percorso);    // cancellato o rinominato
                return;
            }
            try
            {
                var editor = Apri(segnalazione.Percorso);
                if (editor == null)
                {
                    return;
                }
                var problema = segnalazione.Problema;
                var riga = problema.Riga - 1;
                var colonna = problema.RigaIntera ? 0 : problema.Colonna - 1;
                editor.SetCaretPos(riga, colonna);
                editor.CenterLines(riga, 1);
                editor.SendExplicitFocus();
            }
            catch (System.Runtime.InteropServices.COMException errore)
            {
                Registra($"{segnalazione.Percorso}: non si riesce ad aprire ({errore.Message})");
            }
        }
    }
}
