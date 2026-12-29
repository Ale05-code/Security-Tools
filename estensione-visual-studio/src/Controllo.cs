// IL CONTROLLO DI UNO O PIU' FILE: prepara una copia temporanea, traduce le pagine WebForms,
// lancia Opengrep (vulnerabilita') e Gitleaks (password e chiavi) e restituisce i problemi trovati.
//
// E' la versione C# di estensione-vs-code/src/controllo.ts: se si cambia una, va cambiata anche l'altra.
// Questo file non usa niente di Visual Studio: sa solo controllare. A mostrare i risultati pensa Controllore.cs.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace SecurityTools
{
    // In ordine: numero piu' alto = piu' grave
    public enum Gravita { INFO, WARNING, ERROR }

    // Un problema trovato. Righe e colonne partono da 1, come le scrive Opengrep
    public sealed class Problema
    {
        public string Regola;
        public string Messaggio;
        public Gravita Gravita;
        public int Riga;
        public int Colonna;
        public int RigaFine;
        public int ColonnaFine;
        public bool RigaIntera;                  // true = la colonna non e' affidabile, va sottolineata tutta la riga
        public string[] Cwe = new string[0];     // il codice del tipo di problema, es. "CWE-89: ..."
        public string[] Link = new string[0];    // pagine di approfondimento indicate dalla regola
    }

    // Un file da controllare
    public sealed class FileDaControllare
    {
        public string Percorso;
        public string Testo;
        public string Nome => Path.GetFileName(Percorso);
    }

    // I programmi da usare
    public sealed class Programmi
    {
        public string Opengrep = "opengrep";
        public string Gitleaks = "gitleaks";
        public string Python = "python";
    }

    // Quello che serve per un controllo. Se i file sono piu' di uno devono essere dello stesso gruppo (vedi GruppoDi)
    public sealed class Richiesta
    {
        public IReadOnlyList<FileDaControllare> File;
        public string Risorse;          // cartella con le regole e aspx_to_cs.py
        public Programmi Programmi;
        public bool RegoleStandard;     // usare anche le regole del registry di Semgrep
    }

    public static class Controllo
    {
        // Davanti al nome delle regole di Gitleaks, per distinguerle da quelle di Opengrep
        public const string PrefissoSegreti = "gitleaks-";

        // Gruppo dei file in cui si cercano solo i segreti. E' un controllo molto veloce
        public const string SoloSegreti = "solo segreti";

        // File piu' grandi di cosi' vengono saltati da Opengrep (stesso limite della pipeline)
        private const int DimensioneMassima = 1_000_000;

        // Pagine WebForms: contengono C# che Opengrep non sa leggere, vanno tradotte
        public static readonly HashSet<string> PagineWebForms =
            new HashSet<string> { ".aspx", ".ascx", ".master", ".ashx", ".asmx" };

        // Raccolta mista di Opengrep per tanti linguaggi: si usa dove non c'e' una raccolta dedicata, o e' troppo piccola.
        // E' piu' lenta (circa 15 secondi), per questo non si usa per tutti
        private const string Mista = "p/default";

        // Regole standard di Opengrep da aggiungere alle nostre, secondo il tipo di file.
        // Lista vuota = si usano solo le nostre (il web.config non ha regole standard)
        private static readonly Dictionary<string, string[]> RegolePerTipo = CreaTabella(
            // .NET
            (".cs .aspx .ascx .master .ashx .asmx", "p/csharp"),
            (".config", ""),
            // JavaScript e TypeScript
            (".js .jsx .mjs .cjs", "p/javascript"),
            (".ts .tsx", "p/typescript p/javascript"),
            // Linguaggi con una raccolta dedicata
            (".php", "p/php"), (".java", "p/java"), (".py", "p/python"), (".go", "p/golang"), (".rb", "p/ruby"),
            (".kt .kts", "p/kotlin"), (".scala", "p/scala"), (".rs", "p/rust"), (".ml", "p/ocaml"), (".cls", "p/apex"),
            ("dockerfile", "p/dockerfile"),
            // Raccolta dedicata che da sola trova poco: si aggiunge quella mista
            (".tf", "p/terraform " + Mista), (".c .h", "p/c " + Mista), (".swift", "p/swift " + Mista),
            // Nessuna raccolta dedicata: solo quella mista
            (".cpp .cc .cxx .hpp .hh .sh .bash .sol .clj .lua .html .htm .yml .yaml .json", Mista));

        // Tipi per cui Opengrep ha pochissime regole gratuite: zero segnalazioni qui NON vuol dire "file sicuro",
        // e l'estensione lo scrive nella barra sotto il file
        private static readonly HashSet<string> PocheRegole = new HashSet<string>(
            ".c .h .cpp .cc .cxx .hpp .hh .swift .sh .bash .clj .lua .html .htm .json".Split(' '));

        private static Dictionary<string, string[]> CreaTabella(params (string Tipi, string Regole)[] righe)
        {
            return righe.SelectMany(riga => riga.Tipi.Split(' ').Select(tipo => (tipo, riga.Regole)))
                .ToDictionary(voce => voce.tipo, voce => voce.Regole.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static bool TroppoGrande(string testo)
        {
            return Encoding.UTF8.GetByteCount(testo) > DimensioneMassima;
        }

        // Il tipo di un file: l'estensione in minuscolo. I Dockerfile non ce l'hanno, si riconoscono dal nome
        public static string TipoDi(string percorso)
        {
            var nome = Path.GetFileName(percorso).ToLowerInvariant();
            return nome == "dockerfile" ? nome : Path.GetExtension(nome);
        }

        // I file con le stesse regole standard formano un gruppo e si possono controllare insieme con un solo Opengrep.
        // File di gruppi diversi no: ognuno prenderebbe anche le regole degli altri, e l'elenco cambierebbe al salvataggio.
        // Per i tipi che Opengrep non conosce (.env, .txt, .sql, ...) si cercano solo i segreti
        public static string GruppoDi(string percorso)
        {
            return RegolePerTipo.TryGetValue(TipoDi(percorso), out var regole) ? string.Join(",", regole) : SoloSegreti;
        }

        // Controlla i file. Le nostre regole, quelle standard e Gitleaks girano in parallelo: 'alRisultato' viene chiamata
        // appena uno dei tre ha finito, con TUTTI i problemi trovati fino a quel momento, divisi per file
        // (il primo elenco e' del primo file, e cosi' via).
        // Restituisce un avviso da mostrare se il controllo e' stato parziale, altrimenti un testo vuoto
        public static async Task<string> ControllaAsync(Richiesta richiesta, CancellationToken segnale,
            Action<List<Problema>[]> alRisultato, Action<string> registra)
        {
            var file = richiesta.File;
            var tipi = file.Select(uno => TipoDi(uno.Percorso)).ToList();
            var descrizione = file.Count == 1 ? file[0].Nome : $"{file.Count} file";
            var usaOpengrep = RegolePerTipo.TryGetValue(tipi[0], out var standard);
            var avviso = !usaOpengrep ? SoloSegreti : tipi.Any(PocheRegole.Contains) ? "poche regole" : "";

            // Opengrep salterebbe i file troppo grandi senza dire niente, e sembrerebbero puliti: meglio un errore chiaro
            if (file.Any(uno => TroppoGrande(uno.Testo)))
            {
                throw new InvalidOperationException("file più grande di 1 MB: non viene controllato.");
            }

            // PASSO 1 - Cartella temporanea, diversa a ogni controllo. Si lavora su una copia: il file vero non si tocca
            var temporanea = Path.Combine(Path.GetTempPath(), "security-tools-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporanea);
            try
            {
                // Ogni file sta in una cartella col suo numero (originale/0/Pagina.aspx): due file con lo stesso nome
                // non si sovrascrivono, e dal numero si risale al file quando arrivano i risultati
                var originale = Path.Combine(temporanea, "originale");
                for (var numero = 0; numero < file.Count; numero++)
                {
                    var cartella = Path.Combine(originale, numero.ToString(CultureInfo.InvariantCulture));
                    Directory.CreateDirectory(cartella);
                    System.IO.File.WriteAllText(Path.Combine(cartella, file[numero].Nome), file[numero].Testo, new UTF8Encoding(false));
                }

                // PASSO 2 - Pagine WebForms: aspx_to_cs.py crea in 'tradotto' una copia in C# (Pagina.aspx.cs)
                // con gli stessi numeri di riga. Si tiene anche l'originale: serve alle regole sulle direttive <%@ Page %>
                if (tipi.Any(PagineWebForms.Contains))
                {
                    await Programma.LanciaAsync(richiesta.Programmi.Python, new[]
                    {
                        "-I", "-X", "utf8",     // -I = modalita' isolata: non carica moduli dalla cartella corrente
                        Path.Combine(richiesta.Risorse, "aspx_to_cs.py"), originale, Path.Combine(temporanea, "tradotto")
                    }, temporanea, segnale).ConfigureAwait(false);
                }

                // PASSO 3 - I gruppi di regole da lanciare.
                // Stessa regola sulla stessa riga = stesso problema: si tiene una volta sola
                var trovati = file.Select(uno => new Dictionary<string, Problema>()).ToArray();
                var minuti = file.Count == 1 ? 2 : 15;
                void Aggiungi(IEnumerable<(int Numero, Problema Problema)> nuovi)
                {
                    // Due gruppi possono finire nello stesso istante: entra uno alla volta
                    lock (trovati)
                    {
                        foreach (var (numero, problema) in nuovi.Where(voce => voce.Numero >= 0 && voce.Numero < trovati.Length))
                        {
                            trovati[numero][problema.Regola + ":" + problema.Riga] = problema;
                        }
                        alRisultato(trovati.Select(problemi => problemi.Values.ToList()).ToArray());
                    }
                }

                async Task EseguiGruppoAsync(string[] regole)
                {
                    var uscita = await Programma.LanciaAsync(richiesta.Programmi.Opengrep, ArgomentiOpengrep(regole),
                        temporanea, segnale, minuti).ConfigureAwait(false);
                    var risposta = JObject.Parse(uscita);
                    // Errori parziali (codice non capito, regola troppo lenta): il resto e' valido, ma va detto
                    var errori = (risposta["errors"] as JArray)?.Count ?? 0;
                    if (errori > 0)
                    {
                        registra($"{descrizione}: Opengrep non è riuscito a leggere tutto ({errori} avvisi)");
                    }
                    Aggiungi(LeggiRisultati(risposta));
                }

                // Gitleaks: cerca password, chiavi e token in tutti i file, di qualsiasi tipo. Basta l'originale:
                // nella copia tradotta troverebbe le stesse cose una seconda volta
                async Task CercaSegretiAsync()
                {
                    var rapporto = Path.Combine(temporanea, "gitleaks.json");
                    await Programma.LanciaAsync(richiesta.Programmi.Gitleaks, ArgomentiGitleaks("originale", rapporto),
                        temporanea, segnale, minuti).ConfigureAwait(false);
                    Aggiungi(LeggiSegreti(System.IO.File.ReadAllText(rapporto)));
                }

                // Le regole standard si scaricano da internet: se non c'e' rete si scrive nel registro e si va avanti
                async Task EseguiStandardAsync()
                {
                    try
                    {
                        await EseguiGruppoAsync(standard).ConfigureAwait(false);
                    }
                    catch (Exception errore) when (!(errore is OperationCanceledException))
                    {
                        avviso = "solo regole interne";
                        registra($"Regole standard ({string.Join(", ", standard)}) non usate: {errore.Message}");
                    }
                }

                var gruppi = new List<Task> { CercaSegretiAsync() };
                if (usaOpengrep)
                {
                    gruppi.Add(EseguiGruppoAsync(new[] { Path.Combine(richiesta.Risorse, "opengrep-rules") }));
                }
                if (usaOpengrep && standard.Length > 0)
                {
                    if (richiesta.RegoleStandard)
                    {
                        gruppi.Add(EseguiStandardAsync());
                    }
                    else
                    {
                        avviso = "solo regole interne";    // spente nelle impostazioni
                    }
                }

                // PASSO 4 - Si aspettano TUTTI i gruppi anche se uno va in errore: la cartella temporanea
                // non si puo' cancellare mentre un programma la sta ancora leggendo
                await Task.WhenAll(gruppi).ConfigureAwait(false);
                return avviso;
            }
            finally
            {
                // PASSO 5 - Pulizia, sempre: anche dopo un errore o un'interruzione
                await CancellaAsync(temporanea).ConfigureAwait(false);
            }
        }

        // Se non riesce (su Windows un file puo' restare occupato) riprova, ma non e' un motivo per far fallire il controllo
        private static async Task CancellaAsync(string cartella)
        {
            for (var prova = 0; prova < 4; prova++)
            {
                try
                {
                    Directory.Delete(cartella, true);
                    return;
                }
                catch (Exception errore) when (errore is IOException || errore is UnauthorizedAccessException)
                {
                    await Task.Delay(200).ConfigureAwait(false);
                }
            }
        }

        // Le opzioni di Opengrep: gli stessi limiti della pipeline (azure-pipelines.yml)
        private static IEnumerable<string> ArgomentiOpengrep(string[] regole)
        {
            return new[] { "scan" }
                .Concat(regole.SelectMany(regola => new[] { "--config", regola }))
                .Concat(new[]
                {
                    // segue un dato anche da un metodo all'altro dello stesso file, come nella pipeline
                    "--taint-intrafile",
                    // I normali link <a href="http://..."> sono quasi sempre falsi allarmi
                    "--exclude-rule", "html.security.plaintext-http-link.plaintext-http-link",
                    "--json",                         // risultati in un formato facile da leggere per un programma
                    "--quiet",
                    "--no-git-ignore",                // la cartella temporanea non e' un repo git
                    "--timeout", "30",                // massimo 30 secondi per regola
                    "--max-target-bytes", DimensioneMassima.ToString(CultureInfo.InvariantCulture),
                    "."
                });
        }

        // Trasforma la risposta di Opengrep nel nostro elenco di problemi, ognuno col numero del suo file
        private static IEnumerable<(int, Problema)> LeggiRisultati(JObject risposta)
        {
            foreach (var risultato in risposta["results"])
            {
                // Il percorso e' del tipo originale/0/Pagina.aspx oppure tradotto/0/Pagina.aspx.cs
                var pezzi = ((string)risultato["path"]).Replace('\\', '/').Split('/').SkipWhile(pezzo => pezzo == ".").ToArray();
                var altro = risultato["extra"];
                yield return (int.Parse(pezzi[1], CultureInfo.InvariantCulture), new Problema
                {
                    // Il nome completo contiene il percorso delle regole sul PC: si tiene solo l'ultima parte
                    Regola = ((string)risultato["check_id"]).Split('.').Last(),
                    Messaggio = ((string)altro["message"]).Trim(),
                    Gravita = TraduciGravita((string)altro["severity"]),
                    Riga = (int)risultato["start"]["line"],
                    Colonna = (int)risultato["start"]["col"],
                    RigaFine = (int)risultato["end"]["line"],
                    ColonnaFine = (int)risultato["end"]["col"],
                    // Nella copia tradotta le righe sono giuste, ma le colonne no: l'HTML intorno al codice e' sparito
                    RigaIntera = pezzi[0] == "tradotto",
                    Cwe = ElencoDiTesti((altro["metadata"] as JObject)?["cwe"]),
                    Link = ElencoDiTesti((altro["metadata"] as JObject)?["references"])
                });
            }
        }

        // Le opzioni di Gitleaks: le stesse della pipeline
        private static IEnumerable<string> ArgomentiGitleaks(string cartella, string rapporto)
        {
            return new[]
            {
                "dir", cartella,
                "--report-format", "json", "--report-path", rapporto,
                "--redact",                       // nel rapporto il segreto e' coperto: non finisce mai a schermo o nel registro
                "--max-decode-depth", "0",        // non prova a decodificare i testi base64: meno falsi allarmi
                "--exit-code", "0",               // trovare segreti non e' un errore del programma
                "--no-banner", "--log-level", "error"
            };
        }

        // Trasforma il rapporto di Gitleaks nel nostro elenco di problemi, ognuno col numero del suo file
        private static IEnumerable<(int, Problema)> LeggiSegreti(string rapporto)
        {
            foreach (var segreto in JArray.Parse(rapporto))
            {
                var tipo = (string)segreto["RuleID"];
                // Il percorso e' del tipo originale/0/Pagina.aspx
                yield return (int.Parse(((string)segreto["File"]).Split('/', '\\')[1], CultureInfo.InvariantCulture), new Problema
                {
                    Regola = PrefissoSegreti + tipo,
                    Messaggio = $"Possibile segreto scritto nel file (tipo: {tipo}). Toglilo e cambialo: "
                        + "se è già in un commit resta leggibile nella cronologia di git.",
                    // La regola generica riconosce solo qualcosa che SOMIGLIA a una chiave, le altre un formato preciso
                    Gravita = tipo == "generic-api-key" ? Gravita.WARNING : Gravita.ERROR,
                    Riga = (int)segreto["StartLine"],
                    Colonna = 1,
                    RigaFine = (int)segreto["EndLine"],
                    ColonnaFine = 1,
                    RigaIntera = true,                // le colonne di Gitleaks non sono precise
                    Cwe = new[] { "CWE-798: Use of Hard-coded Credentials" }
                });
            }
        }

        // Nelle regole standard questi dati a volte sono un testo solo, a volte un elenco, a volte mancano
        private static string[] ElencoDiTesti(JToken valore)
        {
            var elenco = valore is JArray voci ? voci.ToArray() : new[] { valore };
            return elenco.Where(voce => voce?.Type == JTokenType.String).Select(voce => (string)voce).ToArray();
        }

        // Alcune regole standard usano altri nomi per la gravita': si riportano ai nostri tre
        private static Gravita TraduciGravita(string gravita)
        {
            switch (gravita.ToUpperInvariant())
            {
                case "ERROR": case "HIGH": case "CRITICAL": return Gravita.ERROR;
                case "WARNING": case "MEDIUM": return Gravita.WARNING;
                default: return Gravita.INFO;
            }
        }
    }
}
