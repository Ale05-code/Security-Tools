// IL RIQUADRO CHE SI APRE DI FIANCO AL CODICE: mostra "Come si corregge" e la guida all'installazione.

import * as vscode from 'vscode';
import { Problema } from './controllo';
import { schedaDi } from './schede';

const GRAVITA = {
  ERROR: ['rosso', 'Da guardare subito'],
  WARNING: ['giallo', 'Da controllare'],
  INFO: ['blu', 'Da verificare a mano, spesso è innocuo']
} as const;

export class Dettagli {
  // Il riquadro e' uno solo: aprendo un'altra spiegazione si riusa, senza riempire VS Code di schede
  private riquadro: vscode.WebviewPanel | undefined;

  // "Come si corregge" di una segnalazione
  mostraProblema(problema: Problema): void {
    const scheda = schedaDi(problema.regola);
    const [colore, consiglio] = GRAVITA[problema.gravita];
    this.mostra('Come si corregge', `
      <h1>${pulisci(scheda?.titolo ?? problema.regola)}</h1>
      <p class="gravita ${colore}">${consiglio}</p>
      <p>${pulisci(problema.messaggio)}</p>
      ${scheda ? `
        <h2>Cosa può succedere</h2><p>${pulisci(scheda.rischio)}</p>
        <h2>Come si corregge</h2><p>${pulisci(scheda.rimedio)}</p>
        <h3>Da evitare</h3><pre class="rosso">${pulisci(scheda.sbagliato)}</pre>
        <h3>Corretto</h3><pre class="verde">${pulisci(scheda.corretto)}</pre>
        <p class="nota">È un esempio: nomi e valori vanno adattati al tuo codice. Dopo la modifica prova la pagina.</p>`
      : '<p class="nota">È una regola standard di Opengrep: la spiegazione è in inglese e non c\'è un esempio nostro.</p>'}
      ${this.approfondimenti(problema)}
      <p class="nota">Regola: ${pulisci(problema.regola)}</p>`);
  }

  // I link in fondo: la pagina ufficiale del tipo di problema (CWE) e quelle indicate dalla regola
  private approfondimenti(problema: Problema): string {
    const link = [
      ...problema.cwe.flatMap((voce) => {
        const numero = /CWE-(\d+)/i.exec(voce)?.[1];
        return numero ? [{ testo: voce, indirizzo: `https://cwe.mitre.org/data/definitions/${numero}.html` }] : [];
      }),
      ...problema.link.filter((voce) => voce.startsWith('https://')).map((voce) => ({ testo: voce, indirizzo: voce }))
    ];
    if (link.length === 0) {
      return '';
    }
    const voci = link.map(({ testo, indirizzo }) => `<li><a href="${pulisci(indirizzo)}">${pulisci(testo)}</a></li>`);
    return `<h2>Per approfondire (in inglese)</h2><ul>${voci.join('')}</ul>`;
  }

