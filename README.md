<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="immagini/firma/security-tools-negativo.svg">
    <img src="immagini/firma/security-tools.svg" alt="Security Tools" width="480">
  </picture>
</p>

# Security Tools

Strumenti per trovare le **vulnerabilità nel codice** e le **password dimenticate nei file**, anche nelle vecchie pagine ASP.NET WebForms (`.aspx`) che molti strumenti moderni non coprono.

![Il marchio di Security Tools: una S a forma di scudo, l'icona dell'estensione e come appare nella barra di VS Code](immagini/anteprima.png)

## Perché è nato

Questo progetto nasce da un'esigenza pratica: **trovare le vulnerabilità in applicazioni scritte con tecnologie vecchie ma ancora in uso**, prima di tutto ASP.NET WebForms.

Molti siti aziendali girano ancora su pagine `.aspx`. Contengono login, dati personali e query al database, ma molti strumenti moderni le coprono poco o per niente. Semgrep, per esempio, conosce bene il C#, ma **non riconosce i file `.aspx`**: il codice scritto dentro le pagine viene saltato. Il rischio è doppio, perché un report senza errori fa credere che il codice sia sicuro, quando in realtà nessuno l'ha guardato.

Qui il problema è affrontato in tre modi:

1. **Una traduzione:** `aspx_to_cs.py` trasforma le pagine WebForms in C# che Semgrep sa leggere, con gli stessi numeri di riga.
2. **Regole scritte apposta** per quello che le regole standard non vedono: classi di accesso al database fatte in casa, controlli WebForms, impostazioni insicure del `web.config`.
3. **Controlli nei momenti giusti:** mentre si scrive, con l'estensione, e prima di unire il codice, con la pipeline.

Le tecnologie più recenti non sono escluse: gli stessi strumenti controllano anche JavaScript, TypeScript, Python, Java, PHP e altri linguaggi.

## Le due parti

Il progetto ha due parti, che usano **le stesse regole**:

| | Estensione VS Code | Pipeline Azure DevOps |
|---|---|---|
| **Quando controlla** | mentre scrivi, a ogni salvataggio | sulle Pull Request, ogni mese o a mano |
| **Cosa controlla** | il file aperto, una cartella o i file modificati | tutto il progetto, librerie e sito in funzione compresi |
| **Dove si vedono i risultati** | nell'editor, sulla riga | nella scheda *Scans* della run e nei report |
| **Quanto ci mette** | pochi secondi per file | da alcuni minuti in su |
| **Cartella** | [`estensione-vs-code/`](estensione-vs-code) | [`azure-pipelines.yml`](azure-pipelines.yml) |

L'estensione avvisa subito, la pipeline è la rete di sicurezza: se qualcuno non ha l'estensione o ignora un avviso, il problema viene trovato lo stesso.

## Da dove iniziare

