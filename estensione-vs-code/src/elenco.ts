// LA SCHEDA "SICUREZZA", accanto a Problemi: mostra solo le segnalazioni di questa estensione,
// raccolte per file e con i colori della gravita'.

import * as path from 'node:path';
import * as vscode from 'vscode';
import { Archivio, Segnalazione } from './archivio';
import { schedaDi } from './schede';

// Una voce dell'elenco: un file (con sotto le sue segnalazioni) oppure una segnalazione
export type Voce =
  | { tipo: 'file'; uri: vscode.Uri; segnalazioni: Segnalazione[] }
  | { tipo: 'segnalazione'; segnalazione: Segnalazione };

// Icona e colore per ogni gravita': gli stessi che usa il pannello Problemi
function icona(gravita: vscode.DiagnosticSeverity): vscode.ThemeIcon {
  switch (gravita) {
    case vscode.DiagnosticSeverity.Error:
      return new vscode.ThemeIcon('error', new vscode.ThemeColor('problemsErrorIcon.foreground'));
    case vscode.DiagnosticSeverity.Warning:
      return new vscode.ThemeIcon('warning', new vscode.ThemeColor('problemsWarningIcon.foreground'));
    default:
      return new vscode.ThemeIcon('info', new vscode.ThemeColor('problemsInfoIcon.foreground'));
  }
}

// VS Code chiede a questa classe cosa mostrare: prima l'elenco dei file, poi quello che c'e' sotto ognuno
export class Elenco implements vscode.TreeDataProvider<Voce> {

  // Quando l'archivio cambia, VS Code ridisegna l'elenco
  readonly onDidChangeTreeData: vscode.Event<void>;

  constructor(private readonly archivio: Archivio) {
    this.onDidChangeTreeData = archivio.quandoCambia;
  }

  // Cosa c'e' sotto una voce. Senza voce = primo livello, cioe' i file
  getChildren(voce?: Voce): Voce[] {
    if (!voce) {
      // Prima i file con la segnalazione piu' grave, poi in ordine alfabetico
      const peggiore = (segnalazioni: Segnalazione[]) =>
        Math.min(...segnalazioni.map(({ sottolineatura }) => sottolineatura.severity));
      return this.archivio.fileConSegnalazioni()
        .sort((a, b) => peggiore(a.segnalazioni) - peggiore(b.segnalazioni) || a.uri.path.localeCompare(b.uri.path))
        .map(({ uri, segnalazioni }) => ({ tipo: 'file', uri, segnalazioni }));
    }
    if (voce.tipo === 'segnalazione') {
      return [];
    }
    // Prima le piu' gravi (Error vale 0, Warning 1, Information 2), poi in ordine di riga
    return [...voce.segnalazioni]
      .sort((a, b) => a.sottolineatura.severity - b.sottolineatura.severity
        || a.sottolineatura.range.start.line - b.sottolineatura.range.start.line)
      .map((segnalazione) => ({ tipo: 'segnalazione', segnalazione }));
  }

  // Come si presenta una voce. 'contextValue' dice a package.json quali pulsanti mostrare accanto
  getTreeItem(voce: Voce): vscode.TreeItem {
    // Un file: nome, icona del suo tipo, numero di segnalazioni e cartella
    if (voce.tipo === 'file') {
      const riga = new vscode.TreeItem(path.basename(voce.uri.fsPath), vscode.TreeItemCollapsibleState.Expanded);
      const cartella = path.posix.dirname(vscode.workspace.asRelativePath(voce.uri));
      riga.id = voce.uri.toString();
      riga.resourceUri = voce.uri;
      riga.iconPath = vscode.ThemeIcon.File;
      riga.description = `${voce.segnalazioni.length}${cartella === '.' ? '' : `  ${cartella}`}`;
      riga.contextValue = 'file';
      return riga;
    }
    // Una segnalazione: icona colorata, riga e nome del problema. Con un clic l'editor salta in quel punto
    const { problema, sottolineatura, uri } = voce.segnalazione;
    const messaggio = problema.messaggio.replace(/\s+/g, ' ');
    const titolo = schedaDi(problema.regola)?.titolo;
    const riga = new vscode.TreeItem(`Riga ${sottolineatura.range.start.line + 1}: ${titolo ?? messaggio}`);
    riga.iconPath = icona(sottolineatura.severity);
    riga.description = titolo ? messaggio : problema.regola;
    riga.tooltip = `${problema.messaggio}\n\nRegola: ${problema.regola}`;
    riga.contextValue = 'segnalazione';
    riga.command = {
      command: 'vscode.open',
      title: 'Vai alla riga',
      arguments: [uri, { selection: sottolineatura.range }]
    };
    return riga;
  }
}
