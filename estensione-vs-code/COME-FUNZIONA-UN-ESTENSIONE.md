# Come funziona un'estensione di VS Code

Guida generale: prima la teoria, poi un'estensione di esempio completa, spiegata pezzo per pezzo.
Non parla ancora del nostro progetto, tranne l'ultima sezione, che collega le due cose.

**Indice**

- [Parte 1 - La teoria](#parte-1---la-teoria)
- [Parte 2 - I file di un'estensione](#parte-2---i-file-di-unestensione)
- [Parte 3 - Il codice, pezzo per pezzo](#parte-3---il-codice-pezzo-per-pezzo)
- [Parte 4 - Provarla, impacchettarla, installarla](#parte-4---provarla-impacchettarla-installarla)
- [Parte 5 - Problemi comuni](#parte-5---problemi-comuni)
- [Parte 6 - Come si collega al nostro progetto](#parte-6---come-si-collega-al-nostro-progetto)

---

## Parte 1 - La teoria

### 1.1 Cos'è un'estensione

È un **piccolo programma che VS Code carica e fa girare al suo interno** per aggiungere funzioni che non ha.
È scritta in TypeScript o JavaScript. Può, per esempio:

- aggiungere comandi, pulsanti, voci di menu e impostazioni;
- reagire a quello che fai: aprire, modificare o salvare un file;
- sottolineare righe e riempire il pannello **Problemi**;
- lanciare altri programmi installati sul PC e mostrarne i risultati.

Non può invece cambiare a piacere l'aspetto di VS Code: usa solo gli spazi che VS Code mette a disposizione.

### 1.2 Le due metà: dichiarazione e codice

È l'idea più importante di tutta la guida.

| | `package.json` | `extension.ts` |
|---|---|---|
| **Cos'è** | la **dichiarazione** | il **codice** |
| **Cosa dice** | "esiste un comando che si chiama così" | "quando lo premi, succede questo" |
| **Quando viene letto** | subito, anche a estensione spenta | solo quando l'estensione si attiva |

È come un ristorante: `package.json` è il **menu**, `extension.ts` è la **cucina**. Il cliente vede il menu prima che la
cucina si metta al lavoro. Servono entrambi: un piatto sul menu che la cucina non sa fare dà errore, e un piatto
che la cucina sa fare ma che non è sul menu non lo ordina nessuno.

### 1.3 Dove gira

```
┌──────────────────────┐        ┌──────────────────────────┐        ┌───────────────────┐
│  Finestra di VS Code │ <────> │  Extension Host          │ ─────> │ Programmi esterni │
│  (quello che vedi)   │        │  (dove girano le         │ <───── │ (python, git,     │
│                      │        │   estensioni, in Node.js)│        │  opengrep,...)    │
└──────────────────────┘        └──────────────────────────┘        └───────────────────┘
```

Le estensioni girano in un **processo separato**, chiamato *Extension Host*. Conseguenze pratiche:

- se un'estensione si blocca, l'editor continua a funzionare;
- il codice è **Node.js**, quindi può leggere file e lanciare programmi;
- **un'estensione ha gli stessi permessi di chi usa il PC**. Per questo si installano solo quelle di cui ci si fida.

### 1.4 Il ciclo di vita

```
 installata ──> in attesa ──> succede l'evento ──> activate() ──> lavora ──> deactivate()
               (non consuma    di attivazione      (una volta      (risponde    (quando VS Code
                quasi nulla)                        sola)           agli eventi)  si chiude)
```

1. **In attesa.** VS Code ha letto `package.json`, ma il codice non è ancora partito.
2. **Attivazione.** Succede qualcosa che la riguarda e VS Code chiama la funzione `activate()`, una volta sola.
   Qui l'estensione si prepara: registra i comandi e dice quali eventi vuole ascoltare.
3. **Lavoro.** Da qui in poi **non c'è un programma che scorre dall'alto in basso**: l'estensione aspetta, e ogni volta
   che succede qualcosa parte la funzione collegata.
4. **Chiusura.** VS Code chiama `deactivate()` e libera le risorse.

**Quando si attiva** lo decide `activationEvents` in `package.json`:

| Valore | Si attiva quando |
|---|---|
| *(niente, per i comandi)* | viene usato un suo comando: dalla versione 1.74 di VS Code è automatico |
| `onLanguage:csharp` | si apre un file C# |
| `workspaceContains:**/*.aspx` | la cartella aperta contiene file `.aspx` |
| `onStartupFinished` | VS Code ha finito di avviarsi |
| `*` | subito, all'avvio: da evitare, rallenta VS Code |

### 1.5 Le parole che incontrerai

| Parola | Significato |
|---|---|
| **API** | l'insieme delle funzioni che VS Code offre alle estensioni. Nel codice è l'oggetto `vscode` |
| **Comando** | un'azione con un nome, per esempio `demo.controllaFile`. Si lancia dalla Command Palette (`Ctrl+Shift+P`), da un menu o da un tasto |
| **Evento** | qualcosa che succede: "file salvato", "file aperto", "impostazione cambiata" |
| **Diagnostic** | un problema segnalato su un punto del file: la sottolineatura e la riga nel pannello Problemi |
| **Workspace** | la cartella aperta in VS Code |
| **Document** | un file aperto, con il suo testo |
| **Contribution point** | una voce dentro `contributes` in `package.json`: comandi, impostazioni, menu... |
| **Disposable** | qualcosa che va "spento" quando l'estensione si chiude |
| **VSIX** | il file `.vsix`: l'estensione impacchettata, pronta da installare |

---

## Parte 2 - I file di un'estensione

L'esempio di questa guida si chiama **demo-password**: quando salvi un file, sottolinea le righe che sembrano
contenere una password scritta nel codice.

```
demo-password/
├── package.json          il "menu": nome, comandi, impostazioni
├── tsconfig.json         come trasformare TypeScript in JavaScript
├── src/
│   └── extension.ts      il codice che scriviamo noi
├── out/
│   └── extension.js      il codice generato, quello che VS Code esegue davvero
├── node_modules/         le librerie scaricate da npm
├── .vscode/
│   ├── launch.json       cosa fare quando si preme F5
│   └── tasks.json        compila prima di partire
└── .vscodeignore         i file da NON mettere nel pacchetto finale
```

**TypeScript o JavaScript?** VS Code esegue solo JavaScript. TypeScript è JavaScript con i **tipi**: se sbagli il nome
di una funzione te lo dice mentre scrivi, e non quando l'estensione è già in mano ai colleghi. Prima di essere
eseguito va però **compilato**: `src/extension.ts` diventa `out/extension.js`.

Non serve creare questi file a mano. Il generatore ufficiale li prepara facendo qualche domanda:

```bash
npx --package yo --package generator-code -- yo code
```

### 2.1 `package.json`

I file `.json` non accettano commenti, quindi la spiegazione è nella tabella sotto.

<!-- file: package.json -->
```json
{
  "name": "demo-password",
  "displayName": "Demo Password",
  "description": "Segnala le password scritte nel codice",
  "version": "0.0.1",
  "publisher": "demo",
  "private": true,
  "engines": { "vscode": "^1.90.0" },
  "categories": ["Linters"],
  "main": "./out/extension.js",
  "activationEvents": ["onStartupFinished"],
  "contributes": {
    "commands": [
      {
        "command": "demo.controllaFile",
        "title": "Controlla questo file",
        "category": "Demo Password"
      }
    ],
    "menus": {
      "editor/context": [
        { "command": "demo.controllaFile", "group": "navigation" }
      ]
    },
    "configuration": {
      "title": "Demo Password",
      "properties": {
        "demo.controllaAlSalvataggio": {
          "type": "boolean",
          "default": true,
          "description": "Controlla il file ogni volta che viene salvato"
        }
      }
    }
  },
  "scripts": {
    "compile": "tsc -p ./",
    "watch": "tsc -watch -p ./"
  },
  "devDependencies": {
    "@types/node": "^20.0.0",
    "@types/vscode": "~1.90.0",
    "typescript": "^5.4.0"
  }
}
```

| Voce | A cosa serve |
|---|---|
| `name`, `publisher` | insieme formano l'identificativo unico: `demo.demo-password` |
| `displayName`, `description` | quello che si legge nella scheda Estensioni |
| `version` | va aumentata a ogni nuova versione |
| `engines.vscode` | la versione **minima** di VS Code richiesta. `@types/vscode` non deve essere più recente di questa |
| `main` | il file da eseguire. Attenzione: è quello in `out/`, non quello in `src/` |
| `activationEvents` | quando si accende (vedi 1.4) |
| `contributes.commands` | i comandi. `command` è il nome interno, `title` quello che si vede |
| `contributes.menus` | dove mostrare i comandi. `editor/context` è il menu del tasto destro nell'editor |
| `contributes.configuration` | le impostazioni: compaiono da sole nella pagina Impostazioni |
| `scripts` | scorciatoie da terminale: `npm run compile` |
| `devDependencies` | librerie che servono solo per sviluppare, non per far funzionare l'estensione |

### 2.2 `tsconfig.json`

<!-- file: tsconfig.json -->
```jsonc
{
  "compilerOptions": {
    "module": "commonjs",      // il formato dei moduli usato qui per l'estensione
    "target": "ES2022",        // quanto puo' essere moderno il JavaScript prodotto
    "lib": ["ES2022"],
    "types": ["node"],         // riconosce le funzioni di Node.js (file, processi, ...)
    "rootDir": "src",          // dove sta il codice che scriviamo
    "outDir": "out",           // dove finisce quello compilato
    "sourceMap": true,         // permette il debug sul .ts invece che sul .js
    "strict": true             // controlli severi: trova piu' errori prima
  },
  "include": ["src"]
}
```

### 2.3 `.vscode/launch.json` e `.vscode/tasks.json`

Dicono a VS Code cosa fare con **F5**: compilare, poi aprire una seconda finestra con l'estensione caricata.

<!-- file: .vscode/launch.json -->
```jsonc
{
  "version": "0.2.0",
  "configurations": [
    {
      "name": "Prova l'estensione",
      "type": "extensionHost",                                      // apre una finestra di prova di VS Code
      "request": "launch",
      "args": ["--extensionDevelopmentPath=${workspaceFolder}"],    // carica l'estensione da questa cartella
      "outFiles": ["${workspaceFolder}/out/**/*.js"],
      "preLaunchTask": "compila"                                    // prima esegue il task qui sotto
    }
  ]
}
```

<!-- file: .vscode/tasks.json -->
```jsonc
{
  "version": "2.0.0",
  "tasks": [
    {
      "label": "compila",          // il nome richiamato da preLaunchTask
      "type": "npm",
      "script": "compile",         // equivale a: npm run compile
      "problemMatcher": "$tsc"     // gli errori di compilazione finiscono nel pannello Problemi
    }
  ]
}
```

### 2.4 `.vscodeignore`

Come `.gitignore`, ma per il pacchetto finale: ai colleghi serve solo il codice compilato.

<!-- file: .vscodeignore -->
```gitignore
.vscode/**
src/**
node_modules/**
tsconfig.json
**/*.map
```

Attenzione: `node_modules/**` si può escludere solo se l'estensione non usa librerie mentre gira, come in questo esempio.

---

## Parte 3 - Il codice, pezzo per pezzo

Prima il file intero, commentato. Sotto, la spiegazione dei punti che contano.

<!-- file: src/extension.ts -->
```typescript
// L'API di VS Code: tutto quello che l'estensione puo' fare passa da qui
import * as vscode from 'vscode';

// Cosa cerchiamo: una parola come password/pwd, un uguale e un testo tra virgolette di almeno 4 caratteri.
// 'g' = trova tutte le occorrenze, 'i' = non distingue maiuscole e minuscole
const REGOLA = /\b(password|pwd)\b\s*=\s*"[^"]{4,}"/gi;

// ---------------------------------------------------------------------------------------------
// ACCENSIONE: VS Code chiama questa funzione UNA volta, quando l'estensione si attiva
// ---------------------------------------------------------------------------------------------
export function activate(context: vscode.ExtensionContext) {

  // 1) La "lavagna" su cui scrivere i problemi. Ogni estensione ha la sua:
  //    cancellare la nostra non tocca quelle delle altre
  const problemi = vscode.languages.createDiagnosticCollection('demo-password');

  // 2) Il comando dichiarato in package.json: stesso identico nome, qui gli si da' un comportamento
  const comando = vscode.commands.registerCommand('demo.controllaFile', () => {
    const editor = vscode.window.activeTextEditor;   // il file che l'utente ha davanti
    if (!editor) {                                   // puo' non essercene nessuno
      vscode.window.showWarningMessage('Apri prima un file da controllare.');
      return;
    }
    const quanti = controlla(editor.document, problemi);
    vscode.window.showInformationMessage(`Controllo finito: ${quanti} problemi trovati.`);
  });

  // 3) Evento "file salvato": VS Code chiama la funzione e le passa il file
  const alSalvataggio = vscode.workspace.onDidSaveTextDocument((documento) => {
    // l'impostazione si rilegge ogni volta, cosi' se l'utente la cambia vale subito
    const attivo = vscode.workspace.getConfiguration('demo').get<boolean>('controllaAlSalvataggio', true);
    if (attivo) {
      controlla(documento, problemi);
    }
  });

  // 4) Evento "file chiuso": si tolgono i suoi problemi dall'elenco
  const allaChiusura = vscode.workspace.onDidCloseTextDocument((documento) => {
    problemi.delete(documento.uri);
  });

  // 5) Tutto quello che abbiamo acceso va messo qui: VS Code lo spegne da solo alla chiusura
  context.subscriptions.push(problemi, comando, alSalvataggio, allaChiusura);
}

// ---------------------------------------------------------------------------------------------
// CONTROLLO: cerca la regola in un file, scrive i problemi sulla lavagna e restituisce quanti sono
// ---------------------------------------------------------------------------------------------
function controlla(documento: vscode.TextDocument, problemi: vscode.DiagnosticCollection): number {
  const trovati: vscode.Diagnostic[] = [];

  for (const risultato of documento.getText().matchAll(REGOLA)) {
    // Da "carattere numero 350" a "riga 12, colonna 4", che e' quello che serve all'editor
    const inizio = documento.positionAt(risultato.index);
    const fine = documento.positionAt(risultato.index + risultato[0].length);

    // Un problema = dove (range) + cosa dire (messaggio) + quanto e' grave (colore)
    const problema = new vscode.Diagnostic(
      new vscode.Range(inizio, fine),
      'Password scritta nel codice: spostarla nella configurazione.',
      vscode.DiagnosticSeverity.Warning
    );
    problema.source = 'Demo Password';     // chi lo segnala, si legge nel pannello Problemi
    problema.code = 'password-nel-codice'; // il nome della regola
    trovati.push(problema);
  }

  // Sostituisce TUTTI i problemi di questo file: quelli corretti spariscono da soli
  problemi.set(documento.uri, trovati);
  return trovati.length;
}

// ---------------------------------------------------------------------------------------------
// SPEGNIMENTO: qui non c'e' niente da fare, ci pensa context.subscriptions
// ---------------------------------------------------------------------------------------------
export function deactivate() {}
```

### 3.1 Cosa succede quando salvi

```
 Ctrl+S
   │
   ▼
 VS Code avvisa chi ascolta onDidSaveTextDocument
   │
   ▼
 la nostra funzione controlla se l'impostazione e' attiva
   │
   ▼
 controlla(): legge il testo, cerca la regola, crea un Diagnostic per ogni risultato
   │
   ▼
 problemi.set(file, elenco)
   │
   ▼
 VS Code disegna le sottolineature e aggiorna il pannello Problemi
```

L'ultimo passaggio **non lo facciamo noi**: diciamo a VS Code quali problemi ci sono, e lui pensa a mostrarli.

### 3.2 Comandi: i nomi devono coincidere

`demo.controllaFile` compare in due posti: in `package.json` e in `registerCommand(...)`. Se differiscono anche di una
lettera, il comando si vede nella Command Palette ma premendolo esce *command not found*.

### 3.3 Eventi: "chiamami quando succede"

```typescript
vscode.workspace.onDidSaveTextDocument((documento) => { /* cosa fare */ });
```

Si legge: *quando un file è stato salvato, esegui questa funzione e passale il file*. Gli eventi più usati:

| Evento | Quando scatta |
|---|---|
| `workspace.onDidOpenTextDocument` | un file viene aperto |
| `workspace.onDidChangeTextDocument` | il testo cambia, **a ogni tasto premuto**: va usato con attenzione |
| `workspace.onDidSaveTextDocument` | un file viene salvato |
| `workspace.onDidCloseTextDocument` | un file viene chiuso |
| `workspace.onDidChangeConfiguration` | cambia un'impostazione |
| `window.onDidChangeActiveTextEditor` | si passa a un altro file |

### 3.4 Diagnostics: le sottolineature

| Gravità | Aspetto |
|---|---|
| `DiagnosticSeverity.Error` | sottolineatura rossa |
| `DiagnosticSeverity.Warning` | sottolineatura gialla |
| `DiagnosticSeverity.Information` | sottolineatura blu |
| `DiagnosticSeverity.Hint` | puntini discreti, non compare nel pannello Problemi |

**Le righe si contano da 0.** Per VS Code la prima riga è la numero 0, mentre quasi tutti gli altri strumenti partono
da 1. Quando un programma esterno dice "riga 81", all'editor va passato `81 - 1`. È l'errore più comune.

### 3.5 Lanciare un programma esterno

Finora il controllo lo fa il nostro codice. Un'estensione può anche **chiamare un altro programma** e leggerne la
risposta. Lo schema è sempre questo:

```
 estensione ──> lancia:  strumento --formato json file.cs
 estensione <── riceve:  [ { "riga": 81, "messaggio": "..." } ]
 estensione ──> trasforma ogni elemento in un Diagnostic
```

<!-- file: src/programma.ts -->
```typescript
// execFile lancia un programma; promisify permette di aspettarlo con 'await'
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';

const esegui = promisify(execFile);

// Lancia un programma e restituisce quello che ha stampato
export async function lancia(programma: string, argomenti: string[], cartella: string): Promise<string> {
  try {
    const { stdout } = await esegui(programma, argomenti, {
      cwd: cartella,                 // la cartella da cui parte
      timeout: 60_000,               // dopo 60 secondi viene fermato, per non restare appesi
      maxBuffer: 50 * 1024 * 1024    // fino a 50 MB di risposta (il limite normale e' 1 MB)
    });
    return stdout;
  } catch (errore) {
    // ENOENT = il programma non esiste sul PC: e' il caso piu' frequente, merita un messaggio chiaro
    if ((errore as NodeJS.ErrnoException).code === 'ENOENT') {
      throw new Error(`"${programma}" non e' installato o non si trova.`);
    }
    throw errore;
  }
}
```

Tre cose da ricordare:

- **`await`** vuol dire "aspetta la risposta, ma intanto lascia lavorare il resto". Senza, si bloccherebbero anche le
  altre estensioni.
- **`execFile` con gli argomenti in una lista**, mai un unico testo passato a `exec`. Con `exec` un file dal nome
  malizioso, come `a;rm -rf x.cs`, potrebbe far eseguire un comando: sarebbe una *command injection* dentro uno
  strumento di sicurezza.
- **Alcuni strumenti escono con un codice diverso da 0 anche quando funzionano**, per dire "ho trovato problemi".
  `execFile` lo considera un errore, quindi va letto il manuale dello strumento e gestito quel caso.

### 3.6 Mostrare informazioni all'utente

| Come | Quando usarlo |
|---|---|
| `window.showInformationMessage('...')` | esito di un'azione chiesta dall'utente. **Non** a ogni salvataggio: dà fastidio |
| `window.setStatusBarMessage('...', 3000)` | un avviso leggero nella barra in basso, per 3 secondi |
| `window.createOutputChannel('Nome')` | un registro dettagliato, nel pannello Output: utile per capire gli errori |
| `window.withProgress(...)` | una barra di avanzamento per le operazioni lunghe |

---

## Parte 4 - Provarla, impacchettarla, installarla

### 4.1 Preparare

```bash
npm install          # scarica le librerie scritte in package.json
npm run compile      # trasforma src/extension.ts in out/extension.js
```

### 4.2 Provare con F5

1. Apri la cartella dell'estensione in VS Code. Deve essere proprio quella, non la cartella che la contiene.
2. Premi **F5**. Si apre una **seconda finestra**, chiamata *Extension Development Host*: solo lì l'estensione è attiva.
3. In quella finestra crea un file con dentro `password = "segreto123"` e salvalo: la riga viene sottolineata.
4. Prova anche il comando: `Ctrl+Shift+P`, poi **Demo Password: Controlla questo file**.

Dopo una modifica al codice premi `Ctrl+Shift+F5` nella **prima** finestra per ripartire.

**Per capire cosa succede dentro** puoi mettere un *breakpoint*: un clic a sinistra del numero di riga in `extension.ts`.
Quando il codice arriva lì si ferma e mostra i valori delle variabili. Quello che scrivi con `console.log(...)`
compare invece nella *Debug Console* della prima finestra.

### 4.3 Creare il pacchetto

```bash
npx @vscode/vsce package
```

Produce `demo-password-0.0.1.vsix`. Può avvisare che mancano `README.md`, licenza o repository: per un uso interno
si può confermare e andare avanti.

### 4.4 Installare e distribuire

- **Da VS Code:** scheda Estensioni, menu `...`, **Install from VSIX...**
- **Da terminale:** `code --install-extension demo-password-0.0.1.vsix`

| | File `.vsix` | Marketplace |
|---|---|---|
| Chi la vede | solo chi riceve il file | **tutti** |
| Aggiornamenti | si manda il file nuovo | automatici |
| Adatta per | strumenti interni | strumenti pubblici |

Un `.vsix` **è un normale archivio zip**: chi lo riceve può aprirlo e leggere tutto. Non vanno mai messi dentro
password o token.

---

## Parte 5 - Problemi comuni

| Problema | Causa probabile |
|---|---|
| Il comando non compare | manca in `contributes.commands`, oppure F5 è stato premuto nella cartella sbagliata |
| `command 'demo.controllaFile' not found` | nome diverso tra `package.json` e `registerCommand`, oppure `activate()` è andata in errore |
| Le modifiche non si vedono | codice non ricompilato, o finestra di prova non riavviata |
| `Cannot find module './out/extension.js'` | non è stato eseguito `npm run compile` |
| Sottolineatura sulla riga sbagliata di uno | righe contate da 1 invece che da 0 (vedi 3.4) |
| Funziona con F5 ma non dal `.vsix` | `.vscodeignore` esclude un file necessario |
| Funziona sul mio PC ma non su un altro | manca un programma esterno, o è in un percorso diverso |
| Non succede nulla, nessun errore | apri **Help > Toggle Developer Tools > Console** nella finestra di prova |

---

## Parte 6 - Come si collega al nostro progetto

La nostra estensione è partita dalla **stessa struttura** di `demo-password`. Cambia soprattutto chi fa il controllo:

| In `demo-password` | Nella nostra estensione |
|---|---|
| una regola scritta nel codice | le regole in `security/opengrep-rules/`, le stesse della pipeline |
| `controlla()` cerca nel testo | `controlla()` lancia **Opengrep** con lo schema della sezione 3.5 |
| un solo tipo di file | per le `.aspx` passa prima da `aspx_to_cs.py`, poi riporta il risultato sulla pagina originale |
| sempre `Warning` | `ERROR`, `WARNING` e `INFO` di Opengrep diventano rosso, giallo e blu |

La base resta uguale: attivazione, comandi, evento al salvataggio, F5 e `.vsix`. In più ci sono l'elenco, i pulsanti,
la lampadina e le spiegazioni: ogni parte è descritta nel `README.md` di questa cartella.

## Per approfondire

- [Documentazione ufficiale delle estensioni](https://code.visualstudio.com/api) (in inglese)
- [La prima estensione, passo per passo](https://code.visualstudio.com/api/get-started/your-first-extension)
- [Esempi ufficiali di Microsoft](https://github.com/microsoft/vscode-extension-samples)
- [Video: creare un'estensione](https://www.youtube.com/watch?v=j9OkuthITXA) (14 minuti, in inglese)
