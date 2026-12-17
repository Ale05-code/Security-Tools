# Il template: come funziona e come usarlo in un progetto

## Cos'è un template

Un template è una pipeline scritta **una volta sola** nel repo centrale, che gli altri progetti **richiamano** invece di copiare.
È come una funzione: il codice sta in `Security-Tools`, e ogni progetto la chiama passandole i suoi parametri.

```
MioProgetto/azure-pipelines.yml  (poche righe)
        │  "usa la pipeline di Security-Tools, con questi parametri"
        V
Security-Tools/azure-pipelines.yml  (tutti i job e gli step)
        │  scarica il progetto + Security-Tools
        V
scansiona il progetto usando script e regole di Security-Tools
```

`MioProgetto` qui è solo un esempio: vale per qualsiasi progetto.

## Cosa sta dove

| Cosa | Dove | Perché |
|---|---|---|
| Job e step delle scansioni | `Security-Tools` | uguali per tutti |
| `aspx_to_cs.py`, regole Semgrep, hook di ZAP | `Security-Tools` | uguali per tutti |
| Quando parte (PR, ogni mese) | progetto | in un template non si può scrivere |
| Cartelle da escludere e altri parametri | progetto | dipendono dal progetto |
| `security/zap/zap-targets.txt` | progetto | i siti e le API sono diversi per ognuno |
| `.gitleaks.toml` (facoltativo) | progetto | eccezioni di quel progetto |
| Token | variabili segrete della pipeline del progetto | mai nei repo |

## Come è fatto il template

`azure-pipelines.yml` di questo repo **non si lancia da solo**: senza un progetto che lo richiama non sa cosa controllare.

**1. Non contiene `trigger`, `pr` e `schedules`.** Quando partire lo decide ogni progetto nel suo file.

**2. Scarica due repo**, in due cartelle separate sull'agent:

```yaml
- checkout: self      # il progetto da controllare
  path: s
- checkout: tools     # Security-Tools, con script e regole
  path: tools
```

```
<cartella della pipeline sull'agent>/
├── s/        il progetto: gli script partono da qui
└── tools/    Security-Tools: script, regole, hook
```

**3. Legge script e regole dalla seconda cartella**, tramite la variabile `TOOLS_DIR`:

```powershell
# prima: cercava lo script dentro il progetto
$script = "security/aspx_to_cs.py"
# adesso: lo prende da Security-Tools
$script = "$(TOOLS_DIR)/security/aspx_to_cs.py"
```

**4. I job stanno dentro uno `stage`.** È solo un contenitore: serve per dichiarare nel template le variabili comuni a tutti i job. Nella run compare come *Scansioni di sicurezza*.

## Collegare un progetto

### 1. Il file nel progetto

Crea nella radice del progetto un file `azure-pipelines.yml` con questo contenuto:

```yaml
# QUANDO PARTE: 'none' = non parte a ogni push. Le PR si attivano da DevOps (punto 3)
trigger: none
pr: none

# OGNI MESE: per attivarlo togliere il '# ' e controllare il nome del ramo
# schedules:
#   - cron: '0 2 1 * *'      # primo giorno del mese alle 02:00 UTC
#     displayName: 'Controllo mensile scansioni pesanti'
#     branches:
#       include:
#         - 'main'
#     always: true           # parte anche senza nuovi commit: le vulnerabilità delle librerie escono comunque

# Le scelte che compaiono quando lanci una run manuale
parameters:
  - name: tipoScansione
    displayName: 'Tipo di scansione (solo per i run manuali)'
    type: string
    default: 'Leggera'
    values:
      - 'Leggera'            # Semgrep, Gitleaks, Checkov, Hadolint
      - 'Pesante'            # Trivy e ZAP
      - 'Completa'           # tutto
  - name: ramoConfronto
    displayName: 'Run Leggera: ramo con cui confrontare, per controllare SOLO i file cambiati. Vuoto = tutto il repo'
    type: string
    default: ' '             # uno spazio = vuoto: DevOps non accetta parametri del tutto vuoti

# Dove si trova il repo centrale
resources:
  repositories:
    - repository: tools                       # NON cambiare questo nome
      type: git                               # repo su Azure Repos
      name: Security-Tools/Security-Tools     # <progetto DevOps>/<repo>
      ref: refs/heads/main

# Richiama la pipeline centrale
extends:
  template: azure-pipelines.yml@tools
  parameters:
    tipoScansione: ${{ parameters.tipoScansione }}
    ramoConfronto: ${{ parameters.ramoConfronto }}
    excludeDirs: 'node_modules;lib;bin;obj;dist;packages;roslyn'   # specifico del progetto
    # Facoltativi: senza, vale il default del template
    # bloccaPrSuSegreti: true          # la PR fallisce se Gitleaks trova un segreto
    # runDockerImageScan: false        # il progetto non usa Docker
    # analizzaWebForms: false          # il progetto non ha pagine .aspx
    # poolAgent: 'nome-del-pool'       # il tuo pool di agent
```

