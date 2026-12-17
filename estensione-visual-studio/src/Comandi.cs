// I NUMERI DEI COMANDI E DEI MENU: devono essere uguali a quelli in fondo a Comandi.vsct.

using System;

namespace SecurityTools
{
    internal static class Comandi
    {
        public const string Pacchetto = "6f1d2a0e-6f0b-4b0e-9d0b-3c8a7b1e5f42";
        public static readonly Guid Gruppo = new Guid("a3b0c5de-2f5c-4a0f-8a51-5b7e0c9d1f63");

        public const int ControllaFile = 0x0100;
        public const int ControllaModificati = 0x0101;
        public const int ControllaCartella = 0x0102;
        public const int FiltroTutte = 0x0103;
        public const int FiltroRosseGialle = 0x0104;
        public const int FiltroRosse = 0x0105;
        public const int CancellaSegnalazioni = 0x0106;
        public const int RipristinaIgnorate = 0x0107;
        public const int VerificaInstallazione = 0x0108;
        public const int MostraRegistro = 0x0109;
        public const int ApriPannello = 0x010A;
        public const int ApriElenco = 0x010B;
        public const int ComeSiCorregge = 0x010C;
        public const int Ignora = 0x010D;
        public const int Ricontrolla = 0x010E;
        public const int ControllaDalCodice = 0x010F;
        public const int ControllaSceltoFile = 0x0110;
        public const int ControllaSceltaCartella = 0x0111;

        public const int ContestoFiltro = 0x1002;
        public const int ContestoSegnalazione = 0x1003;
        public const int ContestoFile = 0x1004;
        public const int ContestoAltro = 0x1005;
    }
}