  // La guida per chi non ha ancora Opengrep, Gitleaks o Python, secondo il sistema del PC
  mostraInstallazione(): void {
    const windows = process.platform === 'win32';
    const passi = windows ? `
      <li>Installa <b>Python 3</b> da <a href="https://www.python.org/downloads/">python.org</a>.
        Nella prima schermata spunta <b>Add Python to PATH</b>.</li>
      <li>Scarica <a href="https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_windows_x86.zip">Opengrep per Windows</a>, scompattalo in una cartella (per esempio <code>C:\opengrep</code>) e aggiungi la cartella al PATH.</li>
      <li>Installa Gitleaks:<pre>winget install Gitleaks.Gitleaks</pre></li>`
    : process.platform === 'darwin' ? `
      <li>Installa <b>Python 3</b> da <a href="https://www.python.org/downloads/">python.org</a>.</li>
      <li>Scarica Opengrep dalla <a href="https://github.com/opengrep/opengrep/releases/tag/v2.2.0">pagina della versione 2.2.0</a>, chiamalo <code>opengrep</code> e mettilo in una cartella del PATH.</li>
      <li>Installa Gitleaks con <a href="https://brew.sh">Homebrew</a>:<pre>brew install gitleaks</pre></li>`
    : `
      <li><b>Python 3</b> di solito c'è già. Se manca, su Ubuntu e Debian:<pre>sudo apt install python3 curl</pre></li>
      <li>Installa Opengrep:<pre>mkdir -p ~/.local/bin\ncurl -sSL -o ~/.local/bin/opengrep https://github.com/opengrep/opengrep/releases/download/v2.2.0/opengrep_linux_x86\nchmod +x ~/.local/bin/opengrep</pre></li>
      <li>Installa Gitleaks. Non usare <code>apt</code>: la versione è troppo vecchia, serve almeno la 8.19.<pre>mkdir -p ~/.local/bin\ncurl -sSL https://github.com/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_${process.arch === 'arm64' ? 'arm64' : 'x64'}.tar.gz | tar -xz -C ~/.local/bin gitleaks</pre></li>`;
    this.mostra('Come si installa', `
      <h1>Cosa serve sul PC</h1>
      <p>L'estensione usa tre programmi gratuiti: <b>Opengrep</b>, che cerca le vulnerabilità, <b>Gitleaks</b>,
        che cerca password e chiavi, e <b>Python 3</b>, che serve alle pagine <code>.aspx</code>.</p>
      <ol>${passi}
        <li>Controlla che funzionino:<pre>${windows ? 'python' : 'python3'} --version\nopengrep --version\ngitleaks version</pre></li>
        <li><b>Chiudi e riapri VS Code</b>, tutte le finestre.</li>
      </ol>
      <h2>Non li trova ancora?</h2>
      <p>Scrivi il percorso completo nelle impostazioni <code>securityTools.percorsoOpengrep</code>,
        <code>securityTools.percorsoGitleaks</code> e <code>securityTools.percorsoPython</code>. Per scoprirlo, nel terminale:</p>
      <pre>${windows ? 'where.exe opengrep\nwhere.exe gitleaks\nwhere.exe python' : 'which opengrep\nwhich gitleaks\nwhich python3'}</pre>
      <p>Poi usa il comando <b>Security Tools: Verifica l'installazione</b>.</p>`);
  }

  // Apre il riquadro, o ne cambia il contenuto se e' gia' aperto. Il cursore resta nel codice
  private mostra(titolo: string, contenuto: string): void {
    if (!this.riquadro) {
      this.riquadro = vscode.window.createWebviewPanel('securityTools.dettagli', titolo,
        { viewColumn: vscode.ViewColumn.Beside, preserveFocus: true },
        { enableScripts: false, localResourceRoots: [] });   // solo testo: niente script ne' file del PC
      this.riquadro.onDidDispose(() => { this.riquadro = undefined; });
    } else {
      this.riquadro.reveal(undefined, true);
    }
    this.riquadro.title = titolo;
    this.riquadro.webview.html = pagina(contenuto);
  }

  dispose(): void {
    this.riquadro?.dispose();
  }
}

// I testi possono contenere < > &: senza questo passaggio un esempio di codice diventerebbe parte della pagina
function pulisci(testo: string): string {
  return testo.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
}

// La pagina completa. I colori sono quelli del tema di VS Code, quindi va bene sia chiaro sia scuro.
// La riga Content-Security-Policy vieta di caricare qualsiasi cosa da fuori
function pagina(contenuto: string): string {
  return `<!DOCTYPE html>
<html lang="it">
<head>
<meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
<style>
  body { max-width: 720px; padding: 8px 24px 32px; line-height: 1.55; font-size: 14px;
         overflow-wrap: anywhere; }
  h1 { font-size: 22px; margin: 16px 0 8px; }
  h2 { font-size: 16px; margin: 24px 0 4px; }
  h3 { font-size: 13px; margin: 16px 0 4px; }
  p { margin: 4px 0 8px; }
  li { margin: 6px 0; }
  pre { padding: 10px 12px; white-space: pre-wrap; overflow-wrap: anywhere; border-left: 3px solid var(--vscode-panel-border);
        background: var(--vscode-textCodeBlock-background);
        font-family: var(--vscode-editor-font-family); font-size: var(--vscode-editor-font-size); }
  pre.rosso { border-color: var(--vscode-editorError-foreground); }
  pre.verde { border-color: var(--vscode-testing-iconPassed, #3fa34d); }
  .gravita { font-weight: 600; }
  p.rosso { color: var(--vscode-editorError-foreground); }
  p.giallo { color: var(--vscode-editorWarning-foreground); }
  p.blu { color: var(--vscode-editorInfo-foreground); }
  .nota { color: var(--vscode-descriptionForeground); font-size: 13px; }
</style>
</head>
<body>${contenuto}</body>
</html>`;
}
