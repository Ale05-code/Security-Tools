// QUALI FILE CONTROLLARE quando se ne controllano tanti insieme: una cartella, o i file modificati in git.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SecurityTools
{
    public static class Raccolta
    {
        // Librerie compresse: si saltano come fa la pipeline (azure-pipelines.yml)
        private static readonly Regex Compressi = new Regex(@"\.(min|bundle)\.js$", RegexOptions.IgnoreCase);

        // File che non sono testo: immagini, font, documenti, archivi, programmi. Non c'e' niente da leggere
        private static readonly Regex NonTesto = new Regex(@"\.(png|jpe?g|gif|bmp|ico|webp|tiff?|psd|mp[34]|wav|avi|mov|webm|"
            + @"woff2?|ttf|otf|eot|pdf|docx?|xlsx?|pptx?|zip|7z|rar|gz|tar|vsix|nupkg|jar|dll|exe|pdb|so|dylib|bin|class|pyc|"
            + @"mdf|ldf|bak|cache|suo)$", RegexOptions.IgnoreCase);

        // Sempre ignorate: contengono file di servizio di git e di Visual Studio
        private static readonly string[] SempreIgnorate = { ".git", ".vs" };

        // true se il file sta in una delle cartelle ignorate, a qualsiasi livello. 'relativo' e' il percorso dentro il progetto.
        // Le barre in testa e in coda servono a confrontare nomi interi: 'lib' deve trovare '/lib/' ma non '/libri/'
        public static bool InCartellaIgnorata(string relativo, IEnumerable<string> ignorate)
        {
            var percorso = "/" + relativo.Replace('\\', '/');
            percorso = percorso.Substring(0, percorso.LastIndexOf('/') + 1).ToLowerInvariant();
            return SempreIgnorate.Concat(ignorate)
                .Select(cartella => cartella.Trim().Replace('\\', '/').Trim('/').ToLowerInvariant())
                .Any(cartella => cartella.Length > 0 && percorso.Contains("/" + cartella + "/"));
        }

        // Tiene solo i file che ha senso controllare
        private static bool DaControllare(string percorso, Func<string, string> relativo, string[] ignorate)
        {
            return !NonTesto.IsMatch(percorso) && !Compressi.IsMatch(percorso) && !InCartellaIgnorata(relativo(percorso), ignorate);
        }

        // UNA CARTELLA, con tutte le sue sottocartelle. Le cartelle ignorate non si aprono nemmeno:
        // node_modules puo' contenere decine di migliaia di file
        public static List<string> FileNellaCartella(string cartella, Func<string, string> relativo, string[] ignorate)
        {
            var trovati = new List<string>();
            var daAprire = new Stack<string>(new[] { cartella });
            while (daAprire.Count > 0)
            {
                var corrente = daAprire.Pop();
                try
                {
                    trovati.AddRange(Directory.GetFiles(corrente).Where(file => DaControllare(file, relativo, ignorate)));
                    foreach (var sotto in Directory.GetDirectories(corrente))
                    {
                        // I collegamenti ad altre cartelle si saltano: potrebbero girare in tondo
                        if ((File.GetAttributes(sotto) & FileAttributes.ReparsePoint) == 0
                            && !InCartellaIgnorata(relativo(sotto) + "/", ignorate))
                        {
                            daAprire.Push(sotto);
                        }
                    }
                }
                catch (Exception errore) when (errore is IOException || errore is UnauthorizedAccessException)
                {
                    // Cartella sparita o senza permesso: si va avanti con le altre
                }
            }
            trovati.Sort(StringComparer.OrdinalIgnoreCase);
            return trovati;
        }

        // I FILE MODIFICATI rispetto all'ultimo commit, compresi quelli nuovi. Restituisce null se il progetto non usa git
        public static async Task<List<string>> FileModificatiAsync(string cartella, string git, Func<string, string> relativo,
            string[] ignorate, CancellationToken segnale)
        {
            string radice, elenco;
            try
            {
                radice = (await Programma.LanciaAsync(git, new[] { "rev-parse", "--show-toplevel" }, cartella, segnale)
                    .ConfigureAwait(false)).Trim();
                // fsmonitor spento: e' un programma che il progetto puo' far partire da solo
                elenco = await Programma.LanciaAsync(git, new[]
                {
                    "-c", "core.fsmonitor=false", "status", "--porcelain=v1", "-z", "--untracked-files=all"
                }, radice, segnale).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            // Ogni voce e' "XY percorso". Per i file rinominati (R) o copiati (C) la voce dopo e' il nome vecchio: si salta
            var voci = elenco.Split('\0');
            var trovati = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var numero = 0; numero < voci.Length; numero++)
            {
                if (voci[numero].Length < 4)
                {
                    continue;
                }
                var percorso = Path.GetFullPath(Path.Combine(radice, voci[numero].Substring(3)));
                // I file cancellati compaiono tra le modifiche ma non si possono leggere
                if (File.Exists(percorso) && DaControllare(percorso, relativo, ignorate))
                {
                    trovati.Add(percorso);
                }
                if (voci[numero][0] == 'R' || voci[numero][0] == 'C')
                {
                    numero++;
                }
            }
            return trovati.ToList();
        }

        // LEGGERE UN FILE dal disco. Alcuni file creati su Windows sono in UTF-16 (iniziano con FF FE):
        // ReadAllText li riconosce da solo, gli altri si leggono come UTF-8
        public static string LeggiTesto(string percorso) => File.ReadAllText(percorso, Encoding.UTF8);
    }
}
