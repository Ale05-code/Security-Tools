// Copia nell'estensione le regole Opengrep e aspx_to_cs.py, presi dalla cartella 'security' del progetto.
//
// PERCHE': il pacchetto .vsix contiene solo i file di questa cartella, ma le regole stanno in ../security.
// Copiandole a ogni compilazione l'originale resta uno solo: si modifica la', mai dentro 'risorse'.
//
// Parte da solo con 'npm run compile', quindi anche con F5 e quando si crea il pacchetto.

const fs = require('node:fs');
const path = require('node:path');

const origine = path.join(__dirname, '..', '..', 'security');
const destinazione = path.join(__dirname, '..', 'risorse');

// Si riparte da zero: se una regola e' stata cancellata nell'originale, deve sparire anche qui
fs.rmSync(destinazione, { recursive: true, force: true });
fs.mkdirSync(destinazione);

// Solo quello che serve: i file di ZAP restano fuori, non devono finire nel pacchetto
fs.cpSync(path.join(origine, 'opengrep-rules'), path.join(destinazione, 'opengrep-rules'), { recursive: true });
fs.copyFileSync(path.join(origine, 'aspx_to_cs.py'), path.join(destinazione, 'aspx_to_cs.py'));

console.log('Regole e aspx_to_cs.py copiati in risorse/');
