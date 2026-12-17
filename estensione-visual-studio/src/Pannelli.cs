// LE TRE FINESTRE DELL'ESTENSIONE. Si possono spostare e agganciare dove si vuole, come tutte quelle di Visual Studio.

using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;

namespace SecurityTools
{
    // Di lato: pulsanti e segnalazioni
    [Guid("5d0a3f3e-41a8-4d0e-9a57-5a0f0f6c2b11")]
    public sealed class PannelloLaterale : ToolWindowPane
    {
        public PannelloLaterale() : base(null)
        {
            Caption = "Security Tools";
            BitmapImageMoniker = KnownMonikers.StatusSecurityOK;
            Content = new Elenco(true);
        }
    }

    // In basso, accanto all'Elenco errori: solo le segnalazioni
    [Guid("8c1e6d24-7b1f-4f53-8f0b-2f6f6a4f7c22")]
    public sealed class SchedaSicurezza : ToolWindowPane
    {
        public SchedaSicurezza() : base(null)
        {
            Caption = "Sicurezza";
            BitmapImageMoniker = KnownMonikers.StatusSecurityOK;
            Content = new Elenco(false);
        }
    }

    // "Come si corregge" e la guida all'installazione
    [Guid("e2b7f9a0-0c6d-4d7c-b0f5-9b3d1c8e6d33")]
    public sealed class RiquadroDettagli : ToolWindowPane
    {
        internal Dettagli Dettagli { get; } = new Dettagli();

        public RiquadroDettagli() : base(null)
        {
            Caption = "Come si corregge";
            BitmapImageMoniker = KnownMonikers.StatusHelp;
            Content = Dettagli;
        }
    }
}
