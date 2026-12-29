// VERIFICA CHE SUL PC CI SIANO OPENGREP, GITLEAKS E PYTHON, e se mancano spiega come installarli.

import * as os from 'node:os';
import * as vscode from 'vscode';
import { ESTENSIONI_WEBFORMS } from './controllo';
import { Dettagli } from './dettagli';
import { lancia } from './programma';

// I comandi da usare: quelli delle impostazioni oppure quelli normali
export function programmi(uri?: vscode.Uri): { opengrep: string; gitleaks: string; python: string } {
  const impostazioni = vscode.workspace.getConfiguration('securityTools', uri);
  return {
    opengrep: impostazioni.get<string>('percorsoOpengrep') || 'opengrep',
    gitleaks: impostazioni.get<string>('percorsoGitleaks') || 'gitleaks',
    python: impostazioni.get<string>('percorsoPython') || (process.platform === 'win32' ? 'python' : 'python3')
  };
}

// Nome con cui si ricordano i programmi gia' trovati
const CHIAVE_TROVATI = 'programmiTrovati';

export class Installazione {
  // L'avviso si mostra una volta sola: a ogni salvataggio darebbe fastidio
  private giaAvvisato = false;

  constructor(
    private readonly memoria: vscode.Memento,
    private readonly dettagli: Dettagli,
    private readonly registro: vscode.OutputChannel
  ) {}

  // 'richiesto' = true se l'ha chiesto l'utente: si ricontrolla tutto e si risponde sempre
  async verifica(richiesto: boolean): Promise<void> {
    const { opengrep, gitleaks, python } = programmi();
    const trovati = new Set(richiesto ? [] : this.memoria.get<string[]>(CHIAVE_TROVATI, []));

    // Python serve solo per le pagine WebForms: chi non ne ha non deve vedere avvisi inutili
    const servePython = richiesto || (await vscode.workspace.findFiles(
      `**/*.{${ESTENSIONI_WEBFORMS.join()}}`, undefined, 1)).length > 0;

    // Quelli gia' trovati un'altra volta si saltano: cosi' VS Code non rallenta a ogni avvio
    // 'gitleaks dir' esiste solo dalla versione 8.19: con una piu' vecchia questa prova va in errore
    const prove: [string, string[]][] = [[opengrep, ['--version']], [gitleaks, ['dir', '--help']]];
    if (servePython) {
      prove.push([python, ['-I', '-c', 'import sys; sys.exit(sys.version_info[0] != 3)']]);
    }
    const mancanti: string[] = [];
    await Promise.all(prove.filter(([programma]) => !trovati.has(programma)).map(async ([programma, argomenti]) => {
      try {
        await lancia(programma, argomenti, os.tmpdir(), new AbortController().signal);
        trovati.add(programma);
      } catch (errore) {
        mancanti.push(programma);
        this.registro.appendLine(`Verifica di ${programma}: ${errore instanceof Error ? errore.message : errore}`);
      }
    }));
    await this.memoria.update(CHIAVE_TROVATI, [...trovati]);

    if (mancanti.length > 0) {
      await this.avvisa(mancanti.map((programma) => `"${programma}"`).join(' e '), richiesto);
    } else if (richiesto) {
      vscode.window.showInformationMessage('Security Tools: Opengrep, Gitleaks e Python funzionano, è tutto pronto.');
    }
  }

  // L'avviso con i pulsanti. La usa anche il controllo, se un programma sparisce dopo la verifica
  async avvisa(mancanti: string, richiesto: boolean): Promise<void> {
    if (this.giaAvvisato && !richiesto) {
      return;
    }
    this.giaAvvisato = true;
    const guida = 'Come si installa';
    const riprova = 'Riprova';
    const impostazioni = 'Impostazioni';
    const scelta = await vscode.window.showWarningMessage(
      `Security Tools: non riesco a usare ${mancanti}. Senza, i controlli di sicurezza non funzionano.`,
      guida, riprova, impostazioni);
    if (scelta === guida) {
      this.dettagli.mostraInstallazione();
    } else if (scelta === riprova) {
      await this.verifica(true);
    } else if (scelta === impostazioni) {
      await vscode.commands.executeCommand('workbench.action.openSettings', 'securityTools.percorso');
    }
  }
}
