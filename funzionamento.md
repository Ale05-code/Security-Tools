# Pipeline di sicurezza DevSecOps: come funziona

Questa guida spiega, passo per passo, cosa fa la pipeline `azure-pipelines.yml` e a cosa serve ogni file di questa cartella.


---

## 1. Struttura della cartella

```
Security-Tools/
├── azure-pipelines.yml                  la pipeline, in forma di template richiamato dai progetti
├── TEMPLATE.md                          cos'è il template e come collegare un progetto
├── README.md                            presentazione del repo e istruzioni rapide
├── funzionamento.md                     questa guida
├── .gitignore                           impedisce di committare token e file generati
├── LICENSE                              licenza MIT
├── estensione-vs-code/                  l'estensione per VS Code (ha il suo README)
└── security/
    ├── aspx_to_cs.py                    traduce le pagine WebForms (.aspx...) in C# per Semgrep
    ├── semgrep-rules/
    │   ├── csharp-xss.yml               regole custom: XSS in C#
    │   ├── csharp-injection.yml         regole custom: SQL injection, percorsi di file, redirect
    │   ├── javascript.yml               regole custom: reindirizzamenti e prototype pollution
    │   ├── generali.yml                 regole per più linguaggi: password, IDOR, http
    │   ├── altri-csrf.yml               regole custom: CSRF in PHP, Node, Python, Java
    │   ├── csharp-csrf.yml              regole custom: CSRF
    │   ├── csharp-altre.yml             regole custom: SSRF, XXE, deserializzazione, crittografia, password...
    │   ├── altri-linguaggi.yml          regole custom: pochi casi di JavaScript, PHP e Java non coperti
    │   └── webforms-config.yml          regole custom: configurazioni WebForms e web.config insicure
    └── zap/
        ├── zap-targets.txt              modello: i target veri stanno in ogni progetto
        └── zap_auth_hook.py             aggiunge i due header di autenticazione alle richieste di ZAP
```

---

## 2. Quadro generale

