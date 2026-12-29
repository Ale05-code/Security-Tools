// LE SCHEDE "COME SI CORREGGE": una per ognuna delle nostre regole.
//
// I testi NON si scrivono qui: stanno in estensione-vs-code/src/schede.ts, cosi' le due estensioni dicono le stesse cose.
// script/crea-schede.js li copia in schede.json, che finisce dentro questa estensione.

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace SecurityTools
{
    public sealed class Scheda
    {
        public string Titolo;       // nome semplice del problema
        public string Rischio;      // cosa puo' succedere se non si corregge
        public string Rimedio;      // cosa fare
        public string Sbagliato;    // esempio di codice pericoloso
        public string Corretto;     // lo stesso esempio, corretto
    }

    public static class Schede
    {
        private static readonly Dictionary<string, Scheda> Tutte = Leggi();

        private static Dictionary<string, Scheda> Leggi()
        {
            using (var dati = typeof(Schede).Assembly.GetManifestResourceStream("schede.json"))
            using (var lettore = new StreamReader(dati))
            {
                return JsonConvert.DeserializeObject<Dictionary<string, Scheda>>(lettore.ReadToEnd());
            }
        }

        // La scheda di una regola, oppure null se non c'e' (regole standard di Opengrep).
        // Per i segreti trovati da Gitleaks ce n'e' una sola, uguale per tutti
        public static Scheda Di(string regola)
        {
            return Tutte.TryGetValue(regola, out var scheda)
                || (regola.StartsWith(Controllo.PrefissoSegreti) && Tutte.TryGetValue(Controllo.PrefissoSegreti, out scheda))
                ? scheda : null;
        }
    }
}
