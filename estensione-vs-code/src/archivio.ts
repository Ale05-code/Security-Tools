// L'ARCHIVIO DELLE SEGNALAZIONI: ricorda cosa e' stato trovato in ogni file e decide cosa mostrare.
//
// Sottolineature, scheda "Sicurezza" e barra in basso leggono tutte da qui, quindi non possono dire cose
// diverse. I problemi nascosti (ignorati o sotto la gravita' minima) restano in archivio: si possono
// rimostrare subito, senza rifare il controllo.

import { createHash } from 'node:crypto';
import * as fs from 'node:fs/promises';
import * as vscode from 'vscode';
import { Gravita, Problema } from './controllo';

// Colore delle sottolineature: ERROR rosso, WARNING giallo, INFO blu
const COLORI: Record<Gravita, vscode.DiagnosticSeverity> = {
  ERROR: vscode.DiagnosticSeverity.Error,
  WARNING: vscode.DiagnosticSeverity.Warning,
  INFO: vscode.DiagnosticSeverity.Information
};

// Serve a confrontare due gravita': numero piu' alto = piu' grave
const PESO: Record<Gravita, number> = { INFO: 0, WARNING: 1, ERROR: 2 };

// Nome con cui VS Code conserva l'elenco delle segnalazioni ignorate
const CHIAVE_IGNORATE = 'ignorate';

// Un problema pronto da mostrare
export interface Segnalazione {
  uri: vscode.Uri;
  problema: Problema;
  sottolineatura: vscode.Diagnostic;
  firma: string;      // lo riconosce anche dopo un nuovo controllo: serve per "Ignora"
}

// Quello che si ricorda di un file controllato
interface FileControllato {
  uri: vscode.Uri;
  tutte: Segnalazione[];    // anche quelle nascoste
  impronta: string;         // riassunto del testo controllato: dice se il file e' cambiato
  resta: boolean;           // true = trovato controllando piu' file insieme: resta in elenco anche da chiuso
}

export class Archivio {
  private readonly file = new Map<string, FileControllato>();
  private ignorate: Set<string>;

  // Il "campanello": avvisa elenco e barra che qualcosa e' cambiato
  private readonly cambiato = new vscode.EventEmitter<void>();
  readonly quandoCambia = this.cambiato.event;

  // 'memoria' e' lo spazio che VS Code riserva all'estensione per QUESTO progetto, sul PC dell'utente:
  // non crea file nel progetto, quindi le segnalazioni ignorate non finiscono in git ne' nella pipeline
  constructor(
    private readonly sottolineature: vscode.DiagnosticCollection,
    private readonly memoria: vscode.Memento
  ) {
    this.ignorate = new Set(memoria.get<string[]>(CHIAVE_IGNORATE, []));
  }


  // SCRIVERE

  // Salva il risultato di un controllo. Sostituisce quello precedente: i problemi corretti spariscono da soli
  registra(uri: vscode.Uri, testo: string, problemi: Problema[], resta: boolean): void {
    const righe = testo.split(/\r\n|\r|\n/);
    this.file.set(uri.toString(), {
      uri,
      impronta: impronta(testo),
      resta: resta || (this.file.get(uri.toString())?.resta ?? false),
      tutte: problemi.map((problema) => {
        const sottolineatura = new vscode.Diagnostic(
          zonaDaSottolineare(righe, problema), problema.messaggio, COLORI[problema.gravita]
        );
        sottolineatura.source = 'Security Tools';
        sottolineatura.code = problema.regola;
        return { uri, problema, sottolineatura, firma: firma(uri, righe, problema) };
      })
    });
    this.ridisegna(uri);
  }

  // Dimentica un file
  togli(uri: vscode.Uri): void {
    if (this.file.delete(uri.toString())) {
      this.sottolineature.delete(uri);
      this.cambiato.fire();
    }
  }

  // Dimentica un file o tutto quello che c'e' in una cartella: serve quando vengono cancellati o rinominati
  togliPercorso(uri: vscode.Uri): void {
    for (const voce of [...this.file.values()]) {
      if (voce.uri.path === uri.path || voce.uri.path.startsWith(`${uri.path}/`)) {
        this.togli(voce.uri);
      }
    }
  }

