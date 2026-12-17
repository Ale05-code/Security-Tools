// LA SCRITTA NELLA BARRA IN BASSO: parla sempre del file che si sta guardando.

import * as path from 'node:path';
import * as vscode from 'vscode';
import { Archivio, testoNascoste } from './archivio';
import { tipoSupportato } from './controllo';

// A che punto e' il controllo di un file
export type Stato =
  | { fase: 'in corso' }
  | { fase: 'finito'; nota: string }      // nota = per esempio "poche regole"
  | { fase: 'superato' }                  // il file e' cambiato durante il controllo
  | { fase: 'errore'; motivo: string };

export class Barra {
  private readonly stati = new Map<string, Stato>();
  private readonly scritta = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left);

  constructor(private readonly archivio: Archivio) {}

  // Segna a che punto e' un file. Senza stato = torna "non controllato"
  segna(uri: vscode.Uri, stato?: Stato): void {
    if (stato) {
      this.stati.set(uri.toString(), stato);
    } else {
      this.stati.delete(uri.toString());
    }
    this.disegna();
  }

  svuota(): void {
    this.stati.clear();
    this.disegna();
  }

  // Scrive lo stato del file aperto. Va chiamata quando cambia il file o una segnalazione
  disegna(): void {
    const documento = vscode.window.activeTextEditor?.document;
    // Il pannello Output conta come editor: cliccandoci dentro la scritta deve restare com'e'
    if (documento && documento.uri.scheme === 'output') {
      return;
    }
    if (!documento || documento.uri.scheme !== 'file' || !tipoSupportato(documento.uri.fsPath)) {
      this.scritta.hide();
      return;
    }

    const nome = path.basename(documento.uri.fsPath);
    let stato = this.stati.get(documento.uri.toString());
    // Segnalazioni dimenticate (file rinominato, cancellato o cambiato): non si puo' piu' dire "0"
    if (stato?.fase === 'finito' && !this.archivio.controllato(documento.uri)) {
      stato = undefined;
    }
    switch (stato?.fase) {
      case undefined:
        this.scrivi('$(shield) Sicurezza: non controllato', `${nome}: clic per controllarlo adesso`, 'securityTools.controllaFile');
        break;
      case 'in corso':
        this.scrivi('$(sync~spin) Controllo sicurezza...', nome, 'securityTools.elenco.focus');
        break;
      case 'superato':
        this.scrivi('$(shield) Sicurezza: salva per ricontrollare',
          `${nome} è cambiato durante il controllo`, 'securityTools.elenco.focus');
        break;
      case 'errore':
        this.scrivi('$(warning) Sicurezza: controllo non riuscito',
          `${stato.motivo.slice(0, 300)}\n\nClic per aprire il registro`, 'securityTools.mostraRegistro');
        break;
      case 'finito': {
        // Le note dicono se il controllo e' stato parziale: uno "0" da solo sembrerebbe "file sicuro"
        const quante = this.archivio.visibili(documento.uri).length;
        const note = [stato.nota, testoNascoste(this.archivio.quanteNascoste(documento.uri))].filter((nota) => nota !== '');
        const coda = note.length > 0 ? ` (${note.join(', ')})` : '';
        this.scrivi(`$(shield) Sicurezza: ${quante}${coda}`,
          `${nome}: ${quante} segnalazioni${coda}\n\nClic per aprire l'elenco`, 'securityTools.elenco.focus');
      }
    }
  }

  private scrivi(testo: string, spiegazione: string, comando: string): void {
    this.scritta.text = testo;
    this.scritta.tooltip = spiegazione;
    this.scritta.command = comando;
    this.scritta.show();
  }

  dispose(): void {
    this.scritta.dispose();
  }
}
