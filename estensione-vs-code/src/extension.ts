// PUNTO DI PARTENZA DELL'ESTENSIONE: collega VS Code (comandi, salvataggio, pulsanti) alle altre parti.
//
//   salvi un file -> controllaDocumento() -> controllo.ts lancia Opengrep -> archivio.ts ricorda i risultati
//                                                                        -> editor, scheda e barra si aggiornano
//
//   controllo.ts      il controllo con Opengrep          lampadina.ts      "Come si corregge" e "Ignora"
//   archivio.ts       cosa e' stato trovato             dettagli.ts       il riquadro con le spiegazioni
//   elenco.ts         la scheda Sicurezza               schede.ts         i testi delle spiegazioni
//   barra.ts          la scritta in basso               installazione.ts  verifica dei programmi
//   raccolta.ts       quali file controllare            programma.ts      lancio dei programmi esterni
//   azioni.ts         i pulsanti nel pannello di sinistra

import * as os from 'node:os';
import * as path from 'node:path';
import * as vscode from 'vscode';
import { Archivio, esiste, Segnalazione, testoNascoste } from './archivio';
import { Azioni } from './azioni';
import { Barra } from './barra';
import { controlla, FileDaControllare, Gravita, gruppoDi, Problema, SOLO_SEGRETI, troppoGrande } from './controllo';
import { Dettagli } from './dettagli';
import { Elenco, Voce } from './elenco';
import { Installazione, programmi } from './installazione';
import { Lampadina } from './lampadina';
import { ProgrammaNonTrovato } from './programma';
import { fileModificati, fileNellaCartella, inCartellaIgnorata, leggiTesto } from './raccolta';

// Quanti file passare a Opengrep in una volta quando sono tanti. Pochi = avanzamento piu' preciso ma piu' lento
const FILE_PER_VOLTA = 25;

// Dove si cercano solo i segreti si puo' andare a blocchi piu' grandi: Gitleaks e' velocissimo
const FILE_PER_VOLTA_SEGRETI = 300;

// Oltre questo numero di file si chiede conferma prima di partire
const TANTI_FILE = 200;

// Quanto aspettare prima di controllare un file appena aperto: chi sfoglia i file non ne fa partire dieci
const ATTESA_APERTURA = 1000;

// Quanto aspettare prima di togliere i file eliminati: alcuni programmi, per salvare, cancellano il file e lo ricreano
const ATTESA_ELIMINATI = 300;

// Il pulsante degli avvisi in basso a destra. VS Code non rende cliccabile l'avviso intero
const MOSTRA_ELENCO = 'Mostra elenco';


// ACCENSIONE: VS Code chiama questa funzione una volta sola