  // Dimentica i file che sul disco non ci sono piu', comunque siano stati eliminati. Restituisce quali erano
  async togliSpariti(): Promise<vscode.Uri[]> {
    const voci = [...this.file.entries()];
    const presenti = await Promise.all(voci.map(([, { uri }]) => esiste(uri)));
    // Se intanto il file e' stato ricontrollato, la voce e' un'altra: quella non si tocca
    const spariti = voci.filter(([chiave, voce], numero) => !presenti[numero] && this.file.get(chiave) === voce);
    for (const [chiave, { uri }] of spariti) {
      this.file.delete(chiave);
      this.sottolineature.delete(uri);
    }
    if (spariti.length > 0) {
      this.cambiato.fire();
    }
    return spariti.map(([, { uri }]) => uri);
  }

  // Dimentica tutto (ma non le segnalazioni ignorate)
  svuota(): void {
    this.file.clear();
    this.sottolineature.clear();
    this.cambiato.fire();
  }


  // IGNORARE: nasconde una segnalazione solo su questo PC. La pipeline continua a mostrarla

  async ignora(segnalazione: Segnalazione): Promise<void> {
    this.ignorate.add(segnalazione.firma);
    this.ridisegna(segnalazione.uri);
    await this.memoria.update(CHIAVE_IGNORATE, [...this.ignorate]);
  }

  // Annulla: una sola segnalazione, oppure tutte quelle del progetto
  async ripristina(segnalazione?: Segnalazione): Promise<void> {
    if (segnalazione) {
      this.ignorate.delete(segnalazione.firma);
    } else {
      this.ignorate.clear();
    }
    this.ridisegnaTutto();
    await this.memoria.update(CHIAVE_IGNORATE, [...this.ignorate]);
  }

  quanteIgnorate(): number {
    return this.ignorate.size;
  }


  // LEGGERE

  // Le segnalazioni da mostrare di un file: non ignorate e abbastanza gravi
  visibili(uri: vscode.Uri): Segnalazione[] {
    const minima = vscode.workspace.getConfiguration('securityTools', uri).get<Gravita>('gravitaMinima', 'INFO');
    return (this.file.get(uri.toString())?.tutte ?? []).filter((segnalazione) =>
      !this.ignorate.has(segnalazione.firma) && PESO[segnalazione.problema.gravita] >= (PESO[minima] ?? 0));
  }

  // I file che hanno almeno una segnalazione da mostrare
  fileConSegnalazioni(): { uri: vscode.Uri; segnalazioni: Segnalazione[] }[] {
    return [...this.file.values()]
      .map(({ uri }) => ({ uri, segnalazioni: this.visibili(uri) }))
      .filter(({ segnalazioni }) => segnalazioni.length > 0);
  }

  // Quante segnalazioni esistono ma non si vedono. Va sempre detto all'utente: un elenco vuoto
  // perche' e' tutto nascosto sembrerebbe un file sicuro
  quanteNascoste(uri?: vscode.Uri): number {
    return [...this.file.values()]
      .filter((voce) => !uri || voce.uri.toString() === uri.toString())
      .reduce((somma, voce) => somma + voce.tutte.length - this.visibili(voce.uri).length, 0);
  }

  // Tutto quello che e' stato trovato, anche le segnalazioni nascoste, per il report in JSON.
  // Non contiene pezzi di codice: cosi' nel file non finiscono password o chiavi
  rapporto() {
    return [...this.file.values()].flatMap(({ uri, tutte }) => {
      const visibili = new Set(this.visibili(uri));
      return tutte.map((segnalazione) => ({
        file: vscode.workspace.asRelativePath(uri, false),
        riga: segnalazione.problema.riga,
        gravita: segnalazione.problema.gravita,
        regola: segnalazione.problema.regola,
        messaggio: segnalazione.problema.messaggio,
        cwe: segnalazione.problema.cwe,
        stato: visibili.has(segnalazione) ? 'visibile'
          : this.ignorate.has(segnalazione.firma) ? 'ignorata' : 'nascosta dal filtro'
      }));
    }).sort((a, b) => PESO[b.gravita] - PESO[a.gravita] || a.file.localeCompare(b.file) || a.riga - b.riga);
  }

  controllato(uri: vscode.Uri): boolean {
    return this.file.has(uri.toString());
  }

  restaDaChiuso(uri: vscode.Uri): boolean {
    return this.file.get(uri.toString())?.resta ?? false;
  }

  // true se il testo e' ancora quello controllato: solo allora le righe corrispondono
  aggiornato(uri: vscode.Uri, testo: string): boolean {
    return this.file.get(uri.toString())?.impronta === impronta(testo);
  }

