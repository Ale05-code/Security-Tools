// IL CONTROLLO DI UNO O PIU' FILE: prepara una copia temporanea, traduce le pagine WebForms,
// lancia Opengrep (vulnerabilita') e Gitleaks (password e chiavi) e restituisce i problemi trovati.
//
// Questo file non usa l'API di VS Code: sa solo controllare. A mostrare i risultati pensa extension.ts.

import * as fs from 'node:fs/promises';
import * as os from 'node:os';
import * as path from 'node:path';
import { lancia } from './programma';

export type Gravita = 'ERROR' | 'WARNING' | 'INFO';

// Un problema trovato. Righe e colonne partono da 1, come le scrive Opengrep
export interface Problema {
  regola: string;
  messaggio: string;
  gravita: Gravita;
  riga: number;
  colonna: number;
  rigaFine: number;
  colonnaFine: number;
  rigaIntera: boolean;   // true = la colonna non e' affidabile, va sottolineata tutta la riga
  cwe: string[];         // il codice del tipo di problema, es. "CWE-89: ..."
  link: string[];        // pagine di approfondimento indicate dalla regola
}

// Un file da controllare
export interface FileDaControllare {
  nome: string;    // solo il nome, es. Pagina.aspx
  testo: string;   // il contenuto
}

// Quello che serve per un controllo. Se i file sono piu' di uno devono essere dello stesso gruppo (vedi gruppoDi)
export interface Richiesta {
  file: FileDaControllare[];
  risorse: string;         // cartella con le regole e aspx_to_cs.py
  opengrep: string;         // comando di Opengrep
  gitleaks: string;        // comando di Gitleaks
  python: string;          // comando di Python
  regoleStandard: boolean; // usare anche le regole del registry di Semgrep
}

// Davanti al nome delle regole di Gitleaks, per distinguerle da quelle di Opengrep
export const PREFISSO_SEGRETI = 'gitleaks-';

// File piu' grandi di cosi' vengono saltati da Opengrep (stesso limite della pipeline)
const DIMENSIONE_MASSIMA = 1_000_000;

export function troppoGrande(testo: string): boolean {
  return Buffer.byteLength(testo, 'utf8') > DIMENSIONE_MASSIMA;
}

// Pagine WebForms: contengono C# che Opengrep non sa leggere, vanno tradotte
const PAGINE_WEBFORMS = new Set(['.aspx', '.ascx', '.master', '.ashx', '.asmx']);

// Raccolta mista di Opengrep per tanti linguaggi: si usa dove non c'e' una raccolta dedicata, o e' troppo piccola.
// E' piu' lenta (circa 15 secondi), per questo non si usa per tutti
const RACCOLTA_MISTA = 'p/default';

// Regole standard di Opengrep da aggiungere alle nostre, secondo il tipo di file.
// Lista vuota = si usano solo le nostre (il web.config non ha regole standard)
const REGOLE_PER_TIPO: Record<string, string[]> = {
  // .NET
  '.cs': ['p/csharp'],
  '.aspx': ['p/csharp'], '.ascx': ['p/csharp'], '.master': ['p/csharp'],
  '.ashx': ['p/csharp'], '.asmx': ['p/csharp'],
  '.config': [],
  // JavaScript e TypeScript
  '.js': ['p/javascript'], '.jsx': ['p/javascript'], '.mjs': ['p/javascript'], '.cjs': ['p/javascript'],
  '.ts': ['p/typescript', 'p/javascript'], '.tsx': ['p/typescript', 'p/javascript'],
  // Linguaggi con una raccolta dedicata
  '.php': ['p/php'],
  '.java': ['p/java'],
  '.py': ['p/python'],
  '.go': ['p/golang'],
  '.rb': ['p/ruby'],
  '.kt': ['p/kotlin'], '.kts': ['p/kotlin'],
  '.scala': ['p/scala'],
  '.rs': ['p/rust'],
  '.ml': ['p/ocaml'],
  '.cls': ['p/apex'],
  'dockerfile': ['p/dockerfile'],
  // Raccolta dedicata che da sola trova poco: si aggiunge quella mista
  '.tf': ['p/terraform', RACCOLTA_MISTA],
  '.c': ['p/c', RACCOLTA_MISTA], '.h': ['p/c', RACCOLTA_MISTA],
  '.swift': ['p/swift', RACCOLTA_MISTA],
  // Nessuna raccolta dedicata: solo quella mista
  '.cpp': [RACCOLTA_MISTA], '.cc': [RACCOLTA_MISTA], '.cxx': [RACCOLTA_MISTA],
  '.hpp': [RACCOLTA_MISTA], '.hh': [RACCOLTA_MISTA],
  '.sh': [RACCOLTA_MISTA], '.bash': [RACCOLTA_MISTA],
  '.sol': [RACCOLTA_MISTA],
  '.clj': [RACCOLTA_MISTA],
  '.lua': [RACCOLTA_MISTA],
  '.html': [RACCOLTA_MISTA], '.htm': [RACCOLTA_MISTA],
  '.yml': [RACCOLTA_MISTA], '.yaml': [RACCOLTA_MISTA],
  '.json': [RACCOLTA_MISTA]
};

