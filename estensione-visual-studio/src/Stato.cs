// QUELLO CHE TUTTE LE PARTI CONDIVIDONO. L'editor si apre prima che l'estensione abbia finito di accendersi:
// archivio e fasi ci sono da subito, il controllore arriva dopo (per questo chi lo usa scrive Controllore?.)

namespace SecurityTools
{
    internal static class Stato
    {
        public static readonly Archivio Archivio = new Archivio();
        public static readonly Fasi Fasi = new Fasi();
        public static Controllore Controllore;
    }
}