  // Ritrova la nostra segnalazione partendo da una sottolineatura di VS Code. VS Code ne passa una COPIA,
  // quindi si confronta il contenuto. La riga puo' essersi spostata: se non combacia va bene la stessa regola
  trova(uri: vscode.Uri, sottolineatura: vscode.Diagnostic): Segnalazione | undefined {
    const uguali = this.visibili(uri).filter(({ problema }) =>
      problema.regola === sottolineatura.code && problema.messaggio === sottolineatura.message);
    return uguali.find((segnalazione) =>
      segnalazione.sottolineatura.range.start.line === sottolineatura.range.start.line) ?? uguali[0];
  }


  // DISEGNARE le sottolineature

  private ridisegna(uri: vscode.Uri): void {
    this.sottolineature.set(uri, this.visibili(uri).map(({ sottolineatura }) => sottolineatura));
    this.cambiato.fire();
  }

  ridisegnaTutto(): void {
    for (const { uri } of this.file.values()) {
      this.sottolineature.set(uri, this.visibili(uri).map(({ sottolineatura }) => sottolineatura));
    }
    this.cambiato.fire();
  }
}


// FUNZIONI DI APPOGGIO

// false solo se il file manca davvero: se non si riesce a leggerlo per altri motivi, le segnalazioni restano
export async function esiste(uri: vscode.Uri): Promise<boolean> {
  try {
    await fs.stat(uri.fsPath);
    return true;
  } catch (errore) {
    return !['ENOENT', 'ENOTDIR'].includes((errore as NodeJS.ErrnoException).code ?? '');
  }
}

// "1 nascosta", "3 nascoste", oppure niente se sono zero
export function testoNascoste(quante: number): string {
  return quante === 0 ? '' : quante === 1 ? '1 nascosta' : `${quante} nascoste`;
}

// Tiene solo lettere, numeri e simboli semplici. Cosi' lo stesso file letto dal disco o dall'editor da' lo stesso
// risultato anche se cambiano gli a capo o la codifica: le vecchie .aspx spesso non sono in UTF-8
function semplifica(testo: string): string {
  return testo.replace(/[^\x21-\x7e]+/g, '');
}

// Un codice corto che riassume un testo: testi diversi danno codici diversi
function impronta(testo: string): string {
  return createHash('sha256').update(semplifica(testo)).digest('hex').slice(0, 20);
}

// Riconosce una segnalazione da file, regola e testo della riga con le due vicine, NON dal numero di riga:
// cosi' resta ignorata anche se si aggiungono righe sopra. Se invece il codice li' intorno cambia, la segnalazione
// ricompare: meglio un avviso in piu' che nascondere un problema nuovo
function firma(uri: vscode.Uri, righe: string[], problema: Problema): string {
  const numero = problema.riga - 1;
  const piena = (riga: string) => riga.trim() !== '';
  const sopra = righe.slice(0, numero).reverse().find(piena) ?? '';
  const sotto = righe.slice(problema.rigaFine).find(piena) ?? '';
  const pezzo = [sopra, ...righe.slice(numero, problema.rigaFine), sotto].map(semplifica).join('\n');
  const codice = createHash('sha256').update(pezzo).digest('hex').slice(0, 20);
  return `${vscode.workspace.asRelativePath(uri)}|${problema.regola}|${codice}`;
}

// Da righe e colonne di Opengrep (che partono da 1) alla zona dell'editor (che parte da 0)
function zonaDaSottolineare(righe: string[], problema: Problema): vscode.Range {
  // Il limite serve solo per sicurezza, se la riga non esistesse
  const numero = Math.min(Math.max(problema.riga - 1, 0), righe.length - 1);
  const testo = righe[numero];

  // Tutta la riga, senza gli spazi iniziali, per le pagine tradotte
  const interaRiga = new vscode.Range(numero, testo.length - testo.trimStart().length, numero, testo.length);
  if (problema.rigaIntera) {
    return interaRiga;
  }

  // Altrimenti solo il pezzo indicato. Se il problema occupa piu' righe ci si ferma alla prima,
  // per non sottolineare mezzo file
  const inizio = Math.min(problema.colonna - 1, testo.length);
  const fine = problema.rigaFine === problema.riga
    ? Math.min(problema.colonnaFine - 1, testo.length)
    : testo.length;
  return fine > inizio ? new vscode.Range(numero, inizio, numero, fine) : interaRiga;
}