// Tipi per cui Opengrep ha pochissime regole gratuite: zero segnalazioni qui NON vuol dire "file sicuro",
// e l'estensione lo scrive nella barra in basso
const POCHE_REGOLE = new Set([
  '.c', '.h', '.cpp', '.cc', '.cxx', '.hpp', '.hh', '.swift', '.sh', '.bash', '.clj', '.lua', '.html', '.htm', '.json'
]);

// Il tipo di un file: l'estensione in minuscolo. I Dockerfile non ce l'hanno, si riconoscono dal nome
function tipoDi(nomeFile: string): string {
  const nome = path.basename(nomeFile).toLowerCase();
  return nome === 'dockerfile' ? 'dockerfile' : path.extname(nome);
}

// Dice se Opengrep ha regole per un tipo di file. Per tutti gli altri (.env, .txt, .sql, ...) si cercano solo i segreti
function perOpengrep(nomeFile: string): boolean {
  return tipoDi(nomeFile) in REGOLE_PER_TIPO;
}

// Gruppo dei file in cui si cercano solo i segreti. E' un controllo molto veloce
export const SOLO_SEGRETI = 'solo segreti';

// I file con le stesse regole standard formano un gruppo e si possono controllare insieme con un solo Opengrep.
// File di gruppi diversi no: ognuno prenderebbe anche le regole degli altri, e l'elenco cambierebbe al salvataggio
export function gruppoDi(nomeFile: string): string {
  return perOpengrep(nomeFile) ? REGOLE_PER_TIPO[tipoDi(nomeFile)].join() : SOLO_SEGRETI;
}

// Pagine WebForms: servono anche a installazione.ts, perche' solo loro hanno bisogno di Python
export const ESTENSIONI_WEBFORMS = [...PAGINE_WEBFORMS].map((estensione) => estensione.slice(1));