export function activate(context: vscode.ExtensionContext) {

  // Le parti dell'estensione
  const sottolineature = vscode.languages.createDiagnosticCollection('security-tools');
  const registro = vscode.window.createOutputChannel('Security Tools');
  const archivio = new Archivio(sottolineature, context.workspaceState);
  const barra = new Barra(archivio);
  const dettagli = new Dettagli();
  const installazione = new Installazione(context.globalState, dettagli, registro);

  // Lo stesso elenco in due posti: la scheda in basso e il pannello di sinistra, dove sopra ci sono i pulsanti
  const contenuto = new Elenco(archivio);
  const schede = ['securityTools.elenco', 'securityTools.elencoLaterale']
    .map((id) => vscode.window.createTreeView(id, { treeDataProvider: contenuto }));
  const azioni = vscode.window.registerTreeDataProvider('securityTools.azioni', new Azioni());

  // Da rifare ogni volta che le segnalazioni cambiano: il numero sulla scheda e sull'icona, la riga accanto al titolo e la barra
  const aggiornaVista = () => {
    const totale = archivio.fileConSegnalazioni().reduce((somma, { segnalazioni }) => somma + segnalazioni.length, 0);
    for (const scheda of schede) {
      scheda.badge = totale > 0 ? { value: totale, tooltip: `${totale} segnalazioni di sicurezza` } : undefined;
      scheda.description = testoNascoste(archivio.quanteNascoste());
    }
    barra.disegna();
  };

  // Impostazione di un file
  const opzione = <T>(uri: vscode.Uri, nome: string, predefinito: T): T =>
    vscode.workspace.getConfiguration('securityTools', uri).get<T>(nome, predefinito);


  // AVVISI IN BASSO A DESTRA

  // Le regole trovate in ogni file all'ultimo avviso: serve a non ripetere lo stesso avviso a ogni salvataggio.
  // Si confrontano le regole e non le righe: aggiungere una riga in alto sposta tutto, ma non e' una novita'
  const giaAvvisate = new Map<string, string>();
  const regoleDi = (uri: vscode.Uri) =>
    archivio.visibili(uri).map(({ problema }) => problema.regola).sort().join();

  // Mostra l'avviso col colore della segnalazione piu' grave e, se si preme il pulsante, apre l'elenco
  const avvisaTrovate = async (testo: string, segnalazioni: Segnalazione[]) => {
    const gravita = segnalazioni.map(({ problema }) => problema.gravita);
    const scelta = gravita.includes('ERROR')
      ? await vscode.window.showErrorMessage(testo, MOSTRA_ELENCO)
      : gravita.includes('WARNING')
        ? await vscode.window.showWarningMessage(testo, MOSTRA_ELENCO)
        : await vscode.window.showInformationMessage(testo, MOSTRA_ELENCO);
    if (scelta === MOSTRA_ELENCO) {
      await vscode.commands.executeCommand('securityTools.elenco.focus');
    }
  };

  // "1 possibile vulnerabilità" oppure "4 possibili vulnerabilità"
  const contate = (quante: number) => `${quante} ${quante === 1 ? 'possibile' : 'possibili'} vulnerabilità`;

  // L'avviso dopo il controllo di un file
  const avvisaFile = async (uri: vscode.Uri, nota: string, richiesto: boolean) => {
    const trovate = archivio.visibili(uri);
    const regole = regoleDi(uri);
    const novita = trovate.length > 0 && giaAvvisate.get(uri.toString()) !== regole;
    giaAvvisate.set(uri.toString(), regole);

    // Al salvataggio si avvisa solo se c'e' una novita'. Se l'ha chiesto l'utente si risponde sempre
    if (!richiesto && !(novita && opzione(uri, 'avvisoAFineControllo', true))) {
      return;
    }
    // Se qualcosa e' nascosto va detto: "nessuna vulnerabilità" da solo sarebbe falso
    const note = [nota, testoNascoste(archivio.quanteNascoste(uri))].filter((voce) => voce !== '').join(', ');
    const coda = note ? ` (${note})` : '';
    const nomeFile = path.basename(uri.fsPath);
    if (trovate.length === 0) {
      vscode.window.showInformationMessage(`${nomeFile}: nessuna vulnerabilità trovata${coda}.`);
    } else {
      await avvisaTrovate(`${nomeFile}: ho trovato ${contate(trovate.length)}${coda}.`, trovate);
    }
  };

  // Un controllo e' andato in errore: si scrive nel registro e, se serve, si avvisa
  const segnalaErrore = (cosa: string, errore: unknown, richiesto: boolean): string => {
    const motivo = errore instanceof Error ? errore.message : String(errore);
    registro.appendLine(`${cosa}: ERRORE - ${motivo}`);
    if (errore instanceof ProgrammaNonTrovato) {
      void installazione.avvisa(`"${errore.programma}"`, richiesto);
    } else if (richiesto) {
      void vscode.window.showErrorMessage(`Security Tools: controllo di ${cosa} non riuscito.`, 'Mostra il registro')
        .then((scelta) => { if (scelta) { registro.show(); } });
    }
    return motivo;
  };


  // CONTROLLO DI UN FILE. 'richiesto' = true se l'ha chiesto l'utente con il comando

  // I controlli in corso, uno per file: se il file viene salvato di nuovo, quello vecchio si ferma
  const inCorso = new Map<string, AbortController>();
  const ferma = (uri: vscode.Uri) => {
    inCorso.get(uri.toString())?.abort();
    inCorso.delete(uri.toString());
  };

  const controllaDocumento = async (documento: vscode.TextDocument, richiesto: boolean) => {
    const { uri } = documento;
    const chiave = uri.toString();
    const nomeFile = path.basename(uri.fsPath);

    // PASSO 1 - Un solo controllo alla volta per ogni file
    ferma(uri);
    const interruttore = new AbortController();
    inCorso.set(chiave, interruttore);
    barra.segna(uri, { fase: 'in corso' });

    // PASSO 2 - Si ricorda la versione del testo: se intanto l'utente scrive ancora, le righe non
    // corrispondono piu' e il risultato si butta. Arrivera' quello giusto al prossimo salvataggio
    const versione = documento.version;
    const testo = documento.getText();
    const inizio = Date.now();
    let superato = false;

    try {
      // PASSO 3 - Il controllo vero. La funzione passata come terzo argomento viene chiamata a ogni
      // gruppo di regole finito: i primi risultati si vedono senza aspettare tutti gli altri
      const nota = await controlla({
        file: [{ nome: nomeFile, testo }],
        risorse: context.asAbsolutePath('risorse'),
        regoleStandard: opzione(uri, 'usaRegoleStandard', true),
        ...programmi(uri)
      }, interruttore.signal, ([problemi]) => {
        if (interruttore.signal.aborted) {
          return;
        }
        if (documento.version !== versione) {
          superato = true;
          return;
        }
        archivio.registra(uri, testo, problemi, false);
      }, (riga) => registro.appendLine(riga));

      // PASSO 4 - Fine: si scrive l'esito nella barra e nel registro
      if (interruttore.signal.aborted) {
        return;
      }
      if (!await esiste(uri)) {
        // File eliminato durante il controllo: i risultati non servono piu'
        archivio.togli(uri);
        giaAvvisate.delete(chiave);
        if (inCorso.get(chiave) === interruttore) {
          barra.segna(uri);
        }
      } else if (interruttore.signal.aborted) {
        return;
      } else if (superato) {
        barra.segna(uri, { fase: 'superato' });
        registro.appendLine(`${nomeFile}: modificato durante il controllo, risultato scartato`);
      } else {
        barra.segna(uri, { fase: 'finito', nota });
        const secondi = ((Date.now() - inizio) / 1000).toFixed(1);
        const quante = archivio.visibili(uri).length;
        registro.appendLine(`${nomeFile}: ${quante} segnalazioni in ${secondi} secondi${nota ? ` (${nota})` : ''}`);
        // Senza 'await': l'avviso resta aperto finche' l'utente non risponde, il controllo invece e' finito
        void avvisaFile(uri, nota, richiesto);
      }
    } catch (errore) {
      // Fermato da noi (file chiuso o salvato di nuovo): non e' un errore da mostrare
      if (interruttore.signal.aborted) {
        return;
      }
      // PASSO 5 - Errore vero. Si tolgono le vecchie segnalazioni: lasciarle farebbe credere
      // che il file sia stato controllato
      archivio.togli(uri);
      giaAvvisate.delete(chiave);
      barra.segna(uri, { fase: 'errore', motivo: segnalaErrore(nomeFile, errore, richiesto) });
    } finally {
      // Si toglie dall'elenco solo se e' ancora il nostro: potrebbe essere gia' partito un controllo nuovo
      if (inCorso.get(chiave) === interruttore) {
        inCorso.delete(chiave);
      }
    }
  };

  // CONTROLLO DI TANTI FILE INSIEME (una cartella o i file modificati)

  // Uno solo alla volta: due insieme rallenterebbero troppo il PC
  let controlloGrande: AbortController | undefined;

  const controllaTanti = async (uris: vscode.Uri[], titolo: string) => {
    if (controlloGrande) {
      vscode.window.showWarningMessage('Security Tools: c\'è già un controllo di più file in corso.');
      return;
    }
    const interruttore = new AbortController();
    controlloGrande = interruttore;
    try {
      // PASSO 1 - Se sono tanti si chiede conferma
      if (uris.length > TANTI_FILE) {
        const continua = 'Controlla';
        const scelta = await vscode.window.showWarningMessage(
          `Ci sono ${uris.length} file da controllare: possono servire diversi minuti.`, { modal: true }, continua);
        if (scelta !== continua) {
          return;
        }
      }

      // PASSO 2 - L'avanzamento in basso a destra, col pulsante per fermare
      const esito = await vscode.window.withProgress({
        location: vscode.ProgressLocation.Notification,
        title: `Controllo sicurezza: ${titolo}`,
        cancellable: true
      }, (avanzamento, fermato) => {
        fermato.onCancellationRequested(() => interruttore.abort());
        return controllaABlocchi(uris, interruttore.signal, (fatti, nuovi) => avanzamento.report({
          message: `${fatti} di ${uris.length} file`,
          increment: nuovi / uris.length * 100
        }));
      });

      // PASSO 3 - Il riassunto. Dice sempre quanti file NON sono stati controllati
      const trovate = esito.controllati.flatMap((uri) => archivio.visibili(uri));
      const nascoste = esito.controllati.reduce((somma, uri) => somma + archivio.quanteNascoste(uri), 0);
      const saltati = uris.length - esito.controllati.length;
      const note = [
        esito.note.map((nota) => `${nota} per alcuni file`).join(', '),
        saltati > 0 ? `${saltati} file non controllati` : '',
        testoNascoste(nascoste)
      ].filter((voce) => voce !== '').join(', ');
      const inizio = interruttore.signal.aborted ? 'Controllo fermato' : 'Controllo finito';
      const coda = note ? ` (${note})` : '';
      const testo = `${inizio}, ${esito.controllati.length} file: `;
      registro.appendLine(`${titolo}: ${esito.controllati.length} file, ${trovate.length} segnalazioni${coda}`);
      // Senza 'await', come sopra: finche' l'avviso e' aperto si deve poter lanciare un altro controllo
      if (trovate.length > 0) {
        void avvisaTrovate(`${testo}ho trovato ${contate(trovate.length)}${coda}.`, trovate);
      } else if (esito.controllati.length > 0) {
        vscode.window.showInformationMessage(`${testo}nessuna vulnerabilità trovata${coda}.`);
      }
    } catch (errore) {
      segnalaErrore(titolo, errore, true);
    } finally {
      controlloGrande = undefined;
    }
  };

  // Divide i file in blocchi e li controlla uno dopo l'altro. Restituisce quelli controllati davvero
  const controllaABlocchi = async (
    uris: vscode.Uri[],
    segnale: AbortSignal,
    avanza: (fatti: number, nuovi: number) => void
  ) => {
    // PASSO 1 - Si raggruppano i file con le stesse regole, poi ogni gruppo si taglia in blocchi
    const gruppi = new Map<string, vscode.Uri[]>();
    for (const uri of uris) {
      const gruppo = gruppoDi(uri.fsPath);
      gruppi.set(gruppo, [...(gruppi.get(gruppo) ?? []), uri]);
    }
    const blocchi = [...gruppi].flatMap(([nome, gruppo]) => {
      const quanti = nome === SOLO_SEGRETI ? FILE_PER_VOLTA_SEGRETI : FILE_PER_VOLTA;
      return Array.from({ length: Math.ceil(gruppo.length / quanti) },
        (_, numero) => gruppo.slice(numero * quanti, (numero + 1) * quanti));
    });

    const controllati: vscode.Uri[] = [];
    const note = new Set<string>();
    let fatti = 0;
    let falliti = 0;
    avanza(0, 0);

    for (const blocco of blocchi) {
      if (segnale.aborted) {
        break;
      }
      // PASSO 2 - Si leggono i file. Quelli illeggibili o troppo grandi si saltano, scrivendolo nel registro
      const letti: (FileDaControllare & { uri: vscode.Uri })[] = [];
      for (const uri of blocco) {
        try {
          const testo = await leggiTesto(uri);
          if (troppoGrande(testo)) {
            registro.appendLine(`${uri.fsPath}: più grande di 1 MB, saltato`);
          } else {
            letti.push({ uri, nome: path.basename(uri.fsPath), testo });
          }
        } catch (errore) {
          registro.appendLine(`${uri.fsPath}: non si riesce a leggere, saltato (${errore})`);
        }
      }

      // PASSO 3 - Un solo Opengrep per tutto il blocco. I risultati si salvano alla fine, quando sono completi
      if (letti.length > 0) {
        try {
          let risultati: Problema[][] = [];
          const nota = await controlla({
            file: letti,
            risorse: context.asAbsolutePath('risorse'),
            regoleStandard: opzione(letti[0].uri, 'usaRegoleStandard', true),
            ...programmi(letti[0].uri)
          }, segnale, (problemi) => { risultati = problemi; }, (riga) => registro.appendLine(riga));
          if (segnale.aborted) {
            break;
          }
          const presenti = await Promise.all(letti.map(({ uri }) => esiste(uri)));
          if (segnale.aborted) {
            break;
          }
          for (const [numero, { uri, testo }] of letti.entries()) {
            if (!presenti[numero]) {
              registro.appendLine(`${uri.fsPath}: eliminato durante il controllo, risultato scartato`);
              continue;
            }
            // Se intanto il file e' stato modificato nell'editor le righe non corrispondono: si salta
            const aperto = vscode.workspace.textDocuments.find((documento) => documento.uri.toString() === uri.toString());
            if (aperto && aperto.getText() !== testo) {
              registro.appendLine(`${uri.fsPath}: modificato durante il controllo, risultato scartato`);
              continue;
            }
            archivio.registra(uri, testo, risultati[numero], true);
            barra.segna(uri, { fase: 'finito', nota });
            giaAvvisate.set(uri.toString(), regoleDi(uri));
            controllati.push(uri);
          }
          if (nota) {
            note.add(nota);
          }
        } catch (errore) {
          if (segnale.aborted) {
            break;
          }
          // Se manca un programma non funzionerebbe nemmeno il resto: ci si ferma.
          // Per gli altri errori si va avanti col blocco successivo
          if (errore instanceof ProgrammaNonTrovato) {
            throw errore;
          }
          falliti += letti.length;
          segnalaErrore(`${letti.length} file`, errore, false);
        }
      }
      fatti += blocco.length;
      avanza(fatti, blocco.length);
    }

    // PASSO 4 - Se non e' andato bene niente e' un errore, non un controllo finito
    if (controllati.length === 0 && falliti > 0) {
      throw new Error('nessun file controllato, i motivi sono nelle righe sopra.');
    }
    return { controllati, note: [...note] };
  };

  // COMANDI: gli stessi nomi dichiarati in package.json

  const comando = (nome: string, azione: (...argomenti: any[]) => unknown) =>
    vscode.commands.registerCommand(`securityTools.${nome}`, azione);

  // I comandi su una segnalazione partono dalla lampadina (che passa la segnalazione) o dall'elenco (che passa la voce)
  const segnalazioneDa = (cosa: Segnalazione | Voce | undefined): Segnalazione | undefined =>
    !cosa ? undefined : !('tipo' in cosa) ? cosa : cosa.tipo === 'segnalazione' ? cosa.segnalazione : undefined;

  const comandi = [
    // "Controlla questo file": vale anche per le cartelle ignorate, perche' l'utente lo ha chiesto.
    // Dal menu dei file arriva l'indirizzo, dall'elenco arriva la voce, altrimenti si usa il file aperto
    comando('controllaFile', async (cosa?: vscode.Uri | Voce) => {
      const uri = cosa instanceof vscode.Uri ? cosa
        : cosa?.tipo === 'file' ? cosa.uri
          : vscode.window.activeTextEditor?.document.uri;
      if (uri?.scheme !== 'file') {
        vscode.window.showWarningMessage('Security Tools: apri prima un file da controllare.');
        return;
      }
      // Il file va mostrato: il controllo di un file solo dimentica i risultati quando il file si chiude
      // Se e' gia' aperto si usa quello: riaprirlo da qui lo terrebbe in memoria anche dopo la chiusura
      const documento = vscode.workspace.textDocuments.find((aperto) => aperto.uri.toString() === uri.toString())
        ?? await vscode.workspace.openTextDocument(uri);
      await vscode.window.showTextDocument(documento, { preview: false });
      await controllaDocumento(documento, true);
    }),

    // "Controlla questa cartella": dal menu dei file oppure, senza indirizzo, tutto il progetto aperto
    comando('controllaCartella', async (uri?: vscode.Uri) => {
      const cartelle = uri instanceof vscode.Uri ? [uri] : (vscode.workspace.workspaceFolders ?? []).map((voce) => voce.uri);
      if (cartelle.length === 0) {
        vscode.window.showWarningMessage('Security Tools: apri prima una cartella.');
        return;
      }
      const file = (await Promise.all(cartelle.map(fileNellaCartella))).flat();
      if (file.length === 0) {
        vscode.window.showInformationMessage(
          'Security Tools: qui non ci sono file da controllare, oppure la cartella è tra quelle ignorate nelle impostazioni.');
        return;
      }
      await controllaTanti(file, cartelle.map((cartella) => path.basename(cartella.fsPath)).join(', '));
    }),

    // "Controlla i file modificati": quelli cambiati dall'ultimo commit
    comando('controllaModificati', async () => {
      const file = await fileModificati();
      if (!file) {
        vscode.window.showWarningMessage('Security Tools: la cartella aperta non usa git.');
      } else if (file.length === 0) {
        vscode.window.showInformationMessage('Security Tools: nessun file modificato da controllare.');
      } else {
        await controllaTanti(file, 'file modificati');
      }
    }),

    // "Come si corregge": apre la spiegazione di fianco al codice
    comando('comeSiCorregge', (cosa?: Segnalazione | Voce) => {
      const segnalazione = segnalazioneDa(cosa);
      if (segnalazione) {
        dettagli.mostraProblema(segnalazione.problema);
      }
    }),

    // "Ignora": nasconde la segnalazione, con la possibilita' di ripensarci subito
    comando('ignora', async (cosa?: Segnalazione | Voce) => {
      const segnalazione = segnalazioneDa(cosa);
      if (!segnalazione) {
        return;
      }
      await archivio.ignora(segnalazione);
      giaAvvisate.set(segnalazione.uri.toString(), regoleDi(segnalazione.uri));
      const annulla = 'Annulla';
      const scelta = await vscode.window.showInformationMessage(
        'Segnalazione ignorata solo su questo PC: la pipeline continuerà a mostrarla.', annulla);
      if (scelta === annulla) {
        await archivio.ripristina(segnalazione);
        giaAvvisate.set(segnalazione.uri.toString(), regoleDi(segnalazione.uri));
      }
    }),

    // "Ripristina le segnalazioni ignorate": tornano visibili tutte quelle del progetto
    comando('ripristinaIgnorate', async () => {
      const quante = archivio.quanteIgnorate();
      await archivio.ripristina();
      vscode.window.showInformationMessage(quante === 0
        ? 'Security Tools: non ci sono segnalazioni ignorate.'
        : `Security Tools: segnalazioni ripristinate: ${quante}. Quelle dei file non ancora controllati compariranno al prossimo controllo.`);
    }),

    // "Scegli quali segnalazioni mostrare": cambia l'impostazione gravitaMinima senza aprire le impostazioni
    comando('filtra', async () => {
      const impostazioni = vscode.workspace.getConfiguration('securityTools');
      const attuale = impostazioni.get<Gravita>('gravitaMinima', 'INFO');
      const scelte: { label: string; valore: Gravita; description?: string }[] = [
        { label: 'Tutte', valore: 'INFO' },
        { label: 'Rosse e gialle', valore: 'WARNING' },
        { label: 'Solo rosse', valore: 'ERROR' }
      ];
      scelte.forEach((voce) => { voce.description = voce.valore === attuale ? 'scelta attuale' : undefined; });
      const scelta = await vscode.window.showQuickPick(scelte, { placeHolder: 'Quali segnalazioni vuoi vedere?' });
      if (scelta) {
        // Si salva nelle impostazioni dell'utente, per non creare file nel progetto. Solo se il progetto
        // ha gia' un suo valore si cambia quello, altrimenti la scelta non avrebbe effetto
        const nelProgetto = impostazioni.inspect('gravitaMinima')?.workspaceValue !== undefined;
        await impostazioni.update('gravitaMinima', scelta.valore,
          nelProgetto ? vscode.ConfigurationTarget.Workspace : vscode.ConfigurationTarget.Global);
      }
    }),

    // "Cancella le segnalazioni": ferma tutto e toglie le sottolineature
    comando('cancellaSegnalazioni', () => {
      inCorso.forEach((interruttore) => interruttore.abort());
      inCorso.clear();
      controlloGrande?.abort();
      archivio.svuota();
      giaAvvisate.clear();
      barra.svuota();
    }),

    // "Salva il report": tutto quello che e' in archivio, in un file JSON scelto dall'utente
    comando('salvaReport', async () => {
      const segnalazioni = archivio.rapporto();
      if (segnalazioni.length === 0) {
        vscode.window.showInformationMessage('Security Tools: non c\'è niente da salvare. Prima esegui un controllo.');
        return;
      }
      // Di partenza si propone la cartella personale e non il progetto: il report non deve finire in git
      const nome = `report-sicurezza-${new Date().toISOString().slice(0, 10)}.json`;
      const destinazione = await vscode.window.showSaveDialog({
        defaultUri: vscode.Uri.file(path.join(os.homedir(), nome)),
        filters: { JSON: ['json'] },
        saveLabel: 'Salva il report'
      });
      if (!destinazione) {
        return;
      }
      const conta = (gravita: Gravita) => segnalazioni.filter((voce) => voce.gravita === gravita).length;
      const report = {
        creato: new Date().toISOString(),
        totale: segnalazioni.length,
        perGravita: { ERROR: conta('ERROR'), WARNING: conta('WARNING'), INFO: conta('INFO') },
        segnalazioni
      };
      await vscode.workspace.fs.writeFile(destinazione, Buffer.from(JSON.stringify(report, null, 2), 'utf8'));
      vscode.window.showInformationMessage(`Security Tools: report salvato (${segnalazioni.length} segnalazioni) in ${destinazione.fsPath}`);
    }),

    // "Mostra il registro": apre il pannello Output con i dettagli
    comando('mostraRegistro', () => registro.show()),

    // "Verifica l'installazione": controlla che Opengrep, Gitleaks e Python funzionino
    comando('verificaInstallazione', () => installazione.verifica(true))
  ];

  // EVENTI

  // Controlli automatici: solo file veri e fuori dalle cartelle ignorate
  const daSolo = (documento: vscode.TextDocument, impostazione: string, predefinito: boolean) =>
    documento.uri.scheme === 'file'
    && opzione(documento.uri, impostazione, predefinito)
    && !inCartellaIgnorata(documento.uri);

  let attesa: NodeJS.Timeout | undefined;
  const alCambioFile = (editor: vscode.TextEditor | undefined) => {
    barra.disegna();
    // Controllo all'apertura, se attivo: parte solo se dopo un attimo il file e' ancora quello che si guarda
    clearTimeout(attesa);
    const documento = editor?.document;
    if (documento && daSolo(documento, 'controllaAllApertura', false)) {
      attesa = setTimeout(() => {
        if (vscode.window.activeTextEditor?.document === documento
          && !archivio.controllato(documento.uri) && !inCorso.has(documento.uri.toString())) {
          void controllaDocumento(documento, false);
        }
      }, ATTESA_APERTURA);
    }
  };

  // Toglie dall'elenco i file eliminati. Se ne spariscono tanti insieme (una cartella, un cambio di ramo in git)
  // si aspetta che abbiano finito e si guarda una volta sola
  let attesaEliminati: NodeJS.Timeout | undefined;
  const togliEliminati = () => {
    clearTimeout(attesaEliminati);
    attesaEliminati = setTimeout(async () => {
      for (const uri of await archivio.togliSpariti()) {
        ferma(uri);
        giaAvvisate.delete(uri.toString());
        barra.segna(uri);
      }
    }, ATTESA_ELIMINATI);
  };
  // Avvisa di ogni file eliminato nel progetto, anche dal terminale, da git o da un altro programma.
  // I tre valori: non interessano i file creati (true) ne' quelli modificati (true), solo gli eliminati (false)
  const guardiano = vscode.workspace.createFileSystemWatcher('**/*', true, true, false);

  const eventi = [
    guardiano,
    guardiano.onDidDelete(togliEliminati),
    // Il guardiano non vede i file fuori dal progetto: si ricontrolla quando si torna su VS Code
    vscode.window.onDidChangeWindowState(({ focused }) => { if (focused) { togliEliminati(); } }),
    archivio.quandoCambia(aggiornaVista),
    vscode.window.onDidChangeActiveTextEditor(alCambioFile),

    // File salvato
    vscode.workspace.onDidSaveTextDocument((documento) => {
      if (daSolo(documento, 'controllaAlSalvataggio', true)) {
        void controllaDocumento(documento, false);
      }
    }),

    // File aperto: se era stato controllato da chiuso e intanto e' cambiato, le righe non corrispondono piu'
    vscode.workspace.onDidOpenTextDocument((documento) => {
      if (archivio.controllato(documento.uri) && !archivio.aggiornato(documento.uri, documento.getText())) {
        archivio.togli(documento.uri);
        barra.segna(documento.uri);
      }
    }),

    // File chiuso: si ferma il suo controllo. Le segnalazioni si tolgono, a meno che il file sia stato
    // controllato insieme ad altri: in quel caso l'elenco deve restare completo
    vscode.workspace.onDidCloseTextDocument((documento) => {
      const fermato = inCorso.has(documento.uri.toString());
      ferma(documento.uri);
      if (fermato || !archivio.restaDaChiuso(documento.uri)) {
        archivio.togli(documento.uri);
        giaAvvisate.delete(documento.uri.toString());
        barra.segna(documento.uri);
      }
    }),

    // File cancellati o rinominati da dentro VS Code: si tolgono subito. Le vecchie segnalazioni non portano piu' da nessuna parte
    vscode.workspace.onDidDeleteFiles(({ files }) => files.forEach((uri) => archivio.togliPercorso(uri))),
    vscode.workspace.onDidRenameFiles(({ files }) => files.forEach(({ oldUri }) => archivio.togliPercorso(oldUri))),

    // Impostazioni cambiate: il filtro si applica subito, senza rifare i controlli
    vscode.workspace.onDidChangeConfiguration((evento) => {
      if (evento.affectsConfiguration('securityTools.gravitaMinima')) {
        archivio.ridisegnaTutto();
        giaAvvisate.forEach((_regole, chiave) => giaAvvisate.set(chiave, regoleDi(vscode.Uri.parse(chiave))));
      }
    })
  ];

  // La lampadina vale per tutti i tipi di file
  const lampadina = vscode.languages.registerCodeActionsProvider({ scheme: 'file' }, new Lampadina(archivio),
    { providedCodeActionKinds: [vscode.CodeActionKind.QuickFix] });

  // Tutto quello che abbiamo acceso: VS Code lo spegne da solo alla chiusura. L'ultima voce ferma i Opengrep
  // ancora in corso, altrimenti continuerebbero a girare anche a VS Code chiuso
  context.subscriptions.push(
    sottolineature, registro, barra, dettagli, ...schede, azioni, lampadina, ...comandi, ...eventi,
    {
      dispose: () => {
        clearTimeout(attesa);
        clearTimeout(attesaEliminati);
        inCorso.forEach((interruttore) => interruttore.abort());
        controlloGrande?.abort();
      }
    }
  );

  // Si parte: la scritta per il file gia' aperto e la verifica dei programmi, senza far aspettare VS Code
  alCambioFile(vscode.window.activeTextEditor);
  void installazione.verifica(false);
}

// SPEGNIMENTO: ci pensa context.subscriptions

export function deactivate() {}
