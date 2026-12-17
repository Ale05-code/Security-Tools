// COSA E' APERTO IN VISUAL STUDIO: la soluzione, i progetti, il file che si guarda, la voce scelta in Esplora soluzioni.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EnvDTE;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace SecurityTools
{
    internal static class Progetto
    {
        // La cartella della soluzione, o quella aperta con "Apri cartella". null se non c'e' niente di aperto
        public static string Radice()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Package.GetGlobalService(typeof(SVsSolution)) is IVsSolution soluzione
                && ErrorHandler.Succeeded(soluzione.GetSolutionInfo(out var cartella, out _, out _))
                && !string.IsNullOrEmpty(cartella) && Directory.Exists(cartella) ? cartella : null;
        }

        // Le cartelle da controllare: quella della soluzione e quelle dei progetti che stanno fuori.
        // Con i siti web capita spesso: il file .sln sta in Documenti e il sito da un'altra parte
        public static List<string> Cartelle()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var cartelle = new List<string>();
            var radice = Radice();
            if (radice != null)
            {
                cartelle.Add(radice);
            }
            var tutti = Guid.Empty;
            if (Package.GetGlobalService(typeof(SVsSolution)) is IVsSolution soluzione
                && ErrorHandler.Succeeded(soluzione.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, ref tutti, out var progetti)))
            {
                var uno = new IVsHierarchy[1];
                while (progetti.Next(1, uno, out var presi) == VSConstants.S_OK && presi == 1)
                {
                    if (ErrorHandler.Succeeded(uno[0].GetProperty(VSConstants.VSITEMID_ROOT, (int)__VSHPROPID.VSHPROPID_ProjectDir, out var valore))
                        && valore is string cartella && Path.IsPathRooted(cartella) && Directory.Exists(cartella))
                    {
                        cartelle.Add(cartella);
                    }
                }
            }
            // Si tolgono quelle che stanno gia' dentro un'altra
            string ConBarra(string cartella) => cartella.TrimEnd('\\') + "\\";
            return cartelle.Distinct(StringComparer.OrdinalIgnoreCase).Where(cartella => !cartelle.Any(altra =>
                ConBarra(cartella).Length > ConBarra(altra).Length
                && ConBarra(cartella).StartsWith(ConBarra(altra), StringComparison.OrdinalIgnoreCase))).ToList();
        }

        public static string FileAperto()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return (Package.GetGlobalService(typeof(DTE)) as DTE)?.ActiveDocument?.FullName;
            }
            catch (ArgumentException)
            {
                return null;    // la finestra aperta non e' un file, per esempio le proprieta' del progetto
            }
        }

        // I percorsi delle voci scelte in Esplora soluzioni, su cui si e' premuto il tasto destro
        public static List<string> Scelti()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var scelti = new List<string>();
            var dte = Package.GetGlobalService(typeof(DTE)) as DTE;
            foreach (SelectedItem voce in dte?.SelectedItems ?? Enumerable.Empty<SelectedItem>() as System.Collections.IEnumerable)
            {
                var percorso = voce.ProjectItem != null ? voce.ProjectItem.FileNames[1]
                    : voce.Project != null ? voce.Project.FullName
                    : Radice();    // la riga in cima: la soluzione
                if (!string.IsNullOrEmpty(percorso))
                {
                    scelti.Add(percorso);
                }
            }
            return scelti;
        }
    }
}