// Controlla i file. Le nostre regole, quelle standard e Gitleaks girano in parallelo: 'alRisultato' viene chiamata
// appena uno dei tre ha finito, con TUTTI i problemi trovati fino a quel momento, divisi per file
// (il primo elenco e' del primo file, e cosi' via).
// Restituisce un avviso da mostrare se il controllo e' stato parziale, altrimenti un testo vuoto.
export async function controlla(
  richiesta: Richiesta,
  segnale: AbortSignal,
  alRisultato: (problemi: Problema[][]) => void,
  registra: (riga: string) => void
): Promise<string> {
  const tipi = richiesta.file.map((file) => tipoDi(file.nome));
  const descrizione = richiesta.file.length === 1 ? richiesta.file[0].nome : `${richiesta.file.length} file`;
  const usaOpengrep = perOpengrep(richiesta.file[0].nome);
  let avviso = !usaOpengrep ? SOLO_SEGRETI : tipi.some((tipo) => POCHE_REGOLE.has(tipo)) ? 'poche regole' : '';

  // Opengrep salterebbe i file troppo grandi senza dire niente, e sembrerebbero puliti: meglio un errore chiaro
  if (richiesta.file.some((file) => troppoGrande(file.testo))) {
    throw new Error('file più grande di 1 MB: non viene controllato.');
  }

  // PASSO 1 - Cartella temporanea, diversa a ogni controllo. Si lavora su una copia: il file vero non si tocca
  const temporanea = await fs.mkdtemp(path.join(os.tmpdir(), 'security-tools-'));
  try {
    const originale = path.join(temporanea, 'originale');
    // Ogni file sta in una cartella col suo numero (originale/0/Pagina.aspx): due file con lo stesso nome
    // non si sovrascrivono, e dal numero si risale al file quando arrivano i risultati
    for (const [numero, file] of richiesta.file.entries()) {
      const cartella = path.join(originale, String(numero));
      await fs.mkdir(cartella, { recursive: true });
      await fs.writeFile(path.join(cartella, file.nome), file.testo, 'utf8');
    }

    // PASSO 2 - Pagine WebForms: aspx_to_cs.py crea in 'tradotto' una copia in C# (Pagina.aspx.cs)
    // con gli stessi numeri di riga. Si tiene anche l'originale: serve alle regole sulle direttive <%@ Page %>
    if (tipi.some((tipo) => PAGINE_WEBFORMS.has(tipo))) {
      await lancia(richiesta.python, [
        '-I', '-X', 'utf8',     // -I = modalita' isolata: non carica moduli dalla cartella corrente
        path.join(richiesta.risorse, 'aspx_to_cs.py'), originale, path.join(temporanea, 'tradotto')
      ], temporanea, segnale);
    }

    // PASSO 3 - I gruppi di regole da lanciare
    const trovati = richiesta.file.map(() => new Map<string, Problema>());
    const minuti = richiesta.file.length === 1 ? 2 : 15;
    const eseguiGruppo = async (regole: string[]) => {
      const uscita = await lancia(richiesta.opengrep, argomentiOpengrep(regole), temporanea, segnale, minuti);
      const risposta = JSON.parse(uscita) as RispostaOpengrep;
      // Errori parziali (codice non capito, regola troppo lenta): il resto e' valido, ma va detto
      if (risposta.errors.length > 0) {
        registra(`${descrizione}: Opengrep non è riuscito a leggere tutto (${risposta.errors.length} avvisi)`);
      }
      for (const { numero, problema } of leggiRisultati(risposta)) {
        // Stessa regola sulla stessa riga = stesso problema: si tiene una volta sola
        trovati[numero]?.set(`${problema.regola}:${problema.riga}`, problema);
      }
      alRisultato(trovati.map((problemi) => [...problemi.values()]));
    };
    const gruppi: Promise<void>[] = [];
    if (usaOpengrep) {
      gruppi.push(eseguiGruppo([path.join(richiesta.risorse, 'opengrep-rules')]));
    }

    // Gitleaks: cerca password, chiavi e token in tutti i file, di qualsiasi tipo. Basta l'originale:
    // nella copia tradotta troverebbe le stesse cose una seconda volta
    const cercaSegreti = async () => {
      const rapporto = path.join(temporanea, 'gitleaks.json');
      await lancia(richiesta.gitleaks, argomentiGitleaks('originale', rapporto), temporanea, segnale, minuti);
      for (const { numero, problema } of leggiSegreti(await fs.readFile(rapporto, 'utf8'))) {
        trovati[numero]?.set(`${problema.regola}:${problema.riga}`, problema);
      }
      alRisultato(trovati.map((problemi) => [...problemi.values()]));
    };
    gruppi.push(cercaSegreti());

    // Le regole standard si scaricano da internet: se non c'e' rete si scrive nel registro e si va avanti
    const standard = usaOpengrep ? REGOLE_PER_TIPO[tipi[0]] : [];
    if (standard.length > 0 && !richiesta.regoleStandard) {
      avviso = 'solo regole interne';    // spente nelle impostazioni
    } else if (standard.length > 0) {
      gruppi.push(eseguiGruppo(standard).catch((errore: Error) => {
        avviso = 'solo regole interne';
        if (!segnale.aborted) {
          registra(`Regole standard (${standard.join(', ')}) non usate: ${errore.message}`);
        }
      }));
    }

    // PASSO 4 - Si aspettano TUTTI i gruppi anche se uno va in errore: la cartella temporanea
    // non si puo' cancellare mentre un programma la sta ancora leggendo
    const esiti = await Promise.allSettled(gruppi);
    const fallito = esiti.find((esito) => esito.status === 'rejected');
    if (fallito) {
      throw (fallito as PromiseRejectedResult).reason;
    }
    return avviso;
  } finally {
    // PASSO 5 - Pulizia, sempre: anche dopo un errore o un'interruzione.
    // Se non riesce (su Windows un file puo' restare occupato) non e' un motivo per far fallire il controllo
    await fs.rm(temporanea, { recursive: true, force: true, maxRetries: 3 }).catch(() => undefined);
  }
}

// Le opzioni di Opengrep: gli stessi limiti della pipeline (azure-pipelines.yml)
function argomentiOpengrep(regole: string[]): string[] {
  return [
    'scan',
    ...regole.flatMap((regola) => ['--config', regola]),
    // segue un dato anche da un metodo all'altro dello stesso file, come nella pipeline
    '--taint-intrafile',
    // I normali link <a href="http://..."> sono quasi sempre falsi allarmi
    '--exclude-rule', 'html.security.plaintext-http-link.plaintext-http-link',
    '--json',                         // risultati in un formato facile da leggere per un programma
    '--quiet',
    '--no-git-ignore',                // la cartella temporanea non e' un repo git
    '--timeout', '30',                // massimo 30 secondi per regola
    '--max-target-bytes', String(DIMENSIONE_MASSIMA),
    '.'
  ];
}