- **`excludeDirs`** va adattato: sono le cartelle che non vuoi scansionare.
- I parametri che non passi usano il **default del template**. L'elenco è in [funzionamento.md](funzionamento.md), sezione 4.
- **Se il repo centrale sta su GitHub** invece che su Azure Repos, cambiano tre righe: `type: github`, `name: <utente>/<repo>` e, in più, `endpoint: <nome della service connection verso GitHub>`.
- Nei run manuali DevOps mostra **solo i parametri scritti nel file del progetto**, non quelli del template.

### 2. I target di ZAP (solo se usi ZAP)

Crea nel progetto `security/zap/zap-targets.txt`, partendo da [quello di questo repo](security/zap/zap-targets.txt). Se manca, ZAP viene saltato con un avviso e il resto funziona.

### 3. Su Azure DevOps

- **Pipeline:** si crea nel progetto, a partire dal suo `azure-pipelines.yml`.
- **Permesso di lettura**, se il progetto è diverso da `Security-Tools`: nel progetto `Security-Tools`, *Project settings > Repositories > Security-Tools > Security*, dai **Read** a `<nome progetto> Build Service (<organizzazione>)`. Questo utente compare solo dopo che nel progetto è girata almeno una pipeline. Se l'accesso continua a non funzionare, prova con `Project Collection Build Service (<organizzazione>)`.
- **Prima run:** DevOps può chiedere di autorizzare l'accesso al repo e al pool. Si clicca *Permit*.
- **Pool:** il progetto deve poter usare `PC-Ale`, oppure passare un altro pool con il parametro `poolAgent`.
- **Variabili segrete:** vanno create nella pipeline di ogni progetto (elenco nel [README](README.md)).
- **Avvio sulle PR:** Build validation sul ramo di destinazione. Con questo *Path filter* parte solo se la PR modifica file di codice o configurazione:

  ```
  *.as;*.asax;*.ashx;*.asmx;*.aspx;*.bak;*.bat;*.bowerrc;*.c;*.cache;*.coffee;*.config;*.cpp;*.cs;*.cshtml;*.csproj;*.css;*.defaults;*Dockerfile*;*dockerfile*;*.editorconfig;*.env;*.eslintignore;*.eslintrc;*.example;*.gitignore;*.go;*.graph;*.h;*.hpp;*.htaccess;*.html;*.ini;*.java;*.js;*.jsx;*.jscsrc;*.jshintrc;*.json;*.key;*.kt;*.lang;*.less;*.manifest;*.mine;*.npmignore;*.old;*.p7s;*.pem;*.pfx;*.php;*.pp;*.pri;*.properties;*.props;*.ps1;*.py;*.razor;*.rb;*.rs;*.sass;*.scala;*.scss;*.settings;*.sh;*.sln;*.sql;*.svc;*.swift;*.tab;*.targets;*.tdnet;*.template;*.tf;*.tfvars;*.tmp;*.toml;*.ts;*.tsx;*.txt;*.user;*.vb;*.xml;*.xsd;*.yaml;*.yml
  ```

### 4. Avviarla

**La prima volta si crea la pipeline**, nel progetto da controllare (non in `Security-Tools`):

1. *Pipelines > New pipeline > Azure Repos Git* e scegli il repo del progetto.
2. Scegli *Existing Azure Pipelines YAML file* e indica `/azure-pipelines.yml`.
3. Premi *Save* (nel menu accanto a *Run*) e aggiungi le variabili segrete, se servono.

**Poi si lancia a mano:**

1. *Pipelines*, apri la pipeline e premi *Run pipeline*.
2. Scegli il ramo e il **tipo di scansione**: `Leggera`, `Pesante` o `Completa`. Per iniziare conviene `Leggera`.
3. Premi *Run*. Se compare *Permit*, autorizza l'accesso: succede solo la prima volta.
4. Alla fine i risultati sono nella scheda *Scans* della run e negli artifact.

**Da sola** parte sulle PR, se hai configurato la Build validation (punto 3), e ogni mese, se hai attivato `schedules` nel file del progetto.

## Modificare il template senza rompere gli altri

Se correggi una regola su `main`, vale **subito per tutti**, dalla run successiva. Però anche un errore su `main` arriva subito a tutti. Quindi:

1. si fa la modifica in `Security-Tools` su un ramo, per esempio `feature/prova`;
2. in **un solo** progetto, su un ramo di prova, si cambia `ref: refs/heads/feature/prova`;
3. si lancia una run manuale e si controllano i risultati;
4. se va bene, si unisce in `main` e nel progetto si rimette `ref: refs/heads/main`.

## Se qualcosa non va

| Problema | Causa probabile |
|---|---|
| La run non parte o dice che non trova il repo `Security-Tools` | manca il permesso di lettura, oppure `name` o `ref` sono sbagliati |
| Errore sul repository `tools` | il nome in `repository:` non è `tools` |
| La run resta in attesa dell'agent | `PC-Ale` è spento, occupato o non autorizzato per quel progetto |
| Avviso "non trovato in Security-Tools" | il file manca nel ramo indicato in `ref` |
| ZAP saltato | nel progetto manca `security/zap/zap-targets.txt`, o ha solo righe commentate |