| Voglio... | Leggi |
|---|---|
| installare o usare l'estensione per VS Code | [estensione-vs-code/README.md](estensione-vs-code/README.md) |
| la stessa estensione per Visual Studio 2022 (ancora da provare) | [estensione-visual-studio/README.md](estensione-visual-studio/README.md) |
| capire com'è fatta l'estensione, modificarla, creare il pacchetto | [la seconda parte dello stesso file](estensione-vs-code/README.md#come-funziona-dentro) |
| imparare da zero come si scrive un'estensione | [COME-FUNZIONA-UN-ESTENSIONE.md](estensione-vs-code/COME-FUNZIONA-UN-ESTENSIONE.md) |
| collegare un progetto alla pipeline | [TEMPLATE.md](TEMPLATE.md) |
| sapere cosa fa ogni scansione della pipeline | [funzionamento.md](funzionamento.md) |

## Contenuto del repo

```
├── README.md                    questo file
├── LICENSE                      licenza MIT
├── azure-pipelines.yml          la pipeline (template): tutti i job e gli step
├── TEMPLATE.md                  cos'è il template e come usarlo in un progetto
├── funzionamento.md             guida dettagliata alle scansioni
├── security/                    quello che pipeline ed estensione hanno in comune
│   ├── aspx_to_cs.py            traduce le pagine WebForms in C# per Semgrep
│   ├── semgrep-rules/           le 49 regole Semgrep scritte per questo progetto
│   └── zap/                     solo per la pipeline
│       ├── zap-targets.txt      modello: ogni progetto ha il suo
│       └── zap_auth_hook.py     aggiunge i token di autenticazione alle richieste di ZAP
├── immagini/                    logo, icone in tutti i formati e guida ai colori
├── estensione-vs-code/          l'estensione per VS Code
├── estensione-visual-studio/    la stessa estensione per Visual Studio 2022
└── .github/workflows/           crea su GitHub il pacchetto per Visual Studio
```

---

## L'estensione in breve

Cerca vulnerabilità, con Semgrep, e password o chiavi scritte nei file, con Gitleaks.

Sul PC servono **Python 3**, **Semgrep** e **Gitleaks**. Per creare il pacchetto serve anche **Node.js**.

```bash
cd estensione-vs-code
npm install
npm run pacchetto
code --install-extension security-tools-0.4.0.vsix
```

Poi si apre un progetto e si salva un file, oppure si clicca la **S a forma di scudo** nella barra a sinistra. Tutti i dettagli sono nel [README dell'estensione](estensione-vs-code/README.md).

---

## La pipeline in breve

È un **template**: è scritta qui una volta sola e gli altri progetti la richiamano con un file di poche righe.

### Cosa controlla

| Cosa | Strumento | Quando |
|---|---|---|
| Codice scritto da noi, comprese le pagine WebForms (`.aspx`, `.ascx`, `.master`, `.ashx`, `.asmx`) | Semgrep | PR / Leggera |
| Segreti nei file (password, chiavi, token) | Gitleaks | PR / Leggera |
| Configurazione dell'infrastruttura (Kubernetes, Terraform, Azure Pipelines) | Checkov | PR / Leggera |
| Dockerfile | Hadolint | PR / Leggera |
| Librerie di terze parti: vulnerabilità note e licenze | Trivy fs | Mensile / Pesante |
| Immagine Docker | Trivy image | Mensile / Pesante |
| Sito e API in esecuzione | OWASP ZAP | Mensile / Pesante |

- **PR:** solo le scansioni leggere, solo sui file modificati.
- **Mensile:** solo le scansioni pesanti, il primo giorno del mese. Si attiva nel file del progetto.
- **Manuale:** si sceglie `Leggera`, `Pesante` o `Completa` all'avvio.

### Cosa serve

- Un agent self-hosted, Linux o Windows, con Python. Il pool di default è `PC-Ale` (parametro `poolAgent`): va cambiato con il tuo.
- Docker sull'agent, per la scansione dell'immagine e per ZAP.
- L'estensione **SARIF SAST Scans Tab** su Azure DevOps, per vedere i risultati nella scheda *Scans*.

### Usarla in un progetto

1. Crea nel progetto un `azure-pipelines.yml` partendo da quello scritto in [TEMPLATE.md](TEMPLATE.md#1-il-file-nel-progetto).
2. Adatta `excludeDirs` e, se usi ZAP, crea nel progetto `security/zap/zap-targets.txt`.
3. Dai alla pipeline del progetto il permesso di leggere questo repo.
4. Crea la pipeline su Azure DevOps e aggiungi le variabili segrete che servono (tabella sotto).
5. Per farla partire sulle PR, configura la Build validation.

Ogni passo è spiegato in [TEMPLATE.md](TEMPLATE.md).

### Variabili segrete

Si creano in *Pipelines > Edit > Variables*, con *Keep this value secret*.

| Variabile | A cosa serve |
|---|---|
| `SEMGREP_APP_TOKEN` | Facoltativa: usa Semgrep Cloud. Senza, Semgrep gira con le regole gratuite |
| `ZAP_BEARER_TOKEN` | Token per l'header `Authorization` nelle scansioni API di ZAP |
| `ZAP_HEADER_TOKEN` | Token per l'header `Token` nelle scansioni API di ZAP |
| `ZAP_AUTH_URL_REGEX` | Facoltativa: limita gli URL a cui ZAP manda i token |

### Dove leggere i risultati

- Scheda **Scans** della run: tutti i risultati, tranne quelli di ZAP.
- Artifact `security-reports-light` e `security-reports-heavy`: i report completi. Quelli di ZAP sono nel secondo.

---

## Modificare le regole

Le regole stanno in `security/semgrep-rules` e valgono **sia per la pipeline sia per l'estensione**:

1. Modifica il file `.yml` e controlla che sia valido:
   ```bash
   semgrep scan --validate --metrics off --config security/semgrep-rules
   ```
2. Se la regola è nuova, aggiungi la sua spiegazione in `estensione-vs-code/src/schede.ts`.
3. **Pipeline:** la modifica vale per tutti i progetti appena arriva su `main`. Prima conviene provarla su un ramo (vedi [TEMPLATE.md](TEMPLATE.md#modificare-il-template-senza-rompere-gli-altri)).
4. **Estensione:** serve un pacchetto `.vsix` nuovo, da reinstallare.

## Attenzione

- **Mai mettere token o password nel repo.** Vanno solo nelle variabili segrete di Azure DevOps.
- **ZAP attacca davvero le API** indicate con `spec;` in `zap-targets.txt`: usare solo ambienti di **test**.
- **Zero segnalazioni non vuol dire codice sicuro.** Per esempio, nelle pagine WebForms non viene segnalato un dato salvato in un campo di classe e scritto altrove, o passato dal code-behind.

## Licenza

Copyright © 2026 **Ale05-code**. Distribuito con licenza **MIT**: si può usare, modificare e ridistribuire, anche per lavoro, a patto di lasciare il nome dell'autore e il testo della licenza. È fornito senza garanzie. Il testo completo è nel file [LICENSE](LICENSE).

Semgrep, Gitleaks, Checkov, Hadolint, Trivy e OWASP ZAP non fanno parte di questo repo: vengono installati o scaricati a parte e hanno le loro licenze. Lo stesso vale per le regole standard di Semgrep.