// La parte della risposta di Opengrep che ci interessa
interface RispostaOpengrep {
  errors: unknown[];
  results: {
    check_id: string;
    path: string;
    start: { line: number; col: number };
    end: { line: number; col: number };
    extra: { message: string; severity: string; metadata?: { cwe?: unknown; references?: unknown } };
  }[];
}

// Trasforma la risposta di Opengrep nel nostro elenco di problemi, ognuno col numero del suo file
function leggiRisultati(risposta: RispostaOpengrep): { numero: number; problema: Problema }[] {
  return risposta.results.map((risultato) => {
    // Il percorso e' del tipo originale/0/Pagina.aspx oppure tradotto/0/Pagina.aspx.cs
    const [cartella, numero] = risultato.path.replace(/^\.[\\/]/, '').split(/[\\/]/);
    return {
      numero: Number(numero),
      problema: {
        // Il nome completo contiene il percorso delle regole sul PC: si tiene solo l'ultima parte
        regola: risultato.check_id.split('.').pop() ?? risultato.check_id,
        messaggio: risultato.extra.message.trim(),
        gravita: traduciGravita(risultato.extra.severity),
        riga: risultato.start.line,
        colonna: risultato.start.col,
        rigaFine: risultato.end.line,
        colonnaFine: risultato.end.col,
        // Nella copia tradotta le righe sono giuste, ma le colonne no: l'HTML intorno al codice e' sparito
        rigaIntera: cartella === 'tradotto',
        cwe: elencoDiTesti(risultato.extra.metadata?.cwe),
        link: elencoDiTesti(risultato.extra.metadata?.references)
      }
    };
  });
}

// Le opzioni di Gitleaks: le stesse della pipeline
function argomentiGitleaks(cartella: string, rapporto: string): string[] {
  return [
    'dir', cartella,
    '--report-format', 'json', '--report-path', rapporto,
    '--redact',                       // nel rapporto il segreto e' coperto: cosi' non finisce mai a schermo o nel registro
    '--max-decode-depth', '0',        // non prova a decodificare i testi base64: meno falsi allarmi
    '--exit-code', '0',               // trovare segreti non e' un errore del programma
    '--no-banner', '--log-level', 'error'
  ];
}

// Trasforma il rapporto di Gitleaks nel nostro elenco di problemi, ognuno col numero del suo file
function leggiSegreti(rapporto: string): { numero: number; problema: Problema }[] {
  const segreti = JSON.parse(rapporto) as { RuleID: string; File: string; StartLine: number; EndLine: number }[];
  return segreti.map((segreto) => ({
    numero: Number(segreto.File.split(/[\\/]/)[1]),      // il percorso e' del tipo originale/0/Pagina.aspx
    problema: {
      regola: PREFISSO_SEGRETI + segreto.RuleID,
      messaggio: `Possibile segreto scritto nel file (tipo: ${segreto.RuleID}). Toglilo e cambialo: se e' gia' in un commit resta leggibile nella cronologia di git.`,
      // La regola generica riconosce solo qualcosa che SOMIGLIA a una chiave, le altre un formato preciso
      gravita: segreto.RuleID === 'generic-api-key' ? 'WARNING' : 'ERROR',
      riga: segreto.StartLine,
      colonna: 1,
      rigaFine: segreto.EndLine,
      colonnaFine: 1,
      rigaIntera: true,                // le colonne di Gitleaks non sono precise
      cwe: ['CWE-798: Use of Hard-coded Credentials'],
      link: []
    }
  }));
}

// Nelle regole standard questi dati a volte sono un testo solo, a volte un elenco, a volte mancano
function elencoDiTesti(valore: unknown): string[] {
  const elenco = Array.isArray(valore) ? valore : [valore];
  return elenco.filter((voce): voce is string => typeof voce === 'string');
}

// Alcune regole standard usano altri nomi per la gravita': si riportano ai nostri tre
function traduciGravita(gravita: string): Gravita {
  switch (gravita.toUpperCase()) {
    case 'ERROR': case 'HIGH': case 'CRITICAL': return 'ERROR';
    case 'WARNING': case 'MEDIUM': return 'WARNING';
    default: return 'INFO';
  }
}
