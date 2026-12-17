// I FILE APERTI NELL'EDITOR: Visual Studio avvisa questa classe quando si apre o si chiude un file di testo.

using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace SecurityTools
{
    // Visual Studio crea da solo questa classe (grazie a [Export]) e la chiama a ogni editor aperto
    [Export(typeof(IWpfTextViewCreationListener))]
    [ContentType("text")]
    [TextViewRole(PredefinedTextViewRoles.Document)]
    internal sealed class AscoltaEditor : IWpfTextViewCreationListener
    {
        [Import]
        internal ITextDocumentFactoryService Documenti { get; set; }

        public void TextViewCreated(IWpfTextView editor)
        {
            // Un .aspx ha piu' testi uno dentro l'altro (HTML, C#, JavaScript): quello vero del file e' DocumentBuffer
            if (!Documenti.TryGetTextDocument(editor.TextDataModel.DocumentBuffer, out var documento))
            {
                return;
            }
            FileAperti.Aperto(documento);
            editor.Closed += (chi, evento) => FileAperti.Chiuso(documento);
        }
    }

    internal static class FileAperti
    {
        // Lo stesso file puo' essere aperto in due finestre: si contano
        private static readonly Dictionary<ITextDocument, int> Aperture = new Dictionary<ITextDocument, int>();

        public static event Action<ITextDocument> QuandoSiApre;
        public static event Action<string> QuandoSiChiude;

        public static void Aperto(ITextDocument documento)
        {
            Aperture.TryGetValue(documento, out var quante);
            Aperture[documento] = quante + 1;
            if (quante == 0)
            {
                QuandoSiApre?.Invoke(documento);
            }
        }

        public static void Chiuso(ITextDocument documento)
        {
            if (!Aperture.TryGetValue(documento, out var quante))
            {
                return;
            }
            if (quante > 1)
            {
                Aperture[documento] = quante - 1;
                return;
            }
            Aperture.Remove(documento);
            QuandoSiChiude?.Invoke(documento.FilePath);
        }

        // Il documento aperto con quel percorso, oppure null
        public static ITextDocument Trova(string percorso)
        {
            foreach (var documento in Aperture.Keys)
            {
                if (string.Equals(documento.FilePath, percorso, StringComparison.OrdinalIgnoreCase))
                {
                    return documento;
                }
            }
            return null;
        }
    }
}
