// I PULSANTI nel pannello di sinistra, quello che si apre cliccando sullo scudo.
//
// Sono gli stessi comandi di Ctrl+Shift+P: qui si vedono tutti insieme, senza doverne ricordare il nome.

import * as vscode from 'vscode';

// Un pulsante: testo, icona di VS Code, comando da lanciare e spiegazione che compare passandoci sopra
type Azione = [testo: string, icona: string, comando: string, spiegazione: string];

const AZIONI: Azione[] = [
  ['Controlla il file aperto', 'play', 'controllaFile', 'Controlla adesso il file che stai guardando'],
  ['Controlla i file modificati', 'git-compare', 'controllaModificati', 'Controlla i file cambiati dall\'ultimo commit'],
  ['Controlla tutta la cartella', 'folder-opened', 'controllaCartella', 'Controlla tutto il progetto aperto: può richiedere alcuni minuti'],
  ['Salva il report (JSON)', 'save', 'salvaReport', 'Salva in un file tutto quello che e\' stato trovato, anche le segnalazioni nascoste'],
  ['Scegli quali mostrare', 'filter', 'filtra', 'Tutte, rosse e gialle, oppure solo rosse'],
  ['Cancella le segnalazioni', 'clear-all', 'cancellaSegnalazioni', 'Svuota l\'elenco e ferma i controlli in corso'],
  ['Ripristina quelle ignorate', 'eye', 'ripristinaIgnorate', 'Fa tornare le segnalazioni nascoste con "ignora"'],
  ['Verifica l\'installazione', 'tools', 'verificaInstallazione', 'Controlla che Opengrep, Gitleaks e Python funzionino'],
  ['Mostra il registro', 'output', 'mostraRegistro', 'Dettagli dei controlli ed errori']
];

export class Azioni implements vscode.TreeDataProvider<Azione> {

  // L'elenco e' fisso e a un solo livello: nessun pulsante ne contiene altri
  getChildren(azione?: Azione): Azione[] {
    return azione ? [] : AZIONI;
  }

  // Come si presenta un pulsante. Con un clic parte il comando
  getTreeItem([testo, icona, comando, spiegazione]: Azione): vscode.TreeItem {
    const riga = new vscode.TreeItem(testo);
    riga.iconPath = new vscode.ThemeIcon(icona);
    riga.tooltip = spiegazione;
    riga.command = { command: `securityTools.${comando}`, title: testo };
    return riga;
  }
}
