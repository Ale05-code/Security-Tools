<img src="immagini/icona.png" alt="" width="112">

# Security Tools per Visual Studio 2022

La stessa estensione di [VS Code](../estensione-vs-code/README.md), per chi programma in **Visual Studio** su Windows. Quando salvi un file lo controlla e sottolinea le righe pericolose: vulnerabilità, con Opengrep, e password o chiavi scritte nel file, con Gitleaks. Funziona anche nelle pagine ASP.NET WebForms (`.aspx`).

> **Stato: da provare.** Il controllo dei file è stato confrontato con quello di VS Code e dà gli stessi risultati. La parte grafica dentro Visual Studio invece non è ancora stata provata.

## Cosa serve sul PC

Servono **tutti e tre** i programmi. Se ne manca uno l'estensione avvisa e mostra come installarlo.

| Programma | Come si installa | Verifica |
|---|---|---|
| Python 3 | [python.org](https://www.python.org/downloads/), spuntando *Add Python to PATH* | `python --version` |
| Opengrep | [scarica lo zip](https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_windows_x86.zip), scompattalo e aggiungi la cartella al PATH | `opengrep --version` |
| Gitleaks (8.19 o successiva) | `winget install Gitleaks.Gitleaks` | `gitleaks version` |

Non serve nessun account. Opengrep scarica solo le regole standard pubbliche di Semgrep, le stesse della pipeline.

### Installare Opengrep

1. Scarica [opengrep_windows_x86.zip](https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_windows_x86.zip).
2. Estrai **tutto** in una cartella, per esempio `C:\Strumenti\opengrep`: `opengrep.exe` e le DLL devono stare insieme.
3. Cerca **Modifica le variabili di ambiente per l'account** nel menu Start, apri `Path`, premi **Nuovo** e scrivi la cartella.
4. Apri un terminale nuovo e controlla con `opengrep --version`.

Poi chiudi e riapri Visual Studio. Visual Studio esiste solo per Windows: per Mac e Linux c'è l'[estensione per VS Code](../estensione-vs-code/README.md#installare-opengrep).

## Come si installa

Serve il file `security-tools-visual-studio-0.5.0.vsix`. **Non è tra i file del progetto:** lo crea GitHub e si scarica dalla scheda **Actions** del repo, come spiegato in [Come si crea il pacchetto](#come-si-crea-il-pacchetto). Chi l'ha già ricevuto può partire da qui:

1. Chiudi Visual Studio.
2. Fai doppio clic sul file `.vsix` e conferma.
3. Riapri Visual Studio. La prima volta il pannello **Security Tools** si apre da solo.

Per toglierla: **Estensioni > Gestisci estensioni**.

## Come si usa

1. **Salva un file** e aspetta qualche secondo. Se trova qualcosa compare un avviso in alto.
2. Premi **Mostra elenco**: si apre la scheda **Sicurezza**. Cliccando una segnalazione l'editor salta a quella riga.
3. Clicca sulla **lampadina** accanto alla riga (oppure `Ctrl+.`) e scegli **come si corregge**.

Tutti i comandi sono nel pannello **Security Tools** e nel menu **Estensioni > Security Tools**. Con il tasto destro si può controllare un file, una cartella o un progetto da Esplora soluzioni.

Le impostazioni sono in **Strumenti > Opzioni > Security Tools**.

## Cosa cambia rispetto a VS Code

Le funzioni sono le stesse. Alcune cose stanno in un posto diverso, perché Visual Studio è fatto in un altro modo:

| In VS Code | In Visual Studio |
|---|---|
| Simbolo nella barra a sinistra | Pannello **Security Tools**, accanto a Esplora soluzioni |
| Scheda **Sicurezza** accanto a Problemi | Scheda **Sicurezza** accanto all'Elenco errori |
| Pannello Problemi | **Elenco errori** |
| Scritta nella barra in basso | Scritta sotto il codice, una per ogni file |
| Avvisi in basso a destra | Striscia in alto |
| Avanzamento in un avviso | Avanzamento dentro i pannelli, con il pulsante **Ferma** |

## Come si crea il pacchetto

Il file `.vsix` si può creare **solo su Windows**: il programma di Microsoft che prepara i menu di Visual Studio non funziona su Linux e Mac. Ci sono due modi:

| Dove | Cosa serve | Quando conviene |
|---|---|---|
| **GitHub** (quello scelto) | solo `git push` | sempre: non si installa niente e il pacchetto si rifà a ogni modifica |
| **Un PC Windows** | Visual Studio 2022 | se non si vuole usare GitHub |

### Perché ho scelto GitHub

- **Lavoro su Linux**, quindi sul mio PC il pacchetto non si può creare. GitHub mette a disposizione un computer Windows con Visual Studio già installato.
- **Non dipendo da nessuno:** senza GitHub dovrei chiedere a chi ha Windows di crearlo ogni volta che cambio qualcosa.
- **Si aggiorna da solo:** quando modifico l'estensione, le regole o le spiegazioni e faccio `git push`, il pacchetto nuovo viene creato in automatico.
- **Controlla prima di consegnare:** verifica che nel pacchetto ci sia tutto e prova a installarlo. Se qualcosa non va l'esecuzione diventa rossa: in quel caso il pacchetto non va distribuito.

### Con GitHub

Le istruzioni che segue GitHub sono nel file `.github/workflows/estensione-visual-studio.yml`.

1. Carica le modifiche con `git push`.
2. Nel repo apri la scheda **Actions** e poi l'ultima esecuzione di **Estensione Visual Studio**. Se non è partita da sola premi **Run workflow**.
3. Quando è verde scarica il pacchetto in fondo alla pagina, sotto **Artifacts**. È uno `.zip` con dentro il `.vsix`.

### Su un PC Windows

1. Serve **tutta la cartella del progetto**, non solo `estensione-visual-studio`: le regole stanno in `security`.
2. Apri **Visual Studio Installer**, premi **Modifica** e spunta **Sviluppo di estensioni di Visual Studio**.
3. Apri `SecurityTools.VisualStudio.csproj` con un doppio clic.
4. In alto scegli **Release** al posto di Debug, poi **Compila > Compila soluzione**.
5. Il `.vsix` è dentro `bin\Release`.

Su Linux si può solo compilare il codice, per vedere se ci sono errori: `dotnet build`.

### I due file che la descrivono

Non contengono i controlli, che stanno in `src`: dicono come costruire l'estensione e che cos'è.

| File | A cosa serve | L'equivalente in VS Code |
|---|---|---|
| `SecurityTools.VisualStudio.csproj` | dice **come costruirla** | `tsconfig.json` e una parte di `package.json` |
| `source.extension.vsixmanifest` | dice **cos'è e dove si installa** | l'altra parte di `package.json` |

- **`.csproj`**: è il file di progetto di C#. Elenca il codice da compilare, le librerie di Microsoft che servono e cosa mettere nel pacchetto (regole, `aspx_to_cs.py`, icona e licenza). Lo legge GitHub quando crea il pacchetto.
- **`.vsixmanifest`**: è la carta d'identità. Contiene nome, descrizione, autore, versione, icona e le versioni di Visual Studio su cui si installa (2022 e 2026). Lo legge Visual Studio quando si fa doppio clic sul `.vsix`.

```
codice in src + .csproj + .vsixmanifest  →  GitHub li mette insieme  →  file .vsix
```

A chi deve usare l'estensione si dà **solo il `.vsix`**. Gli altri due servono per crearlo e restano nel progetto.

### Fare una versione nuova

Il numero, per esempio `0.5.0`, va cambiato in tre punti: `source.extension.vsixmanifest`, il `.csproj` e `src/Estensione.cs`.

## Come è fatta

In cima a `src/Estensione.cs` c'è l'elenco dei file e cosa fa ognuno. Le parti in comune con il resto del progetto:

- **Regole e traduttore delle `.aspx`:** sono i file in `../security`, gli stessi della pipeline. Non si copiano a mano.
- **Testi di "Come si corregge":** si scrivono solo in `../estensione-vs-code/src/schede.ts`. `script/crea-schede.js` li copia in `schede.json`, e GitHub lo fa a ogni pacchetto.
- **Logica del controllo:** `src/Controllo.cs` è la versione C# di `../estensione-vs-code/src/controllo.ts`. Se si cambia una, per esempio aggiungendo un linguaggio, va cambiata anche l'altra.

## Licenza

MIT, vedi [LICENSE.txt](LICENSE.txt).
