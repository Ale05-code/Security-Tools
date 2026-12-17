// LE SEGNALAZIONI NELL'ELENCO ERRORI di Visual Studio, insieme agli errori di compilazione.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace SecurityTools
{
    internal sealed class ElencoErrori : IDisposable
    {
        private readonly ErrorListProvider _elenco;

        public ElencoErrori(IServiceProvider servizi)
        {
            _elenco = new ErrorListProvider(servizi) { ProviderName = "Security Tools", ProviderGuid = new Guid(Comandi.Pacchetto) };
        }

        // Riscrive tutto: va chiamata quando cambia l'archivio
        public void Disegna()
        {
            _elenco.SuspendRefresh();
            try
            {
                _elenco.Tasks.Clear();
                foreach (var segnalazione in Stato.Archivio.FileConSegnalazioni().SelectMany(voce => voce.Segnalazioni))
                {
                    var problema = segnalazione.Problema;
                    var voce = new ErrorTask
                    {
                        Category = TaskCategory.CodeSense,
                        ErrorCategory = problema.Gravita == Gravita.ERROR ? TaskErrorCategory.Error
                            : problema.Gravita == Gravita.WARNING ? TaskErrorCategory.Warning : TaskErrorCategory.Message,
                        Text = $"Security Tools: {Regex.Replace(problema.Messaggio, @"\s+", " ")} [{problema.Regola}]",
                        Document = segnalazione.Percorso,
                        Line = problema.Riga - 1,          // Visual Studio conta da 0
                        Column = problema.Colonna - 1
                    };
                    voce.Navigate += (chi, evento) => Stato.Controllore?.VaiA(segnalazione);
                    _elenco.Tasks.Add(voce);
                }
            }
            finally
            {
                _elenco.ResumeRefresh();
            }
        }

        public void Dispose() => _elenco.Dispose();
    }
}