| Cosa si controlla | Strumento | Tipo | Quando |
|---|---|---|---|
| Codice scritto da noi (C#, JS, TS, C...) | **Semgrep** | SAST | PR / Leggera |
| Codice dentro le pagine WebForms (.aspx, .ascx, .master, .ashx, .asmx) | **Semgrep** + `aspx_to_cs.py` | SAST | PR / Leggera |
| Vulnerabilità C# che il registry non ha, configurazioni WebForms e `web.config` | **Semgrep** + `security/semgrep-rules/` | SAST | PR / Leggera |
| Segreti nei file (password, chiavi, token) | **Gitleaks** | Secret scanning | PR / Leggera |
| Configurazione dell'infrastruttura (Kubernetes, Terraform, Azure Pipelines) | **Checkov** | IaC | PR / Leggera |
| Come è scritto il Dockerfile | **Hadolint** | Lint Dockerfile | PR / Leggera |
| Librerie di terze parti con vulnerabilità note (CVE) e licenze | **Trivy fs** | SCA | Mensile / Pesante |
| Contenuto dell'immagine Docker | **Trivy image** | Container scanning | Mensile / Pesante |
| Applicazione in esecuzione (sito e API) | **OWASP ZAP** | DAST | Mensile / Pesante |

- **SAST** (Static Application Security Testing) legge il codice senza eseguirlo.
- **DAST** (Dynamic) attacca l'applicazione mentre gira.
- **SCA** (Software Composition Analysis) controlla le librerie usate.

Le scansioni sono divise in due gruppi per non sovraccaricare il PC dell'agent:
- **leggere**: dipendono dal codice cambiato e sono veloci, quindi girano su ogni PR;
- **pesanti**: scaricano database di vulnerabilità, costruiscono immagini o attaccano un sito, quindi girano una volta al mese.

---

## 3. Quando parte la pipeline

Si decide nel file `azure-pipelines.yml` **di ogni progetto**, non nel template (vedi [TEMPLATE.md](TEMPLATE.md)):

```yaml
trigger: none     # NON parte ad ogni push
pr: none          # le PR si configurano da DevOps (vedi sotto)
# schedules: '0 2 1 * *'   # primo giorno del mese alle 02:00 UTC (per ora commentato)
```

| Come parte | `Build.Reason` | Cosa esegue |
|---|---|---|
| **Pull Request** | `PullRequest` | solo il job **leggero**, solo sui **file modificati** dalla PR |
| **Mensile** (schedule) | `Schedule` | solo il job **pesante**, su tutto il repo. `always: true`: parte anche senza nuovi commit, perché le nuove CVE escono anche se il codice non cambia |
| **Manuale** | `Manual` | dipende dal parametro `tipoScansione`: `Leggera`, `Pesante` o `Completa` (tutto) |

### Avvio sulle PR

Non si configura nel YAML ma da DevOps:
`Project settings > Repositories > <repo> > Policies > <ramo, es. develop> > Build validation > +`
- si sceglie la pipeline del progetto;
- si mette il **Path filter** scritto in [TEMPLATE.md](TEMPLATE.md), punto 3, così parte solo se la PR modifica file di codice o configurazione e non immagini o documenti;
- con **Policy requirement = Required** la PR non si può completare se la pipeline fallisce. Serve per bloccare i segreti con `bloccaPrSuSegreti`.

### Schedule

Nel blocco `schedules.branches.include` va indicato il ramo del progetto su cui far girare il controllo mensile. Per ora il blocco è commentato: per attivarlo si toglie il `# ` iniziale.

---

## 4. Parametri

| Parametro               | Default                                            | A cosa serve                                                                                                                                                                                                                                   |
| ----------------------- | -------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `tipoScansione`         | `Leggera`                                          | Solo run manuali: `Leggera` = come una PR, `Pesante` = come il mensile, `Completa` = tutto                                                                                                                                                     |
| `ramoConfronto`         | `' '` (vuoto)                                      | Solo run manuali Leggera: se scrivi ad esempio `develop`, controlla solo i file che il tuo ramo ha cambiato rispetto a `develop` (come farebbe la PR). Vuoto = tutto il repo. Il default è uno spazio perché DevOps non accetta stringhe vuote |
| `bloccaPrSuSegreti`     | `false`                                            | `true` = se Gitleaks trova un segreto la PR **fallisce**. `false` = il segreto finisce nel report ma la PR passa                                                                                                                               |
| `scanJobs`              | `1`                                                | Processi paralleli di Semgrep e Trivy: più alto è più veloce ma usa più RAM                                                                                                                                                                    |
| `semgrepConfig`         | `p/default;p/c;p/csharp;p/javascript;p/typescript` | Ruleset del registry Semgrep, separati da `;`. Elenco: https://semgrep.dev/explore                                                                                                                                                             |
| `semgrepRegoleCustom`   | `security/semgrep-rules`                           | Cartella di `Security-Tools` con le **nostre** regole Semgrep (XSS C# e WebForms). Vuoto = non usarle. Se la cartella non esiste viene saltata con un avviso                                                                                                       |
| `semgrepMaxMemoryMb`    | `0`                                                | Memoria massima per processo Semgrep. 0 = nessun limite. Se > 0, i file che la superano vengono **saltati**                                                                                                                                    |
| `excludeDirs`           | `node_modules;wwwroot/lib;lib;bin;obj;...`         | Cartelle escluse da **tutte** le scansioni: librerie di terzi e output di build. Va adattato a ogni progetto                                                                                                                                   |
| `semgrepTimeoutMinutes` | `15`                                               | Dopo questo tempo Semgrep viene interrotto e la pipeline prosegue                                                                                                                                                                              |
| `analizzaWebForms`      | `true`                                             | Abilita lo step che traduce e analizza le pagine `.aspx`                                                                                                                                                                                       |
| `trivyScannersMensile`  | `vuln,license`                                     | Cosa controlla Trivy fs. `license`                                                                                                                                                                                                             |
| `runCheckov`            | `true`                                             | Abilita Checkov                                                                                                                                                                                                                                |
| `checkovFrameworks`     | `kubernetes;terraform;azure_pipelines`             | Cosa controlla Checkov. `dockerfile` è tolto apposta: ci pensa Hadolint                                                                                                                                                                        |
| `runDockerImageScan`    | `true`                                             | Abilita build + Trivy image                                                                                                                                                                                                                    |
| `zapTargetsFile`        | `security/zap/zap-targets.txt`                     | File con i target di ZAP, dentro il **progetto**                                                                                                                                                                                                                       |
| `poolAgent` | `PC-Ale` | Pool di agent su cui girano i job |

---

## 5. Variabili

| Variabile | Cosa contiene |
|---|---|
| `RUN_LIGHT` | `True` se deve partire il job leggero: PR, oppure manuale non `Pesante` |
| `RUN_HEAVY` | `True` se deve partire il job pesante: schedule, oppure manuale non `Leggera` |
| `PR_DIFF_MODE` | Parte da `False`. Lo step "File modificati" la mette a `True` se si devono controllare solo i file cambiati |
| `PR_CHANGED_FILES` | Percorso di un file temporaneo con l'elenco dei file modificati, uno per riga |
| `DIFF_BASE` | Commit da cui confrontare, usato da Semgrep con `--baseline-commit` |
| `TOOLS_CACHE_DIR` | Cartella persistente sull'agent dove restano binari e venv. Così non si riscaricano a ogni run |
| `TRIVY_CACHE_DIR` | Cartella persistente con il database CVE di Trivy |
| `TOOLS_DIR` | Cartella in cui viene scaricato `Security-Tools`, da cui si leggono script, regole e hook |

Il parametro `poolAgent` (default `PC-Ale`) indica il pool dell'agent self-hosted su cui gira tutto. La pipeline funziona sia su agent Linux che Windows.

---

## 6. Job 1: scansione leggera

**Nome:** `light_security_scan`. **Parte se:** `RUN_LIGHT = True`. **Timeout:** 45 minuti.

Gli step girano in quest'ordine.

### 6.1 Checkout

Scarica **due repo**: il progetto da controllare (`checkout: self`, nella cartella `s`) e `Security-Tools` (`checkout: tools`, nella cartella `tools`), da cui si prendono script e regole. Per il progetto:
- `fetchDepth: 2`: scarica solo gli ultimi 2 commit, non tutta la cronologia. Nelle PR Azure fa il checkout del commit di **merge** (PR + ramo di destinazione), quindi `HEAD^1` è la punta del ramo di destinazione e basta per sapere cosa cambia la PR;
- `persistCredentials: true`: lascia a git le credenziali, servono per scaricare il ramo indicato in `ramoConfronto`.

### 6.2 Setup - PowerShell (cached)

Solo su Linux: se `pwsh` non c'è, lo scarica una volta in `TOOLS_CACHE_DIR`, senza sudo e senza installare niente sul PC. Tutti gli step successivi sono script PowerShell, così la stessa pipeline va bene su Linux e Windows.

### 6.3 Setup - File modificati nella PR

Decide se controllare **tutto il repo** o **solo i file cambiati**:

1. **Se è una PR:** verifica che `HEAD` sia un commit di merge (`HEAD^2` esiste) e usa `HEAD^1` come base.
2. **Se è una run manuale con `ramoConfronto`:** scarica quel ramo (`git fetch --depth=200`) e calcola il punto in cui il ramo attuale si è staccato (`git merge-base`). Così le modifiche fatte nel frattempo sull'altro ramo non vengono contate come tue.
3. **Altrimenti:** esce e si scansiona tutto.
4. Con `git diff --name-only --diff-filter=ACMR` prende i file **A**ggiunti, **C**opiati, **M**odificati e **R**inominati. Quelli cancellati non servono. Toglie quelli dentro `excludeDirs`.
5. Scrive l'elenco in `pr-changed-files.txt` e imposta `PR_CHANGED_FILES`, `DIFF_BASE` e `PR_DIFF_MODE = True`.

Se qualcosa va storto (commit o ramo non trovato) si scansiona tutto, per sicurezza.

### 6.4 Setup - Venv SAST/IaC (cached)

Crea **una volta** un ambiente Python (`venv_light_v1` in `TOOLS_CACHE_DIR`) con `semgrep` e `checkov`, e lo aggiunge al PATH. Il file `.installed_ok` segna che è pronto: dalle run successive l'installazione viene saltata.
Per aggiornare Semgrep o Checkov basta cambiare il nome del venv (ad esempio `venv_light_v2`): verrà ricreato da zero.

### 6.5 SAST - Semgrep

Analizza il codice sorgente cercando pattern vulnerabili. Lavora sull'albero sintattico (AST), non sul semplice testo.

1. Prepara le esclusioni: `excludeDirs` più `*.min.js`, `*.bundle.js`, `*.map`.
2. Imposta i limiti: 30 secondi per regola su ogni file, file più grandi di 1 MB saltati.
3. In modalità PR aggiunge `--baseline-commit DIFF_BASE`: Semgrep riporta **solo i problemi introdotti** dalla PR, non quelli che c'erano già.
4. Regole usate: i ruleset di `semgrepConfig` **più** la cartella `semgrepRegoleCustom`, se esiste.
5. Due modalità:
	   - **senza** `SEMGREP_APP_TOKEN`: `semgrep scan` con le regole sopra. È gratuito, senza account
	   - **con** `SEMGREP_APP_TOKEN`: `semgrep ci --pro-intrafile`, cioè Semgrep Cloud con analisi più profonda. `semgrep ci` usa le regole configurate sul cloud e non accetta `--config`, quindi le **regole custom** girano in una seconda scansione con report `semgrep-custom.sarif`.
6. Report: `semgrep.sarif`.

**Limite:** Semgrep riconosce il linguaggio dall'estensione. Le pagine `.aspx`, `.ascx` e `.master` le **salta senza avvisare**: per quelle c'è lo step successivo.

### 6.6 SAST - Semgrep (pagine WebForms .aspx)

Parte solo se `analizzaWebForms = true`. Serve perché nelle pagine WebForms c'è codice C# che Semgrep da solo non vedrebbe mai.

1. Prende `security/aspx_to_cs.py` da `Security-Tools`. Se non esiste: avviso e salta.
2. Se nel repo non ci sono `.aspx`, `.ascx`, `.master`, `.ashx` o `.asmx`: salta.
3. Lancia `aspx_to_cs.py`, che traduce le pagine in file `.cs` in una cartella temporanea. In modalità PR traduce **solo le pagine modificate**.
4. Lancia Semgrep su quella cartella, con le stesse regole dello step precedente più le regole custom. Il percorso delle regole custom viene reso **assoluto**, perché Semgrep gira dentro la cartella temporanea.
5. Report: `semgrep-aspx.sarif`. Nel report il file si chiama `Pagina.aspx.cs`: togliendo `.cs` hai la pagina vera, e **il numero di riga è lo stesso**.
6. Cancella la cartella temporanea.

### 6.7 IaC Scanning - Checkov

Controlla che i file di configurazione dell'**infrastruttura** siano sicuri. Legge il testo e non esegue niente.
- Framework: `checkovFrameworks` (Kubernetes, Terraform, Azure Pipelines).
- Esempi di problemi: container `privileged`, storage pubblico, segreti in chiaro nelle pipeline.
- In PR controlla solo i file modificati con estensione `.tf`, `.tfvars`, `.yml`, `.yaml` o `.json`.
- `--skip-download`: non contatta la piattaforma Prisma Cloud.
- Report: `checkov/results_sarif.sarif`.

### 6.8 Dockerfile Scanner - Hadolint

Controlla che il **Dockerfile** sia scritto bene. Non costruisce l'immagine.
- Parte solo se c'è almeno un `Dockerfile*` (in PR: solo quelli modificati).
- Passa i comandi `RUN` a ShellCheck, che trova errori negli script bash.
- Il binario (versione 2.12.0) viene scaricato una volta in `TOOLS_CACHE_DIR`.
- Report: un `hadolint-<percorso>.sarif` per ogni Dockerfile.

### 6.9 Secret Scanning - Gitleaks

Cerca segreti nei file: chiavi AWS, token GitHub, chiavi private, connection string, password.
- Usa due tecniche:
	  - **regex** per i formati noti;
	  - **entropia**: una stringa molto "casuale" è probabilmente una chiave.
- In PR copia **solo i file modificati** in una cartella temporanea e scansiona quella.
- Configurazione:
	  - se nel repo c'è `.gitleaks.toml` usa quello;
	  - altrimenti genera una config temporanea che estende quella di default ed esclude `excludeDirs`.
- È **l'ultimo** step di scansione apposta: se blocca la PR, gli altri report sono già pronti e vengono comunque pubblicati.
- Con `bloccaPrSuSegreti = true` lo step fallisce e la PR viene bloccata.
- Report: `gitleaks.sarif`.

### 6.10 Raccogli report SARIF e Pubblica

1. Copia tutti i `.sarif` prodotti in una cartella `sarif/`.
2. La pubblica come artifact `sarif-light`, che serve al job 3.
3. Pubblica tutta la cartella dei report come artifact `security-reports-light`.

Tutti e tre gli step hanno `condition: always()`: girano anche se uno step precedente è fallito.

Quasi tutti gli step di scansione hanno `continueOnError: true`: se uno strumento si rompe la pipeline non si ferma, e lo step appare in arancione con un warning.

---

## 7. Job 2: scansione pesante

**Nome:** `heavy_security_scan`. **Parte se:** `RUN_HEAVY = True`. **Timeout:** 120 minuti. Controlla sempre **tutto** il repo.

### 7.1 Checkout e Setup PowerShell

Come nel job 1 (progetto e `Security-Tools`), ma con `fetchDepth: 1`: la cronologia non serve.

### 7.2 SCA + Licenze - Trivy fs

Controlla le **librerie di terze parti**.
1. Scarica Trivy (versione 0.69.3) una volta in `TOOLS_CACHE_DIR`.
2. Scarica o aggiorna il **database CVE** in `TRIVY_CACHE_DIR`. È la parte pesante.
3. Scanner `vuln`: trova i file delle dipendenze di qualsiasi linguaggio (NuGet, `package-lock.json`, `requirements.txt`, `pom.xml`, `go.mod`...) e confronta le versioni con il database: librerie con **vulnerabilità note**.
4. Scanner `license`: segnala le licenze problematiche.
5. Report: `trivy-fs-mensile-report.json` (completo) più `trivy-fs-mensile.sarif`, una copia convertita con `trivy convert` senza rifare la scansione.

### 7.3 Container Scanning - Trivy image

Parte solo se `runDockerImageScan = true`, se c'è un `Dockerfile` e se Docker è disponibile.
1. **Costruisce** l'immagine dal **primo** Dockerfile trovato (`docker build`).
2. Apre i layer e elenca pacchetti di sistema e librerie installate.
3. Li confronta con il database CVE già scaricato dallo step precedente (`--skip-db-update`).
4. Report: `trivy-image-report.json` + `trivy-image.sarif`.
5. Cancella l'immagine temporanea.

### 7.4 DAST - OWASP ZAP

Attacca **dall'esterno** l'applicazione **già in esecuzione**. È l'unico test a runtime.

1. Legge `zapTargetsFile`, una riga per target (vedi §9.4):
	   - `spec;<swagger>`: **API Scan, attivo**. Legge gli endpoint dallo Swagger e prova davvero SQL injection, XSS, command injection, path traversal...;
	   - `url;<sito>`: **Baseline Scan, passivo**. Naviga 5 minuti e controlla header, cookie e messaggi d'errore, **senza attaccare**.
2. Se il file manca, è vuoto o Docker non c'è: avviso e salta.
3. **Autenticazione delle API** (passo 2 di "chi fa cosa", vedi §9.5): legge i token e li porta fino a ZAP.
	   - **JWT:** `ZAP_BEARER_TOKEN`, scritto a mano.
	   - **Token semplice:** `ZAP_HEADER_TOKEN`. Facoltativa: `ZAP_AUTH_URL_REGEX`.
	   - Le variabili non definite vengono ignorate. Azure lascia il testo `$(NOME)` e lo script lo riconosce.
	   - Se c'è almeno un token, passa a ZAP `--hook=.../zap_auth_hook.py`, che aggiunge gli header a ogni richiesta.
	   - I token arrivano al container con `docker run -e NOME`, **solo il nome**: Docker prende il valore dall'ambiente, così non compare nella riga di comando né nei log.
	   - Se non c'è nessun token, compare un warning e la scansione API parte **senza** autenticazione: gli endpoint protetti rispondono 401.
4. Lancia ZAP in Docker (`ghcr.io/zaproxy/zaproxy:stable`) per ogni target.
	   - Per le API ci sono dei limiti di durata: 20 minuti in totale, 4 minuti per regola.
	   - I token valgono **solo** per le righe `spec;`.
5. Report: `zap-api-report-<nome>.json/.html` e `zap-baseline-report-<nome>.json/.html`. ZAP **non** produce SARIF, quindi i suoi report si trovano solo nell'artifact `security-reports-heavy`.

### 7.5 Raccogli e Pubblica

Come nel job 1: artifact `sarif-heavy` e `security-reports-heavy`.

---

## 8. Job 3: pubblicazione nella scheda Scans

**Nome:** `publish_sarif`. Parte **dopo** gli altri due, sempre (`always()`).

Perché esiste: l'estensione *SARIF SAST Scans Tab* legge **solo** l'artifact chiamato esattamente `CodeAnalysisLogs`, e in una run non possono esistere due artifact con lo stesso nome. Quindi:
1. scarica `sarif-light` e `sarif-heavy`, solo per i job che hanno girato;
2. li mette nella stessa cartella;
3. li pubblica **una volta sola** come `CodeAnalysisLogs`.

---

## 9. I file di supporto

### 9.1 `security/aspx_to_cs.py`: traduttore delle pagine WebForms

**Problema:** Semgrep sceglie il linguaggio dall'estensione e non conosce `.aspx`. Tutto il C# scritto dentro le pagine non verrebbe **mai** analizzato. Non esistono regole nel registry per le `.aspx`.

**Soluzione:** tradurre la pagina in C#, nello stesso modo in cui la compila ASP.NET. Così valgono **tutte** le regole del registry (SQL injection, command injection, path traversal, SSRF, deserializzazione, crittografia...) senza scriverne di nuove.

| Nella pagina | Diventa nel `.cs` |
|---|---|
| `<%@ Import Namespace="X" %>` | `using X;` |
| `<script runat="server"> ... </script>` | membri di una classe finta `__AspxPage` |
| `<% codice %>` | codice C# dentro un metodo finto `__RenderN()` |
| `<%= espressione %>` | `Response.Write(espressione);` |
| `<%# espressione %>` (data binding) | `Response.Write(espressione);` |
| `<%: espressione %>`, `<%#: espressione %>` | `Response.Write(HttpUtility.HtmlEncode(espressione));` |
| `<%-- commento --%>`, `<%$ ... %>`, altre direttive | ignorati |
| HTML, CSS, JavaScript lato client | righe vuote |
| `.ashx`, `.asmx` | il codice dopo la direttiva iniziale, così com'è |

Altri dettagli:
- **I numeri di riga restano identici** all'originale: ogni pezzo tradotto ha lo stesso numero di andate a capo. Un problema alla riga 85 di `Pagina.aspx.cs` è alla riga 85 di `Pagina.aspx`.
- Riconosce anche le varianti con lo spazio (`<% #Eval(...) %>`, `<% =x %>`), che ASP.NET accetta.


**Non copre:** le direttive `<%@ Page ... %>`, perché sono configurazione e non codice. Ci pensa `webforms-config.yml`.

### 9.2 `security/semgrep-rules/csharp-xss.yml`: regole XSS in C#

**Problema:** il registry gratuito (`p/csharp`, `p/default`, `p/xss`, `p/owasp-top-ten`, `p/security-audit`) **non ha regole XSS per C# classico**. Un `Response.Write(Request["x"])` non viene segnalato.

**Come funzionano:** sono regole **taint**, che seguono il dato dall'origine alla destinazione:
- **source**: input dell'utente;
- **sink**: punto in cui il dato viene scritto nella pagina;
- **sanitizer**: codifica che rende il dato innocuo.

Se il dato va dalla source al sink senza passare da un sanitizer, c'è un problema. Valgono per **tutti** i `.cs` del repo e per le pagine `.aspx` tradotte.

**Sorgenti (input dell'utente), uguali per tutte le regole:**
- `Request[...]`, `Request.QueryString`, `.Form`, `.Params`, `.Cookies`, `.Headers`, `.ServerVariables`, `.RawUrl`, `.Url`, `.UrlReferrer`, `.PathInfo`, `.UserAgent`... anche via `HttpContext.Current.Request`;
- controlli WebForms che arrivano dal browser: `.Text`, `.Value`, `.SelectedValue`, `.SelectedItem` di controlli il cui nome inizia con `txt`, `tb`, `hid`, `hf`, `hdn`, `ddl`, `cmb`, `cbo`, `rdb`, `rbl`, `chk`, `cbl`, `sel`, `lst`, `inp`, `input`, anche con `this.` davanti (`this.txtNome.Text`). Il tipo del controllo è nel `.designer.cs`, che Semgrep non vede insieme alla pagina, quindi si usa la **convenzione dei nomi**. 
- `.Text` e `.SelectedValue` di controlli con **qualsiasi altro nome** (`NomeUtente.Text`), tranne etichette, pulsanti e link (`lbl`, `lit`, `btn`, `lnk`...). Si segnala in più per non perdere i progetti con altre convenzioni;
- parametri `string` delle action MVC / ASP.NET Core (classi che ereditano da `Controller`, `ControllerBase`, `ApiController`).

**Le quattro regole:**

| Regola | Gravità | Sink (dove il dato fa danni) | Sanitizer accettati |
|---|---|---|---|
| `csharp-xss-html` | ERROR | `Response.Write`, `Response.Output.Write`, `HtmlTextWriter.Write`, `InnerHtml`, `Label/Literal.Text =` (che **non** codificano; `TextBox` è escluso perché codifica), `new LiteralControl`, `Html.Raw`, `HtmlString`, `MvcHtmlString.Create` | `HtmlEncode`, `HtmlAttributeEncode`, `HtmlEncoder.Encode` |
| `csharp-xss-javascript` | ERROR | `RegisterStartupScript`, `RegisterClientScriptBlock`, `OnClientClick`, attributi `on*` (`onclick`...) | **solo** `JavaScriptStringEncode` / `JavaScriptEncode`: `HtmlEncode` in JavaScript **non basta** |
| `csharp-xss-url` | WARNING | `NavigateUrl`, `ImageUrl`, `HRef`, `Src`, `PostBackUrl`, attributi `href`/`src`/`action` | `UrlEncode`, `UrlPathEncode`, `Uri.EscapeDataString`: `HtmlEncode` non ferma `javascript:...` |
| `csharp-xss-stored-audit` | INFO | come `csharp-xss-html` | come `csharp-xss-html` |

La regola `csharp-xss-stored-audit` riguarda l'XSS **memorizzato**: la sorgente sono i dati letti dal **database** (`Eval(...)`, `Bind(...)`, `DataBinder.Eval`, `reader.GetString`, `QueryScalar(...)`, `ExecuteScalar()`, e il campo letto per nome da qualsiasi variabile: `dr["campo"]`, `cliente["campo"]`, `dt.Rows[0]["campo"]`, esclusi `Session`, `ViewState`, configurazione e attributi HTML). È solo INFO perché molti campi sono innocui (ID, date) e non si può sapere quali siano modificabili dagli utenti: è una **lista da verificare a mano**.

**Sanitizer comuni a tutte** (oltre a quelli in tabella):
- conversioni a numero, data o Guid (`int.Parse`, `Convert.ToInt32`, `Guid.Parse`...): eliminano qualsiasi markup;
- Base64, cifratura e hash (`Convert.ToBase64String`, metodi con `Encrypt`, `Hash`, `Base64` in qualsiasi punto del nome, es. `ComputeHash`). Esclusi i `From...` come `FromBase64String`, che decodificano;
- **risultati delle query** (`DBCaller.Query`, `QueryScalar`, `ExecuteReader`, `ExecuteScalar`, metodi Dapper ed EF...). Il dato che esce da una query viene dal DB, non direttamente dall'utente, e lo gestisce la regola `stored-audit` (per la quale `QueryScalar` ed `ExecuteScalar` sono invece sorgenti).

#### `security/semgrep-rules/csharp-injection.yml`: SQL injection, file e redirect

**Problema:** le regole del registry conoscono solo le classi standard, come `SqlCommand`. Se il progetto usa una classe propria (`DBCaller.Query(...)`) non segnalano nulla. Qui si guarda il **nome del metodo** (`Query`, `QueryScalar`, `ExecuteReader`...), quindi vale per qualsiasi classe e progetto.

Sono regole taint con le stesse sorgenti di `csharp-xss.yml`:

| Regola | Gravità | Cosa segnala | Come si corregge |
|---|---|---|---|
| `csharp-sqli-user-input` | ERROR | input dell'utente dentro il **testo** di una query | passarlo come parametro: `DBCaller.Query("... = @id", valore)` |
| `csharp-sqli-concat-audit` | INFO | query costruita unendo pezzi variabili (`+`, `+=`, `$"..."`, `string.Format`) | controllare da dove arrivano i pezzi. **Lista da verificare a mano** |
| `csharp-path-traversal` | ERROR | input dell'utente usato come percorso di un file | `Path.GetFileName(...)` e controllo della cartella |
| `csharp-open-redirect` | WARNING | input dell'utente usato come indirizzo di `Response.Redirect` | accettare solo pagine interne |

Non vengono segnalati i valori passati come **parametri** della query, i testi fissi divisi su più righe e i redirect che iniziano con un indirizzo fisso (`"Pagina.aspx?id=" + x`).

**Limite:** il dato viene seguito solo dentro lo stesso file. Se una pagina passa l'input a un metodo di un'altra classe che costruisce la query, `csharp-sqli-user-input` non lo vede. Per questo c'è anche `csharp-sqli-concat-audit`.

#### `security/semgrep-rules/csharp-altre.yml`: altre vulnerabilità C#

**Problema:** provando codice vulnerabile di esempio, le regole gratuite per C# trovavano solo una piccola parte dei casi. Per Python, Java, Go, PHP e JavaScript quelle del registry coprono invece i casi principali: i pochi mancanti sono in `altri-linguaggi.yml` (SQL injection e SSRF in JavaScript, redirect in PHP e Java, password con MD5/SHA1 in PHP).

**Parte A: input dell'utente che arriva in un punto pericoloso** (taint, stesse sorgenti di `csharp-xss.yml`)

| Regola | Gravità | Cosa segnala |
|---|---|---|
| `csharp-ssrf` | ERROR | il server si collega a un indirizzo scelto dall'utente |
| `csharp-ldap-injection` | ERROR | input dentro una ricerca in Active Directory |
| `csharp-unsafe-reflection` | ERROR | l'utente sceglie quale classe caricare |
| `csharp-header-injection` | WARNING | input dentro un header HTTP |
| `csharp-regex-injection` | WARNING | l'utente sceglie l'espressione regolare (può bloccare il server) |
| `csharp-log-injection` | INFO | input scritto nei log |
| `csharp-email-html-injection` | INFO | input dentro il testo di una email |

**Parte B: codice insicuro di per sé**

| Regola | Gravità | Cosa segnala |
|---|---|---|
| `csharp-insecure-deserialization` | ERROR | `BinaryFormatter`, `LosFormatter`, `TypeNameHandling.All`... |
| `csharp-xxe` | ERROR | XML letto con le entità esterne attive |
| `csharp-tls-validation-disabled` | ERROR | certificati HTTPS non controllati |
| `csharp-hardcoded-password`, `csharp-hardcoded-crypto-key` | ERROR | password e chiavi scritte nel codice |
| `csharp-tls-old-version`, `csharp-weak-hash`, `csharp-weak-cipher` | WARNING | TLS vecchio, MD5/SHA1, DES/3DES/ECB |
| `csharp-unrestricted-upload` | WARNING | file caricati salvati col nome originale |
| `csharp-error-details-exposed` | WARNING | dettagli degli errori mostrati all'utente |
| `csharp-cors-any-origin`, `csharp-zip-slip` | WARNING | CORS aperto a tutti, zip che scrivono fuori dalla cartella |
| `csharp-insecure-random` | INFO | `Random`: un problema solo se genera password, token o codici |

**Cosa nessuna regola può trovare:** gli errori di logica. Per esempio una pagina che non controlla se l'utente ha il permesso, o un ID nell'indirizzo che mostra i dati di un altro. Servono una verifica a mano e i test sull'applicazione.

#### `security/semgrep-rules/csharp-csrf.yml`: CSRF

| Regola | Cosa segnala |
|---|---|
| `csharp-csrf-handler` | `Page_Load` / `ProcessRequest` che legge la richiesta e modifica dati (o invia mail), in un file che non nomina nessuna protezione |
| `csharp-csrf-mvc` | azione `[HttpPost]` / `[HttpPut]` / `[HttpDelete]` senza `[ValidateAntiForgeryToken]` |
| `csharp-csrf-webmethod-get` | `UseHttpGet = true` |

Sono avvisi **da verificare**. Limiti: non controllano gli eventi dei pulsanti WebForms; una protezione messa altrove (master page, classe base, modulo) non viene vista; basta che il file nomini una protezione, anche in un commento, perché non segnali niente.

#### `security/semgrep-rules/altri-csrf.yml`: CSRF negli altri linguaggi

| Regola | Cosa segnala |
|---|---|
| `php-csrf` | file PHP che legge la richiesta e modifica dati senza token |
| `express-csrf` | rotta Express POST/PUT/PATCH/DELETE in un file senza protezione |
| `python-csrf-disattivato` | `@csrf_exempt` o `WTF_CSRF_ENABLED = False` |
| `flask-csrf` | rotta Flask che modifica dati in un file senza protezione |
| `spring-csrf-disattivato` | `csrf().disable()` in Spring Security |

Avvisi da verificare: guardano un file alla volta, quindi una protezione attivata altrove non viene vista.

#### `security/semgrep-rules/generali.yml`: regole per più linguaggi

| Regola | Cosa segnala |
|---|---|
| `password-posta-nel-codice` | password SMTP o di rete scritta nel codice |
| `password-database-in-chiaro` | password in una stringa di connessione |
| `password-in-get` | password inviata in GET |
| `script-esterno-in-http` | script, iframe o CSS caricato in http |
| `idor-id-utente-dalla-richiesta` | id dell'utente preso dalla richiesta (da verificare) |

Limiti: guardano il testo di un file alla volta. Gli invii di mail senza limite non hanno una regola.

#### `security/semgrep-rules/javascript.yml`: JavaScript

| Regola | Cosa segnala |
|---|---|
| `js-redirect-da-indirizzo` | la pagina cambia indirizzo usando un pezzo dell'indirizzo attuale o di provenienza |
| `js-prototype-pollution-ciclo` | un ciclo che scende in un oggetto con nomi variabili |

Coprono casi che le raccolte standard, senza account, non segnalano. Sono avvisi da verificare: per esempio ricaricare la stessa pagina viene segnalato ma è innocuo.

### 9.3 `security/semgrep-rules/webforms-config.yml`: configurazioni WebForms insicure

Regole `regex` (confronto sul testo) sulle pagine `.aspx`, `.ascx` e `.master` e sul `web.config`. Girano nello step Semgrep principale, direttamente sui file originali. Il valore è riconosciuto sia tra virgolette (`"false"`) sia tra apici singoli (`'false'`).

| Regola | Cerca | Gravità | Perché è un problema |
|---|---|---|---|
| `webforms-validaterequest-disabled` | `validateRequest="false"` | WARNING | disattiva il filtro ASP.NET contro HTML/script nei parametri |
| `webforms-eventvalidation-disabled` | `enableEventValidation="false"` | WARNING | il server accetta postback con valori manipolati (opzioni non mostrate, ID di altri utenti) |
| `webforms-viewstatemac-disabled` | `enableViewStateMac="false"` | ERROR | ViewState non firmato: manomissione, fino all'esecuzione di codice (deserializzazione) |
| `webforms-viewstate-encryption-never` | `viewStateEncryptionMode="Never"` | WARNING | il ViewState è leggibile da chiunque |
| `webforms-request-validation-legacy` | `requestValidationMode="2.0"` (solo `.config`) | INFO | la validazione vale solo per le `.aspx`, non per handler e servizi |
| `webconfig-machinekey-hardcoded` | chiavi scritte in `<machineKey>` | ERROR | chi legge il repo può falsificare ViewState e cookie di login |
| `webconfig-password-in-clear` | password dentro `connectionString` | ERROR | password del database leggibile nel repo |
| `webconfig-forms-protection` | `<forms protection="None">` (o solo parziale) | ERROR | cookie di login leggibile o modificabile |
| `webconfig-custom-errors-off`, `webconfig-debug-enabled`, `webforms-trace-enabled` | errori completi, debug e trace attivi | WARNING | mostrano dettagli interni |
| `webconfig-cookies-insecure`, `webconfig-cookieless-session` | cookie senza `httpOnly`/HTTPS, sessione nell'indirizzo | WARNING | la sessione può essere rubata |
| `webconfig-directory-browsing`, `webconfig-header-checking-disabled`, `webconfig-cors-any-origin` | elenco dei file visibile, header non controllati, CORS aperto | WARNING | espongono file e risposte |

Le regole guardano il file nel repo: sul server può essere diverso, per esempio con `Web.Release.config`.

**Un file di regole non valido blocca l'intera scansione Semgrep.**

### 9.4 `security/zap/zap-targets.txt`: target di OWASP ZAP

Una riga per target, nel formato `tipo;indirizzo`. Le righe vuote e quelle che iniziano con `#` sono ignorate.

```
spec;https://<sito-di-test>/swagger/docs/v1     -> API Scan ATTIVO (attacca gli endpoint)
url;https://<sito-di-test>/                     -> Baseline PASSIVA (osserva, non attacca)
spec;security/zap/openapi.json                  -> spec salvata nel repo (percorso relativo)
```

Per cambiare cosa analizza ZAP si modifica questo file, non la pipeline. **È specifico di ogni progetto:** sta nel repo del progetto, non in `Security-Tools`. Quello di questo repo è solo un modello.

### 9.5 `security/zap/zap_auth_hook.py`: autenticazione di ZAP

**Non va mai lanciato a mano.** Lo esegue ZAP da solo, appena si avvia, perché la pipeline avvia ZAP con l'opzione `--hook=/zap/hook/zap_auth_hook.py`. `/zap/hook` è la cartella `security/zap` di `Security-Tools`, montata nel container in sola lettura.

**Chi fa cosa.** Perché ZAP mandi i token servono tre passaggi, fatti da tre "attori" diversi. Lo script fa **solo l'ultimo**:

| Passaggio                  | Chi lo fa                                    | Cosa succede                                                                                                                                    |
| -------------------------- | -------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| 1. **Procurare il token**  | **tu**, a mano                               | copi il JWT in `ZAP_BEARER_TOKEN` e il token semplice in `ZAP_HEADER_TOKEN`, variabili segrete di Azure DevOps. Nessuno li genera in automatico |
| 2. **Portarlo fino a ZAP** | la **pipeline** (step *DAST - OWASP ZAP*)    | legge le variabili segrete, le passa al container Docker di ZAP come variabili d'ambiente e avvia ZAP con `--hook`                              |
| 3. **Farlo usare a ZAP**   | lo **script** `zap_auth_hook.py`, dentro ZAP | configura ZAP perché aggiunga `Authorization: Bearer ...` e `Token: ...` a **ogni** richiesta                                                   |

Il passaggio 3 è quello che nell'interfaccia di ZAP si fa a mano aggiungendo gli header. Lo script serve perché in pipeline ZAP gira da solo, senza nessuno che inserisca i token.

Viene usato solo se ci sono tutte e tre queste condizioni:
- gira il job pesante (mensile, `Pesante` o `Completa`);
- in `zap-targets.txt` c'è almeno una riga `spec;`;
- c'è almeno una delle variabili segrete `ZAP_BEARER_TOKEN` o `ZAP_HEADER_TOKEN`.

**Problema che risolve:** le API accettano due metodi di autenticazione:

- `Authorization: Bearer <jwt>`, per alcuni endpoint;
- `Token: <token semplice>`, per altri.

Le variabili standard di ZAP (`ZAP_AUTH_HEADER`...) ne gestiscono **uno solo**.

**Soluzione:** un *hook*, cioè un file Python che ZAP esegue all'avvio (opzione `--hook`). Nella funzione `zap_started` aggiunge due regole **Replacer** di ZAP, una per header, che inseriscono l'header in **ogni** richiesta.

| Variabile d'ambiente | Uso |
|---|---|
| `ZAP_BEARER_TOKEN` | JWT. Se manca `Bearer ` davanti viene aggiunto |
| `ZAP_HEADER_TOKEN` | token per l'header `Token` |
| `ZAP_AUTH_URL_REGEX` | facoltativa: regex degli URL a cui mandare gli header (ad esempio `https://api-test\.miosito\.it/.*`). Senza, gli header vanno a tutte le richieste della scansione |

Altri dettagli:
- Se una variabile è vuota, quella regola non viene aggiunta.
- I valori **non vengono mai stampati**.
- Se la versione di ZAP non supporta il filtro per URL, lo segnala e manda gli header a tutte le richieste.

---

## 10. Variabili segrete da creare in Azure DevOps

`Pipelines > <pipeline> > Edit > Variables > New variable`, con la spunta **"Keep this value secret"**:

| Variabile            | Cosa mettere                                               |
| -------------------- | ---------------------------------------------------------- |
| `SEMGREP_APP_TOKEN`  | token di Semgrep Cloud. Senza, si usa la versione gratuita |
| `ZAP_BEARER_TOKEN`   | JWT per le API (header `Authorization`), con o senza `Bearer ` davanti |
| `ZAP_HEADER_TOKEN`   | token semplice per le API (header `Token`)                 |
| `ZAP_AUTH_URL_REGEX` | dominio a cui limitare gli header di ZAP                   |

Le variabili segrete **non** arrivano agli script da sole: vanno mappate nel blocco `env:` dello step, come già fatto nel YAML. Nei log compaiono come `***`.

**Scadenza del JWT:** il JWT scade. Quando succede, ZAP riceve 401 sugli endpoint che usano il Bearer: si vede nel report, e il JWT va aggiornato a mano nella variabile `ZAP_BEARER_TOKEN`.

**Utente di test:** usa token di un utente creato apposta per ZAP, sull'ambiente di test. La scansione attiva fa richieste vere con i suoi permessi.

---

## 11. Dove leggere i risultati

| Dove | Cosa c'è |
|---|---|
| Scheda **Scans** della run (estensione *SARIF SAST Scans Tab*) | tutti i SARIF: Semgrep (`semgrep`, `semgrep-aspx`, `semgrep-custom`), Gitleaks, Checkov, Hadolint, Trivy fs, Trivy image |
| Artifact `security-reports-light` | tutti i report del job leggero |
| Artifact `security-reports-heavy` | tutti i report del job pesante, **compresi i report HTML/JSON di ZAP** |
| Log degli step | warning arancioni quando uno strumento viene saltato o fallisce |
