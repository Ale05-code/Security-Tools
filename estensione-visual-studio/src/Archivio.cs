// L'ARCHIVIO DELLE SEGNALAZIONI: ricorda cosa e' stato trovato in ogni file e decide cosa mostrare.
//
// Sottolineature, pannelli, Elenco errori e barra sotto il file leggono tutti da qui, quindi non possono dire cose
// diverse. I problemi nascosti (ignorati o sotto la gravita' minima) restano in archivio: si possono
// rimostrare subito, senza rifare il controllo.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace SecurityTools
{
    // Un problema pronto da mostrare
    public sealed class Segnalazione
    {
        public string Percorso;
        public Problema Problema;
        public string Firma;      // lo riconosce anche dopo un nuovo controllo: serve per "Ignora"
    }

    public sealed class Archivio
    {
        // Quello che si ricorda di un file controllato
        private sealed class FileControllato
        {
            public string Percorso;
            public List<Segnalazione> Tutte;    // anche quelle nascoste
            public string Impronta;             // riassunto del testo controllato: dice se il file e' cambiato
            public bool Resta;                  // true = trovato controllando piu' file insieme: resta in elenco anche da chiuso
        }

        // Windows non distingue maiuscole e minuscole nei nomi dei file
        private readonly ConcurrentDictionary<string, FileControllato> _file =
            new ConcurrentDictionary<string, FileControllato>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _ignorate = new HashSet<string>();
        private string _progetto;         // cartella del progetto aperto, oppure null
        private string _fileIgnorate;     // dove si salvano le segnalazioni ignorate
        private Gravita _minima = Gravita.INFO;

        // Il "campanello": avvisa tutti che qualcosa e' cambiato
        public event Action Cambiato;

        // Le segnalazioni meno gravi di cosi' non si mostrano
        public Gravita Minima
        {
            get => _minima;
            set
            {
                _minima = value;
                Cambiato?.Invoke();
            }
        }


        // SCRIVERE

        // Cambia il progetto aperto. Le segnalazioni ignorate stanno in una cartella dell'utente, una per progetto:
        // non si creano file nel progetto, quindi non finiscono in git ne' nella pipeline
        public void ApriProgetto(string progetto, string cartellaDati)
        {
            _progetto = progetto;
            _file.Clear();
            _fileIgnorate = Path.Combine(cartellaDati, "ignorate-" + Riassunto((progetto ?? "").ToLowerInvariant()) + ".json");
            try
            {
                _ignorate = File.Exists(_fileIgnorate)
                    ? new HashSet<string>(JsonConvert.DeserializeObject<string[]>(File.ReadAllText(_fileIgnorate)) ?? new string[0])
                    : new HashSet<string>();
            }
            catch (Exception errore) when (errore is IOException || errore is JsonException || errore is UnauthorizedAccessException)
            {
                _ignorate = new HashSet<string>();    // file rovinato: meglio rivedere tutto che non vedere niente
            }
            Cambiato?.Invoke();
        }

        // Salva il risultato di un controllo. Sostituisce quello precedente: i problemi corretti spariscono da soli
        public void Registra(string percorso, string testo, IEnumerable<Problema> problemi, bool resta)
        {
            var righe = new Righe(testo);
            _file[percorso] = new FileControllato
            {
                Percorso = percorso,
                Impronta = Impronta(testo),
                Resta = resta || RestaDaChiuso(percorso),
                Tutte = problemi.Select(problema => new Segnalazione
                {
                    Percorso = percorso,
                    Problema = problema,
                    Firma = Firma(percorso, righe, problema)
                }).ToList()
            };
            Cambiato?.Invoke();
        }

        // Dimentica un file
        public void Togli(string percorso)
        {
            if (_file.TryRemove(percorso, out _))
            {
                Cambiato?.Invoke();
            }
        }

        // I file controllati che sul disco non ci sono piu'. Si puo' chiamare da qualsiasi thread
        public List<string> Spariti() => _file.Keys.Where(percorso => !File.Exists(percorso)).ToList();

        // Dimentica piu' file insieme, avvisando una volta sola
        public void Togli(List<string> percorsi)
        {
            if (percorsi.Count(percorso => _file.TryRemove(percorso, out _)) > 0)
            {
                Cambiato?.Invoke();
            }
        }

        // Dimentica tutto (ma non le segnalazioni ignorate)
        public void Svuota()
        {
            _file.Clear();
            Cambiato?.Invoke();
        }


        // IGNORARE: nasconde una segnalazione solo su questo PC. La pipeline continua a mostrarla

        public void Ignora(Segnalazione segnalazione)
        {
            _ignorate.Add(segnalazione.Firma);
            SalvaIgnorate();
        }

        // Annulla: una sola segnalazione, oppure tutte quelle del progetto
        public void Ripristina(Segnalazione segnalazione = null)
        {
            if (segnalazione != null)
            {
                _ignorate.Remove(segnalazione.Firma);
            }
            else
            {
                _ignorate.Clear();
            }
            SalvaIgnorate();
        }

        public int QuanteIgnorate => _ignorate.Count;

        private void SalvaIgnorate()
        {
            Cambiato?.Invoke();
            if (_fileIgnorate != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_fileIgnorate));
                File.WriteAllText(_fileIgnorate, JsonConvert.SerializeObject(_ignorate, Formatting.Indented));
            }
        }


        // LEGGERE

        // Le segnalazioni da mostrare di un file: non ignorate e abbastanza gravi
        public List<Segnalazione> Visibili(string percorso)
        {
            return Tutte(percorso).Where(segnalazione =>
                !_ignorate.Contains(segnalazione.Firma) && segnalazione.Problema.Gravita >= _minima).ToList();
        }

        public IReadOnlyList<Segnalazione> Tutte(string percorso)
        {
            return _file.TryGetValue(percorso, out var file) ? file.Tutte : new List<Segnalazione>();
        }

        // I file che hanno almeno una segnalazione da mostrare: prima quelli con la piu' grave, poi in ordine alfabetico.
        // Dentro ogni file prima le piu' gravi, poi in ordine di riga
        public List<(string Percorso, List<Segnalazione> Segnalazioni)> FileConSegnalazioni()
        {
            return _file.Values.Select(file => (file.Percorso, Segnalazioni: Visibili(file.Percorso)
                    .OrderByDescending(voce => voce.Problema.Gravita).ThenBy(voce => voce.Problema.Riga).ToList()))
                .Where(voce => voce.Segnalazioni.Count > 0)
                .OrderByDescending(voce => voce.Segnalazioni[0].Problema.Gravita)
                .ThenBy(voce => voce.Percorso, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Quante segnalazioni esistono ma non si vedono. Va sempre detto all'utente: un elenco vuoto
        // perche' e' tutto nascosto sembrerebbe un file sicuro
        public int QuanteNascoste(string percorso = null)
        {
            return (percorso != null ? new[] { percorso } : _file.Keys.ToArray())
                .Sum(uno => Tutte(uno).Count - Visibili(uno).Count);
        }

        public bool Controllato(string percorso) => _file.ContainsKey(percorso);

        public bool RestaDaChiuso(string percorso) => _file.TryGetValue(percorso, out var file) && file.Resta;

        // true se il testo e' ancora quello controllato: solo allora le righe corrispondono
        public bool Aggiornato(string percorso, string testo)
        {
            return _file.TryGetValue(percorso, out var file) && file.Impronta == Impronta(testo);
        }

        // Il percorso dentro il progetto aperto, oppure quello completo se il file sta altrove
        public string Relativo(string percorso)
        {
            var radice = _progetto?.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return _progetto != null && percorso.StartsWith(radice, StringComparison.OrdinalIgnoreCase)
                ? percorso.Substring(radice.Length) : percorso;
        }


        // FUNZIONI DI APPOGGIO

        // "1 nascosta", "3 nascoste", oppure niente se sono zero
        public static string TestoNascoste(int quante)
        {
            return quante == 0 ? "" : quante == 1 ? "1 nascosta" : $"{quante} nascoste";
        }

        // Tiene solo lettere, numeri e simboli semplici. Cosi' lo stesso file letto dal disco o dall'editor da' lo stesso
        // risultato anche se cambiano gli a capo o la codifica: le vecchie .aspx spesso non sono in UTF-8
        private static string Semplifica(string testo) => Regex.Replace(testo, "[^\x21-\x7e]+", "");

        // Un codice corto che riassume un testo: testi diversi danno codici diversi
        private static string Impronta(string testo) => Riassunto(Semplifica(testo));

        private static string Riassunto(string testo)
        {
            using (var sha = SHA256.Create())
            {
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(testo)).Take(10).Select(numero => numero.ToString("x2")));
            }
        }

        // Riconosce una segnalazione da file, regola e testo della riga con le due vicine, NON dal numero di riga:
        // cosi' resta ignorata anche se si aggiungono righe sopra. Se invece il codice li' intorno cambia, la segnalazione
        // ricompare: meglio un avviso in piu' che nascondere un problema nuovo
        private string Firma(string percorso, Righe righe, Problema problema)
        {
            var prima = Math.Min(problema.Riga - 1, righe.Quante);
            var dopo = Math.Min(problema.RigaFine, righe.Quante);
            bool Piena(string riga) => riga.Trim().Length > 0;
            var sopra = Enumerable.Range(0, prima).Reverse().Select(righe.Testo).FirstOrDefault(Piena) ?? "";
            var sotto = Enumerable.Range(dopo, righe.Quante - dopo).Select(righe.Testo).FirstOrDefault(Piena) ?? "";
            var pezzo = new[] { sopra }.Concat(Enumerable.Range(prima, Math.Max(dopo - prima, 0)).Select(righe.Testo)).Concat(new[] { sotto });
            return $"{Relativo(percorso).Replace('\\', '/')}|{problema.Regola}|{Riassunto(string.Join("\n", pezzo.Select(Semplifica)))}";
        }
    }

    // Un testo diviso in righe, ricordando dove inizia ognuna
    public sealed class Righe
    {
        private readonly string _testo;
        private readonly List<(int Inizio, int Lunghezza)> _righe = new List<(int, int)>();

        public Righe(string testo)
        {
            _testo = testo;
            var inizio = 0;
            foreach (Match capo in Regex.Matches(testo, "\r\n|\r|\n"))
            {
                _righe.Add((inizio, capo.Index - inizio));
                inizio = capo.Index + capo.Length;
            }
            _righe.Add((inizio, testo.Length - inizio));
        }

        public int Quante => _righe.Count;

        public string Testo(int numero) => _testo.Substring(_righe[numero].Inizio, _righe[numero].Lunghezza);

        // Da righe e colonne di Opengrep (che partono da 1) alla zona da sottolineare: posizione nel testo e lunghezza
        public (int Inizio, int Lunghezza) Zona(Problema problema)
        {
            // Il limite serve solo per sicurezza, se la riga non esistesse
            var numero = Math.Min(Math.Max(problema.Riga - 1, 0), Quante - 1);
            var testo = Testo(numero);
            var partenza = _righe[numero].Inizio;

            // Solo il pezzo indicato. Se il problema occupa piu' righe ci si ferma alla prima, per non sottolineare mezzo file
            var inizio = Math.Min(Math.Max(problema.Colonna - 1, 0), testo.Length);
            var fine = problema.RigaFine == problema.Riga ? Math.Min(problema.ColonnaFine - 1, testo.Length) : testo.Length;
            if (!problema.RigaIntera && fine > inizio)
            {
                return (partenza + inizio, fine - inizio);
            }

            // Altrimenti tutta la riga, senza gli spazi iniziali
            var spazi = testo.Length - testo.TrimStart().Length;
            return (partenza + spazi, testo.Length - spazi);
        }
    }
}
