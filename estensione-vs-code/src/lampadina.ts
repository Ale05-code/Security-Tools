// LA LAMPADINA accanto a una riga sottolineata: "Come si corregge" e "Ignora".

import * as vscode from 'vscode';
import { Archivio } from './archivio';

export class Lampadina implements vscode.CodeActionProvider {
  constructor(private readonly archivio: Archivio) {}

  // VS Code la chiama quando il cursore e' su una riga e passa le sottolineature che ci sono in quel punto
  provideCodeActions(
    documento: vscode.TextDocument,
    _zona: vscode.Range,
    contesto: vscode.CodeActionContext
  ): vscode.CodeAction[] {
    return contesto.diagnostics
      .filter((sottolineatura) => sottolineatura.source === 'Security Tools')
      .flatMap((sottolineatura) => {
        const segnalazione = this.archivio.trova(documento.uri, sottolineatura);
        if (!segnalazione) {
          return [];
        }
        // Se sulla riga ci sono piu' segnalazioni, il nome della regola dice di quale si parla
        const crea = (testo: string, comando: string) => {
          const azione = new vscode.CodeAction(`${testo} (${segnalazione.problema.regola})`, vscode.CodeActionKind.QuickFix);
          azione.command = { command: comando, title: testo, arguments: [segnalazione] };
          azione.diagnostics = [sottolineatura];
          return azione;
        };
        const azioni = [crea('Sicurezza: come si corregge', 'securityTools.comeSiCorregge')];
        // "Ignora" solo se il testo e' quello controllato: altrimenti si rischia di ignorare la riga sbagliata
        if (this.archivio.aggiornato(documento.uri, documento.getText())) {
          azioni.push(crea('Sicurezza: ignora questa segnalazione', 'securityTools.ignora'));
        }
        return azioni;
      });
  }
}
