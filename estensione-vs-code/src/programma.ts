// LANCIARE UN PROGRAMMA ESTERNO (Opengrep, Gitleaks o Python) e leggere quello che stampa.

import { execFile } from 'node:child_process';

// Errore dedicato al caso piu' frequente: il programma non e' installato.
// Averlo separato permette di mostrare un messaggio utile invece di uno tecnico
export class ProgrammaNonTrovato extends Error {
  constructor(public readonly programma: string) {
    super(`"${programma}" non è installato o non si trova.`);
  }
}

// Lancia il programma, aspetta che finisca e restituisce il testo stampato.
// 'segnale' serve a fermarlo a meta', per esempio se il file viene salvato di nuovo.
// 'minutiMassimi' e' il limite oltre il quale viene fermato: serve piu' alto quando i file sono tanti.
export function lancia(
  programma: string,
  argomenti: string[],
  cartella: string,
  segnale: AbortSignal,
  minutiMassimi = 2
): Promise<string> {
  return new Promise((riuscito, fallito) => {
    // execFile riceve gli argomenti in una LISTA e non passa dal terminale: un file dal nome malizioso
    // non puo' far eseguire altri comandi
    execFile(programma, argomenti, {
      cwd: cartella,
      signal: segnale,
      timeout: minutiMassimi * 60_000,
      maxBuffer: 50 * 1024 * 1024,    // fino a 50 MB di risposta
      windowsHide: true,              // su Windows non apre la finestra nera del terminale
      env: {
        ...process.env,
        PYTHONUTF8: '1',              // su Windows evita errori con le lettere accentate
        PYTHONIOENCODING: 'utf-8'
      }
    }, (errore, uscita, errori) => {
      // Nessun errore: si restituisce il testo stampato
      if (!errore) {
        riuscito(uscita);
        return;
      }
      // ENOENT = il programma non esiste sul PC. 9009 = su Windows c'e' solo il finto "python" che
      // apre il Microsoft Store: per noi e' la stessa cosa
      if (errore.code === 'ENOENT' || Number(errore.code) === 9009) {
        fallito(new ProgrammaNonTrovato(programma));
        return;
      }
      // Fermato da noi: si passa l'errore cosi' com'e', chi chiama sa riconoscerlo
      if (segnale.aborted) {
        fallito(errore);
        return;
      }
      // Fermato perche' ha superato il tempo massimo
      if (errore.killed) {
        fallito(new Error(`${programma} non ha finito entro ${minutiMassimi} minuti ed è stato fermato.`));
        return;
      }
      // Altri errori: la spiegazione sta in quello che il programma ha scritto. Opengrep, con --json,
      // la mette nell'uscita normale invece che in quella degli errori
      const dettagli = (errori.trim() || uscita.trim() || errore.message).slice(0, 2000);
      fallito(new Error(`${programma} è terminato con un errore: ${dettagli}`));
    });
  });
}
