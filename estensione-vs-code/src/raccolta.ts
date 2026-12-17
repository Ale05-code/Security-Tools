// QUALI FILE CONTROLLARE quando se ne controllano tanti insieme: una cartella, o i file modificati in git.

import * as fs from 'node:fs/promises';
import * as path from 'node:path';
import * as vscode from 'vscode';

// Librerie compresse: si saltano come fa la pipeline (azure-pipelines.yml)
const COMPRESSI = /\.(min|bundle)\.js$/i;

// File che non sono testo: immagini, font, documenti, archivi, programmi. Non c'e' niente da leggere
const NON_TESTO = new RegExp('\\.(png|jpe?g|gif|bmp|ico|webp|tiff?|psd|mp[34]|wav|avi|mov|webm|woff2?|ttf|otf|eot|'
  + 'pdf|docx?|xlsx?|pptx?|zip|7z|rar|gz|tar|vsix|nupkg|jar|dll|exe|pdb|so|dylib|bin|class|pyc|mdf|ldf|bak|cache|suo)$', 'i');


// CARTELLE IGNORATE: true se il file sta in una di quelle indicate nelle impostazioni, a qualsiasi livello

export function inCartellaIgnorata(uri: vscode.Uri): boolean {
  // Percorso dentro il progetto aperto. Le barre in testa e in coda servono a confrontare nomi interi:
  // 'lib' deve trovare '/lib/' ma non '/libri/'
  const relativo = vscode.workspace.asRelativePath(uri, false).replace(/\\/g, '/');
  const percorso = `/${path.posix.dirname(relativo)}/`.toLowerCase();
  // '.git' sempre: contiene file di servizio, per esempio il messaggio del commit che si sta scrivendo
  return ['.git', ...cartelleIgnorate(uri)].some((cartella) => percorso.includes(`/${cartella}/`));
}

function cartelleIgnorate(uri: vscode.Uri): string[] {
  return vscode.workspace.getConfiguration('securityTools', uri).get<string[]>('cartelleIgnorate', [])
    .map((cartella) => cartella.trim().replace(/\\/g, '/').replace(/^\/+|\/+$/g, '').toLowerCase())
    .filter((cartella) => cartella !== '');
}

// Tiene solo i file che ha senso controllare
function daControllare(uri: vscode.Uri): boolean {
  return uri.scheme === 'file' && !NON_TESTO.test(uri.path) && !COMPRESSI.test(uri.path) && !inCartellaIgnorata(uri);
}

// UNA CARTELLA, con tutte le sue sottocartelle

export async function fileNellaCartella(cartella: vscode.Uri): Promise<vscode.Uri[]> {
  // Le cartelle ignorate si escludono gia' nella ricerca: node_modules puo' contenere decine di migliaia di file.
  // I nomi con simboli particolari si saltano qui, li toglie comunque daControllare()
  const semplici = cartelleIgnorate(cartella).filter((nome) => /^[\w./ -]+$/.test(nome));
  const escluse = `{${['.git', ...semplici].map((nome) => `**/${nome}/**`).join()}}`;
  const trovati = await vscode.workspace.findFiles(new vscode.RelativePattern(cartella, '**/*'), escluse);
  return trovati.filter(daControllare).sort((a, b) => a.path.localeCompare(b.path));
}

// I FILE MODIFICATI rispetto all'ultimo commit. Li chiediamo all'estensione Git gia' dentro VS Code

// Le sole parti dell'estensione Git che usiamo
interface Modifica { uri: vscode.Uri }
interface Repository {
  status(): Promise<void>;
  state: Partial<Record<'workingTreeChanges' | 'indexChanges' | 'mergeChanges' | 'untrackedChanges', Modifica[]>>;
}
interface EstensioneGit { getAPI(versione: 1): { repositories: Repository[] } }

// Restituisce undefined se il progetto non usa git
export async function fileModificati(): Promise<vscode.Uri[] | undefined> {
  const git = vscode.extensions.getExtension<EstensioneGit>('vscode.git');
  if (!git) {
    return undefined;
  }
  let repository: Repository[];
  try {
    repository = (git.isActive ? git.exports : await git.activate()).getAPI(1).repositories;
  } catch {
    return undefined;    // Git e' spento nelle impostazioni di VS Code
  }
  if (repository.length === 0) {
    return undefined;
  }

  // Uno stesso file puo' comparire piu' volte (in parte gia' aggiunto con 'git add'): la Map lo tiene una volta sola
  const trovati = new Map<string, vscode.Uri>();
  for (const uno of repository) {
    await uno.status();    // aggiorna l'elenco: potrebbe essere vecchio di qualche secondo
    const { workingTreeChanges = [], indexChanges = [], mergeChanges = [], untrackedChanges = [] } = uno.state;
    for (const { uri } of [...workingTreeChanges, ...indexChanges, ...mergeChanges, ...untrackedChanges]) {
      // I file cancellati compaiono tra le modifiche ma non si possono leggere
      if (daControllare(uri) && await fs.access(uri.fsPath).then(() => true, () => false)) {
        trovati.set(uri.toString(), uri);
      }
    }
  }
  return [...trovati.values()];
}

// LEGGERE UN FILE: se e' aperto si usa il testo dell'editor, anche non salvato. Altrimenti quello sul disco

export async function leggiTesto(uri: vscode.Uri): Promise<string> {
  const aperto = vscode.workspace.textDocuments.find((documento) => documento.uri.toString() === uri.toString());
  if (aperto) {
    return aperto.getText();
  }
  const contenuto = await fs.readFile(uri.fsPath);
  // Alcuni file creati su Windows sono in UTF-16 (iniziano con FF FE): letti come UTF-8 sarebbero illeggibili
  const utf16 = contenuto[0] === 0xff && contenuto[1] === 0xfe;
  return contenuto.toString(utf16 ? 'utf16le' : 'utf8').replace(/^﻿/, '');
}
