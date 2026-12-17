// VERIFICA CHE SUL PC CI SIANO SEMGREP, GITLEAKS E PYTHON, e se mancano spiega come installarli.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Imaging;

namespace SecurityTools
{
    internal sealed class Installazione
    {
        private const string Guida = "Come si installa";
        private const string Riprova = "Riprova";
        private const string Impostazioni = "Impostazioni";

        private readonly Controllore _controllore;
        private readonly string _fileTrovati;

        // L'avviso si mostra una volta sola: a ogni salvataggio darebbe fastidio
        private bool _giaAvvisato;

        public Installazione(Controllore controllore, string cartellaDati)
        {
            _controllore = controllore;
            _fileTrovati = Path.Combine(cartellaDati, "programmi-trovati.txt");
        }

        // 'richiesto' = true se l'ha chiesto l'utente: si ricontrolla tutto e si risponde sempre
        public async Task VerificaAsync(bool richiesto, CancellationToken segnale)
        {
            var programmi = _controllore.Opzioni.Programmi;
            // Quelli gia' trovati un'altra volta si saltano: cosi' Visual Studio non rallenta a ogni avvio
            var trovati = new HashSet<string>(!richiesto && File.Exists(_fileTrovati) ? File.ReadAllLines(_fileTrovati) : new string[0]);

            // 'gitleaks dir' esiste solo dalla versione 8.19: con una piu' vecchia questa prova va in errore
            var prove = new[]
            {
                (Programma: programmi.Semgrep, Argomenti: new[] { "--version" }),
                (Programma: programmi.Gitleaks, Argomenti: new[] { "dir", "--help" }),
                (Programma: programmi.Python, Argomenti: new[] { "-I", "-c", "import sys; sys.exit(sys.version_info[0] != 3)" })
            };
            var esiti = await Task.WhenAll(prove.Select(async prova =>
            {
                if (trovati.Contains(prova.Programma))
                {
                    return (prova.Programma, Trovato: true);
                }
                try
                {
                    await Task.Run(() => Programma.LanciaAsync(prova.Programma, prova.Argomenti, Path.GetTempPath(), segnale), segnale);
                    return (prova.Programma, Trovato: true);
                }
                catch (Exception errore) when (!(errore is OperationCanceledException))
                {
                    _controllore.Registra($"Verifica di {prova.Programma}: {errore.Message}");
                    return (prova.Programma, Trovato: false);
                }
            }));
            Directory.CreateDirectory(Path.GetDirectoryName(_fileTrovati));
            File.WriteAllLines(_fileTrovati, esiti.Where(esito => esito.Trovato).Select(esito => esito.Programma));

            var mancanti = esiti.Where(esito => !esito.Trovato).Select(esito => $"\"{esito.Programma}\"").ToList();
            if (mancanti.Count > 0)
            {
                await AvvisaAsync(string.Join(" e ", mancanti), richiesto, segnale);
            }
            else if (richiesto)
            {
                await _controllore.Avvisi.MostraAsync(KnownMonikers.StatusOK,
                    "Security Tools: Semgrep, Gitleaks e Python funzionano, è tutto pronto.", false);
            }
        }

        // L'avviso con i pulsanti. Lo usa anche il controllo, se un programma sparisce dopo la verifica
        public async Task AvvisaAsync(string mancanti, bool richiesto, CancellationToken segnale)
        {
            if (_giaAvvisato && !richiesto)
            {
                return;
            }
            _giaAvvisato = true;
            // Senza account Semgrep scarica molte meno regole standard: si dice subito, a chi lo sta per installare
            var account = mancanti.Contains("semgrep")
                ? " Dopo aver installato Semgrep crea anche un account gratuito con \"semgrep login\": senza, trova meno vulnerabilità." : "";
            var scelta = await _controllore.Avvisi.MostraAsync(KnownMonikers.StatusWarning,
                $"Security Tools: non riesco a usare {mancanti}. Senza, i controlli di sicurezza non funzionano.{account}",
                true, Guida, Riprova, Impostazioni);
            if (scelta == Guida)
            {
                await _controllore.MostraGuidaAsync();
            }
            else if (scelta == Riprova)
            {
                await VerificaAsync(true, segnale);
            }
            else if (scelta == Impostazioni)
            {
                await _controllore.MostraOpzioniAsync();
            }
        }
    }
}
