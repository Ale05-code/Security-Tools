// LANCIARE UN PROGRAMMA ESTERNO (Opengrep, Gitleaks o Python) e leggere quello che stampa.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SecurityTools
{
    // Errore dedicato al caso piu' frequente: il programma non e' installato.
    // Averlo separato permette di mostrare un messaggio utile invece di uno tecnico
    public sealed class ProgrammaNonTrovato : Exception
    {
        public string Programma { get; }

        public ProgrammaNonTrovato(string programma) : base($"\"{programma}\" non è installato o non si trova.")
        {
            Programma = programma;
        }
    }

    public static class Programma
    {
        private static readonly bool Windows = Path.DirectorySeparatorChar == '\\';

        // Lancia il programma, aspetta che finisca e restituisce il testo stampato.
        // 'segnale' serve a fermarlo a meta', per esempio se il file viene salvato di nuovo.
        // 'minutiMassimi' e' il limite oltre il quale viene fermato: serve piu' alto quando i file sono tanti
        public static async Task<string> LanciaAsync(string programma, IEnumerable<string> argomenti, string cartella,
            CancellationToken segnale, int minutiMassimi = 2)
        {
            segnale.ThrowIfCancellationRequested();
            var percorso = Trova(programma) ?? throw new ProgrammaNonTrovato(programma);
            var avvio = new ProcessStartInfo
            {
                FileName = percorso,
                Arguments = string.Join(" ", argomenti.Select(Virgolette)),
                WorkingDirectory = cartella,
                UseShellExecute = false,      // non passa dal terminale: un nome malizioso non puo' eseguire altri comandi
                CreateNoWindow = true,        // non apre la finestra nera
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            avvio.EnvironmentVariables["PYTHONUTF8"] = "1";              // evita errori con le lettere accentate
            avvio.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            avvio.EnvironmentVariables["PATH"] = string.Join(Path.PathSeparator.ToString(),
                new[] { Path.GetDirectoryName(percorso) }.Concat(Cartelle()));

            using (var processo = new Process { StartInfo = avvio })
            using (var gruppo = new Gruppo())
            using (var limite = CancellationTokenSource.CreateLinkedTokenSource(segnale))
            {
                try
                {
                    processo.Start();
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    throw new ProgrammaNonTrovato(programma);
                }
                gruppo.Aggiungi(processo);
                limite.CancelAfter(TimeSpan.FromMinutes(minutiMassimi));
                using (limite.Token.Register(() => gruppo.Termina(processo)))
                {
                    processo.StandardInput.Close();
                    // Le due uscite si leggono insieme: aspettandone una sola il programma potrebbe bloccarsi
                    var uscita = processo.StandardOutput.ReadToEndAsync();
                    var errori = processo.StandardError.ReadToEndAsync();
                    var stampato = await uscita.ConfigureAwait(false);
                    var lamentele = (await errori.ConfigureAwait(false)).Trim();
                    await Task.Run(() => processo.WaitForExit()).ConfigureAwait(false);

                    // Fermato da noi, oppure perche' ha superato il tempo massimo
                    segnale.ThrowIfCancellationRequested();
                    if (limite.IsCancellationRequested)
                    {
                        throw new TimeoutException($"{programma} non ha finito entro {minutiMassimi} minuti ed è stato fermato.");
                    }
                    if (processo.ExitCode == 0)
                    {
                        return stampato;
                    }
                    // 9009 = su Windows c'e' solo il finto "python" che apre il Microsoft Store: e' come se non ci fosse
                    if (processo.ExitCode == 9009)
                    {
                        throw new ProgrammaNonTrovato(programma);
                    }
                    // Altri errori: la spiegazione sta in quello che il programma ha scritto. Opengrep, con --json,
                    // la mette nell'uscita normale invece che in quella degli errori
                    var dettagli = lamentele.Length > 0 ? lamentele : stampato.Trim();
                    throw new InvalidOperationException($"{programma} è terminato con un errore ({processo.ExitCode}): "
                        + dettagli.Substring(0, Math.Min(dettagli.Length, 2000)));
                }
            }
        }

        // Cerca il programma SOLO nelle cartelle dei programmi. Se lo facesse Windows guarderebbe prima nella cartella
        // corrente, che puo' essere il progetto aperto: un opengrep.exe finto messo li' dentro verrebbe eseguito
        public static string Trova(string programma)
        {
            if (Path.IsPathRooted(programma))
            {
                return File.Exists(programma) ? programma : null;
            }
            if (programma.IndexOfAny(new[] { '/', '\\' }) >= 0)
            {
                return null;    // percorso a meta': non si sa rispetto a cosa
            }
            var nome = Windows && !programma.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? programma + ".exe" : programma;
            return Cartelle().Concat(CartelleSolite()).Select(cartella => Path.Combine(cartella, nome)).FirstOrDefault(File.Exists);
        }

        // Le cartelle del PATH. Si rilegge anche quello salvato in Windows: cosi' un programma appena installato
        // si trova senza riavviare Visual Studio
        private static IEnumerable<string> Cartelle()
        {
            var elenchi = new List<string> { Environment.GetEnvironmentVariable("PATH") };
            if (Windows)
            {
                elenchi.Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
                elenchi.Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
            }
            return elenchi.Where(elenco => elenco != null)
                .SelectMany(elenco => elenco.Split(Path.PathSeparator))
                .Select(cartella => Environment.ExpandEnvironmentVariables(cartella.Trim().Trim('"')))
                .Where(Valida)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static bool Valida(string cartella)
        {
            return cartella.Length > 0 && cartella.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(cartella);
        }

        // Dove pip e winget mettono i programmi anche quando non aggiungono la cartella al PATH
        private static IEnumerable<string> CartelleSolite()
        {
            if (!Windows)
            {
                yield break;
            }
            var locale = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var utente = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            yield return Path.Combine(locale, "Microsoft", "WinGet", "Links");
            foreach (var radice in new[] { Path.Combine(utente, "Python"), Path.Combine(locale, "Programs", "Python") })
            {
                if (!Directory.Exists(radice))
                {
                    continue;
                }
                foreach (var versione in Directory.GetDirectories(radice, "Python3*").OrderByDescending(nome => nome))
                {
                    yield return Path.Combine(versione, "Scripts");
                    yield return versione;
                }
            }
        }

        // Scrive un argomento tra virgolette con le regole di Windows: le barre \ prima di una virgoletta si raddoppiano
        private static string Virgolette(string argomento)
        {
            var testo = new StringBuilder("\"");
            var barre = 0;
            foreach (var lettera in argomento)
            {
                if (lettera == '\\')
                {
                    barre++;
                    continue;
                }
                testo.Append('\\', lettera == '"' ? barre * 2 + 1 : barre).Append(lettera);
                barre = 0;
            }
            return testo.Append('\\', barre * 2).Append('"').ToString();
        }

        // Opengrep avvia a sua volta altri programmi. Windows li puo' chiudere tutti insieme solo se stanno in un "job":
        // cosi' non ne resta nessuno acceso quando si ferma un controllo o si chiude Visual Studio
        private sealed class Gruppo : IDisposable
        {
            private IntPtr _job;
            private readonly object _blocco = new object();

            public void Aggiungi(Process processo)
            {
                if (!Windows)
                {
                    return;
                }
                _job = CreateJobObject(IntPtr.Zero, null);
                var limiti = new LimitiEstesi();
                limiti.Base.LimitFlags = 0x2000;    // chiudi i programmi quando si chiude il job
                SetInformationJobObject(_job, 9, ref limiti, Marshal.SizeOf(typeof(LimitiEstesi)));
                try
                {
                    AssignProcessToJobObject(_job, processo.Handle);
                }
                catch (InvalidOperationException)
                {
                    // E' gia' finito: non c'e' niente da tenere sotto controllo
                }
            }

            public void Termina(Process processo)
            {
                lock (_blocco)
                {
                    if (_job != IntPtr.Zero)
                    {
                        TerminateJobObject(_job, 1);
                    }
                }
                try
                {
                    processo.Kill();
                }
                catch (Exception errore) when (errore is InvalidOperationException || errore is System.ComponentModel.Win32Exception)
                {
                    // Era gia' finito
                }
            }

            public void Dispose()
            {
                lock (_blocco)
                {
                    if (_job != IntPtr.Zero)
                    {
                        CloseHandle(_job);
                        _job = IntPtr.Zero;
                    }
                }
            }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr CreateJobObject(IntPtr sicurezza, string nome);

            [DllImport("kernel32.dll")]
            private static extern bool SetInformationJobObject(IntPtr job, int tipo, ref LimitiEstesi dati, int lunghezza);

            [DllImport("kernel32.dll")]
            private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processo);

            [DllImport("kernel32.dll")]
            private static extern bool TerminateJobObject(IntPtr job, uint codice);

            [DllImport("kernel32.dll")]
            private static extern bool CloseHandle(IntPtr maniglia);

            // Strutture di Windows: ordine e tipi dei campi non si possono cambiare
            [StructLayout(LayoutKind.Sequential)]
            private struct LimitiBase
            {
                public long PerProcessUserTimeLimit;
                public long PerJobUserTimeLimit;
                public uint LimitFlags;
                public UIntPtr MinimumWorkingSetSize;
                public UIntPtr MaximumWorkingSetSize;
                public uint ActiveProcessLimit;
                public UIntPtr Affinity;
                public uint PriorityClass;
                public uint SchedulingClass;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Contatori
            {
                public ulong ReadOperationCount;
                public ulong WriteOperationCount;
                public ulong OtherOperationCount;
                public ulong ReadTransferCount;
                public ulong WriteTransferCount;
                public ulong OtherTransferCount;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct LimitiEstesi
            {
                public LimitiBase Base;
                public Contatori Io;
                public UIntPtr ProcessMemoryLimit;
                public UIntPtr JobMemoryLimit;
                public UIntPtr PeakProcessMemoryUsed;
                public UIntPtr PeakJobMemoryUsed;
            }
        }
    }
}
