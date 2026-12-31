<img src="immagini/icona.png" alt="" width="112">

# Security Tools

Estensione per VS Code che **segnala le vulnerabilità mentre scrivi il codice**. Quando salvi un file lo controlla e sottolinea le righe pericolose: vulnerabilità, con Opengrep, e password o chiavi scritte nel file, con Gitleaks. Funziona anche nelle pagine ASP.NET WebForms (`.aspx`), che Opengrep da solo non sa leggere.

È nata da un'esigenza pratica: molte applicazioni ancora in uso sono scritte con tecnologie vecchie come WebForms, che molti strumenti moderni coprono poco o per niente.

Questa guida ha due parti: prima **come si installa e si usa**, poi **come funziona dentro**, per chi vuole modificarla.

Usa le stesse regole scritte per la pipeline di sicurezza. Non la sostituisce: avvisa prima, mentre la pipeline controlla tutto il progetto.

## Cosa serve sul PC

Servono **tutti e tre** i programmi. Se ne manca uno l'estensione avvisa e mostra come installarlo.

| Programma | Come si installa | Verifica |
|---|---|---|
| Python 3 | [python.org](https://www.python.org/downloads/). Su Windows spunta *Add Python to PATH* | `python --version` |
| Opengrep | vedi [Installare Opengrep](#installare-opengrep) | `opengrep --version` |
| Gitleaks (8.19 o successiva) | Windows: `winget install Gitleaks.Gitleaks`. Mac: `brew install gitleaks`. Linux: comando qui sotto | `gitleaks version` |

Su Linux non usare `apt`, la versione è troppo vecchia. Si scarica quella ufficiale:

```bash
mkdir -p ~/.local/bin
curl -sSL https://github.com/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_x64.tar.gz | tar -xz -C ~/.local/bin gitleaks
```

Non serve nessun account. Opengrep scarica solo le regole standard pubbliche di Semgrep, le stesse della pipeline.

Alla fine riavvia VS Code.

## Installare Opengrep

**Windows:**

1. Scarica [opengrep_windows_x86.zip](https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_windows_x86.zip).
2. Estrai **tutto** in una cartella, per esempio `C:\Strumenti\opengrep`: `opengrep.exe` e le DLL devono stare insieme.
3. Cerca **Modifica le variabili di ambiente per l'account** nel menu Start, apri `Path`, premi **Nuovo** e scrivi la cartella.
4. Apri un terminale nuovo e controlla con `opengrep --version`.

**Mac** (Apple Silicon, cioè M1 e successivi):

```bash
curl -fsSL -o opengrep https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_osx_arm64
chmod +x opengrep
sudo mkdir -p /usr/local/bin && sudo mv opengrep /usr/local/bin/
opengrep --version
```

Sui Mac con processore Intel il file da scaricare è `opengrep_osx_x86`.

**Linux:**

```bash
mkdir -p ~/.local/bin
curl -fsSL -o ~/.local/bin/opengrep https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_linux_x86
chmod +x ~/.local/bin/opengrep
opengrep --version
```

Poi chiudi e riapri VS Code. Se non lo trova ancora, scrivi il percorso completo in `securityTools.percorsoOpengrep`.

## Come si installa

1. In VS Code apri la scheda **Estensioni**.
2. Menu `...` in alto, poi **Install from VSIX...**
3. Scegli il file `.vsix`.

Oppure da terminale: `code --install-extension security-tools-0.5.1.vsix`

## Come si usa

1. **Salva un file** e aspetta qualche secondo. Se trova qualcosa compare un avviso in basso a destra.
2. Premi **Mostra elenco**: si apre la scheda **Sicurezza**, accanto a Problemi. Cliccando una segnalazione l'editor salta a quella riga.
3. Clicca sulla **lampadina** accanto alla riga (oppure `Ctrl+.`) e scegli **come si corregge**: si apre una spiegazione con un esempio sbagliato e uno corretto.

Nella barra a sinistra c'è anche il simbolo di Security Tools, una **S a forma di scudo**: cliccandolo si apre un pannello con tutti i pulsanti e lo stesso elenco. Il numero sull'icona dice quante segnalazioni ci sono.

Ai salvataggi successivi l'avviso torna solo se le segnalazioni cambiano. L'elenco si riapre anche cliccando su **Sicurezza** nella barra in basso, che parla sempre del file che stai guardando.

| Colore | Gravità | Cosa fare |
|---|---|---|
| Rosso | `ERROR` | guardarlo subito |
| Giallo | `WARNING` | da controllare |
| Blu | `INFO` | da verificare a mano, spesso è innocuo |

Una segnalazione è un **punto da controllare**, non sempre una vulnerabilità.

### Falsi allarmi

Se hai controllato e non c'è pericolo, dalla lampadina o dall'elenco scegli **ignora questa segnalazione**.

- Vale **solo sul tuo PC**: i colleghi e la pipeline continuano a vederla.
- Se quella riga o le due vicine cambiano, la segnalazione ricompare.
- Quante ce ne sono di nascoste è sempre scritto, per esempio `Sicurezza: 3 (1 nascosta)`.
- **Ripristina le segnalazioni ignorate** le fa tornare tutte.

### Controllare più file insieme

| Cosa | Come |
|---|---|
| I file cambiati dall'ultimo commit | **Controlla i file modificati (git)**, utile prima di un commit |
| Una cartella | tasto destro sulla cartella, **Controlla tutta la cartella** |

Può richiedere qualche minuto e si può fermare in ogni momento. Le cartelle ignorate e i file `.min.js` e `.bundle.js` vengono saltati.

### Comandi

I comandi si trovano con `Ctrl+Shift+P`:

| Comando | Cosa fa |
|---|---|
| **Security Tools: Controlla questo file** | controlla il file aperto (anche con il tasto destro) |
| **Security Tools: Controlla i file modificati (git)** | controlla i file cambiati dall'ultimo commit |
| **Security Tools: Controlla tutta la cartella** | controlla tutto il progetto aperto |
| **Security Tools: Scegli quali segnalazioni mostrare** | tutte, rosse e gialle, solo rosse |
| **Security Tools: Cancella le segnalazioni** | toglie tutte le sottolineature e ferma i controlli |
| **Security Tools: Ripristina le segnalazioni ignorate** | fa tornare quelle nascoste con "ignora" |
| **Security Tools: Verifica l'installazione** | dice se Opengrep, Gitleaks e Python funzionano |
| **Security Tools: Mostra il registro** | dettagli ed errori |

## Cosa controlla

- **Password, chiavi e token** (AWS, GitHub, Slack, Stripe e molti altri): in **tutti i file di testo**, anche `.env`, `.txt` e `.sql`. Il segreto trovato non viene mai mostrato, solo il tipo e la riga.
- **Vulnerabilità:** XSS, SQL injection, percorsi di file, redirect, SSRF, deserializzazione, crittografia debole, impostazioni insicure del `web.config` e altri.

Per le vulnerabilità la copertura dipende dal linguaggio:

| Copertura | Linguaggi |
|---|---|
| **Regole dedicate** | C# e WebForms, `web.config`, JavaScript, TypeScript, PHP, Java, Python, Go, Ruby, Kotlin, Scala, Rust, OCaml, Apex, Terraform, Dockerfile |
| **Regole miste** | Solidity, YAML |
| **Poche regole** | C, C++, Swift, Bash, Clojure, Lua, HTML, JSON |
| **Solo segreti** | tutti gli altri file di testo |

Nella barra in basso **(solo segreti)** vuol dire che il file è stato controllato solo per password e chiavi.

Per i linguaggi con poche regole Opengrep ha pochissime regole gratuite. Nella barra in basso compare **(poche regole)**: zero segnalazioni lì **non vuol dire che il file è sicuro**. Con le regole miste, usate anche per Terraform e per i linguaggi con poche regole, il controllo è più lento: circa 15 secondi.

**Non controlla** le librerie, le immagini Docker e il sito in funzione: lo fa la pipeline.

## Impostazioni

Si cercano con `Security Tools` nella pagina Impostazioni.

| Impostazione | Predefinito | A cosa serve |
|---|---|---|
| `securityTools.controllaAlSalvataggio` | `true` | controllo automatico a ogni salvataggio |
| `securityTools.controllaAllApertura` | `false` | controlla il file anche quando lo apri |
| `securityTools.avvisoAFineControllo` | `true` | avviso in basso a destra dopo un salvataggio |
| `securityTools.gravitaMinima` | `INFO` | nasconde le segnalazioni meno gravi |
| `securityTools.usaRegoleStandard` | `true` | aggiunge le regole standard di Semgrep (serve internet) |
| `securityTools.cartelleIgnorate` | `node_modules`, `lib`, `bin`, `obj`, `packages`, `roslyn` | cartelle saltate, tranne con **Controlla questo file** |
| `securityTools.percorsoOpengrep` | `opengrep` | percorso di Opengrep, se non viene trovato |
| `securityTools.percorsoGitleaks` | `gitleaks` | percorso di Gitleaks, se non viene trovato |
| `securityTools.percorsoPython` | vuoto | percorso di Python, se non viene trovato |

## Privacy

Il codice resta sul PC: l'estensione non lo invia a nessuno e le statistiche di Opengrep sono disattivate. Con le regole standard attive, Opengrep si collega a `semgrep.dev` solo per **scaricare le regole**. Gitleaks lavora tutto sul PC.

## Se qualcosa non va

| Problema | Cosa fare |
|---|---|
| "non riesco a usare opengrep" (o gitleaks, o python) | premi **Come si installa** e segui i passi, poi riavvia VS Code |
| "non controllato" nella barra in basso | quel file non è ancora stato controllato: clic per farlo |
| Non succede nulla al salvataggio | controlla il tipo di file, le cartelle ignorate e che la cartella sia tra quelle di cui ti fidi (*Workspace Trust*) |
| "(solo regole interne)" nella barra in basso | le regole standard sono spente o non si sono scaricate: controlla internet e salva di nuovo |
| "salva per ricontrollare" nella barra in basso | hai modificato il file durante il controllo: salva di nuovo |
| "controllo non riuscito" | clic sulla scritta: il registro spiega il motivo |
| File più grandi di 1 MB | non vengono controllati |

---

# Come funziona dentro

Da qui in poi è per chi vuole **capire, modificare o impacchettare** l'estensione. Per usarla basta la parte sopra.

## L'idea in breve

L'estensione **non cerca i problemi da sola**: fa da ponte tra VS Code e due programmi, Opengrep e Gitleaks. Prende il file, lo fa controllare e mostra i risultati nell'editor.

## Cosa succede quando salvi un file

```
 1. Salvi Pagina.aspx
 2. extension.ts     si accorge del salvataggio
 3. raccolta.ts      la cartella è tra quelle ignorate? se sì, ci si ferma qui
 4. controllo.ts     copia il testo in una cartella temporanea (il file vero non si tocca)
 5. aspx_to_cs.py    traduce la pagina in C#, con gli stessi numeri di riga (solo per i WebForms)
 6. Opengrep          parte due volte insieme: con le nostre regole e con quelle standard
    Gitleaks         intanto cerca password e chiavi (se Opengrep non conosce il tipo di file, parte solo lui)
 7. archivio.ts      ricorda i problemi e nasconde quelli ignorati
 8. VS Code          mostra sottolineature, elenco, numero sullo scudo e barra in basso
 9. avviso           in basso a destra, solo se c'è qualcosa di nuovo
10. la cartella temporanea viene cancellata
```

Se salvi di nuovo mentre il controllo è in corso, quello vecchio viene fermato. Se il testo cambia prima della fine, il risultato si butta, perché le righe non corrisponderebbero più.

## Da dove arrivano le regole e le spiegazioni

| | Le nostre 49 regole | Regole standard di Semgrep |
|---|---|---|
| **Dove stanno** | `security/opengrep-rules`, copiate in `risorse/` | scaricate da internet a ogni controllo |
| **Cosa trovano** | soprattutto C#, WebForms e `web.config` | problemi noti di ogni linguaggio |
| **Frase breve** | nel file `.yml` della regola, in italiano | di Opengrep, in inglese |
| **"Come si corregge"** | `src/schede.ts`: rischio, rimedio ed esempi in italiano | testo e link di Opengrep, senza esempio nostro |

Il collegamento è il **nome della regola**: se Opengrep trova `csharp-sqli-user-input`, l'estensione cerca in `schede.ts` la scheda con quel nome. Se non c'è, mostra solo il testo della regola.

Per i **segreti** trovati da Gitleaks il consiglio è sempre lo stesso, quindi c'è una scheda unica in italiano: toglierlo dal codice e cambiarlo.

I testi sono fissi: l'estensione non inventa la correzione leggendo il codice. Gli esempi vanno adattati.

La pipeline usa sempre anche la raccolta mista `p/default`, l'estensione solo per alcuni linguaggi perché è lenta. Quindi la pipeline può trovare qualcosa in più.

## Cosa viene salvato

- **Le segnalazioni trovate: da nessuna parte.** Restano in memoria finché VS Code è aperto. Un elenco vecchio indicherebbe righe ormai spostate.
- **Quelle ignorate:** in uno spazio di VS Code sul tuo PC, fuori dal progetto. Non finiscono in git.

## Cartelle e file

| Nome | A cosa serve | In git | Nel `.vsix` |
|---|---|---|---|
| `src/` | il codice scritto da noi, in TypeScript. **Le modifiche si fanno qui** | sì | no |
| `out/` | lo stesso codice compilato in JavaScript: è quello che VS Code esegue | no | sì |
| `risorse/` | copia delle regole e di `aspx_to_cs.py` presi da `security/` | no | sì |
| `immagini/` | `icona.png`, il logo a colori nella scheda Estensioni, e `barra-laterale.svg`, lo stesso simbolo a tinta unita da cliccare nella barra a sinistra | sì | sì |
| `script/` | due piccoli programmi che partono durante la compilazione | sì | no |
| `.vscode/` | le istruzioni per F5 | sì | no |
| `node_modules/` | gli attrezzi per compilare, scaricati da `npm install` | no | no |
| `package.json` | la carta d'identità: nome, versione, comandi, pulsanti, impostazioni | sì | sì |
| `package-lock.json` | le versioni esatte degli attrezzi, uguali per tutti | sì | no |
| `tsconfig.json` | come trasformare `src/` in `out/` | sì | no |
| `.gitignore` | cosa non va in git | sì | no |
| `.vscodeignore` | cosa non va nel pacchetto `.vsix` | sì | no |
| `README.md`, `LICENSE` | questa guida e la licenza | sì | sì |
| `COME-FUNZIONA-UN-ESTENSIONE.md` | guida generale: come si scrive un'estensione da zero | sì | no |

In git va quello che **scriviamo noi**, nel pacchetto quello che serve per **far funzionare** l'estensione.

`out/`, `risorse/` e `node_modules/` **non si modificano a mano**: vengono ricreate e le modifiche andrebbero perse.

### I file di `src/`

| File | Cosa fa |
|---|---|
| `extension.ts` | **il punto di partenza:** collega comandi, salvataggio e pulsanti a tutto il resto |
| `controllo.ts` | **il motore:** traduce le `.aspx`, lancia Opengrep e Gitleaks e legge i risultati |
| `programma.ts` | fa partire i programmi esterni (Opengrep, Gitleaks e Python) |
| `raccolta.ts` | decide quali file controllare in una cartella o in git |
| `archivio.ts` | ricorda cosa è stato trovato, cosa è ignorato e cosa mostrare |
| `elenco.ts` | l'elenco delle segnalazioni, in basso e nel pannello a sinistra |
| `azioni.ts` | i pulsanti che compaiono cliccando lo scudo |
| `barra.ts` | la scritta nella barra in basso |
| `lampadina.ts` | "come si corregge" e "ignora" accanto alla riga |
| `schede.ts` | i testi e gli esempi di "Come si corregge" |
| `dettagli.ts` | il riquadro che mostra le spiegazioni |
| `installazione.ts` | la verifica di Opengrep, Gitleaks e Python |

Per leggere il codice conviene partire da `extension.ts`: in cima c'è la mappa degli altri file.

### I file di `script/`

| File | Cosa fa | Quando parte |
|---|---|---|
| `copia-risorse.js` | copia regole e `aspx_to_cs.py` da `security/` a `risorse/` | prima di compilare |
| `controlla-schede.js` | avvisa se una regola non ha la sua scheda | dopo aver compilato |

## Cosa serve per svilupparla

Oltre a Python, Opengrep e Gitleaks serve **Node.js** ([nodejs.org](https://nodejs.org)), che installa anche `npm` e `npx`:

- **`npm`** scarica gli attrezzi e lancia i comandi del progetto. È come `pip` per Python.
- **`npx`** scarica un programma e lo lancia subito, senza aggiungerlo al progetto. Qui lo usa `npm run pacchetto` per lanciare `vsce`, lo strumento di Microsoft che crea i pacchetti.

Chi usa l'estensione già impacchettata non ha bisogno di Node.js.

## I comandi

Si lanciano tutti dalla cartella `estensione-vs-code`.

| Comando | Cosa fa | Quando |
|---|---|---|
| `npm install` | scarica gli attrezzi in `node_modules/` | la prima volta |
| `npm run compile` | copia le regole, compila `src/` in `out/`, controlla le schede | dopo una modifica |
| `npm run watch` | ricompila da solo a ogni salvataggio dei `.ts` (non ricopia le regole) | mentre si lavora al codice |
| `npm run pacchetto` | crea il pacchetto `.vsix` (compila da solo) | per installarla o distribuirla |
| `code --install-extension security-tools-0.5.1.vsix` | installa il pacchetto | alla fine |
| `code --uninstall-extension Ale05-code.security-tools` | la toglie | se non serve più |

## Provarla con F5

F5 serve **solo per le prove**: accende l'estensione senza installarla.

1. Apri in VS Code proprio la cartella `estensione-vs-code`. Se apri quella sopra, F5 non trova le istruzioni.
2. La prima volta lancia `npm install`.
3. Premi **F5**. Si apre una **seconda finestra**, con scritto *Extension Development Host*: l'estensione c'è solo lì.
4. In quella finestra apri un progetto, conferma che ti fidi della cartella e clicca lo **scudo**.

Cosa succede premendo F5:

```
F5 -> .vscode/launch.json -> .vscode/tasks.json lancia "npm run compile" -> si apre la finestra di prova
```

Dopo una modifica al codice chiudi la finestra di prova e premi di nuovo F5. In alternativa lancia `npm run compile` e nella finestra di prova usa `Ctrl+Shift+P` > **Reload Window**.

Si può anche aprire la finestra di prova da terminale, già sul progetto da controllare. Questo comando **non compila**, quindi prima serve `npm run compile`:

```bash
code --extensionDevelopmentPath=/percorso/completo/estensione-vs-code /percorso/del/progetto
```

| | In prova (F5) | Installata (`.vsix`) |
|---|---|---|
| Come si accende | F5 | da sola |
| Dove c'è lo scudo | solo nella finestra di prova | in tutte le finestre |
| Dopo una modifica | F5 di nuovo | pacchetto nuovo, da reinstallare |

## Creare il pacchetto

1. Aumenta `version` in `package.json`, per esempio da `0.4.0` a `0.4.1`: così si capisce qual è il più recente.
2. Crea il pacchetto:
   ```bash
   npm run pacchetto
   ```
3. Installalo e provalo:
   ```bash
   code --install-extension security-tools-0.4.1.vsix
   ```
4. Dai il file `.vsix` a chi serve. Dovrà avere anche Opengrep, Gitleaks e Python.

Il comando elenca i file inseriti. Un `.vsix` è un normale archivio zip: chi lo riceve può leggere tutto, quindi **non deve contenere password o dati privati**. Quello che non è scritto in `.vscodeignore` finisce dentro.

## Modifiche frequenti

| Voglio cambiare... | File |
|---|---|
| una regola | `../security/opengrep-rules/`, **mai** in `risorse/` |
| una spiegazione o un esempio | `src/schede.ts` |
| i pulsanti del pannello a sinistra | `src/azioni.ts` |
| comandi, menu e impostazioni | `package.json`, più il codice in `src/extension.ts` |
| i tipi di file controllati | `REGOLE_PER_TIPO` in `src/controllo.ts` |
| le icone | `immagini/`. Quella della barra a sinistra deve essere un `.svg` a tinta unita: il colore lo sceglie VS Code |

Per una **regola nuova**: aggiungila nel file `.yml`, scrivi la sua scheda in `src/schede.ts` con lo stesso nome e lancia `npm run compile`. Alla fine deve dire che tutte le regole hanno la loro scheda.

## Scelte fatte, e perché

- **Niente controllo mentre si scrive:** ogni controllo dura qualche secondo, rallenterebbe il PC.
- **Niente correzione automatica:** su una query potrebbe rompere la pagina senza che nessuno se ne accorga.
- **Gitleaks obbligatorio:** un segreto va fermato prima del commit. Quando lo trova la pipeline è già nella cronologia di git, e bisogna cambiarlo.
- **Niente Trivy e ZAP:** controllano librerie e siti accesi, che non dipendono dal file che si sta scrivendo. Restano nella pipeline.
- **Le segnalazioni nascoste vengono sempre contate:** un elenco vuoto perché è tutto nascosto sembrerebbe un file sicuro.

## Licenza

Copyright © 2026 **Ale05-code**, licenza **MIT**: si può usare, modificare e ridistribuire lasciando il nome dell'autore e il testo della licenza. Il testo completo è nel file `LICENSE`.
