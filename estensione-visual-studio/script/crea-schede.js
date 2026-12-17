// Copia i testi di "Come si corregge" da estensione-vs-code/src/schede.ts a schede.json, che finisce in questa estensione.
//
// PERCHE': i testi devono essere gli stessi nelle due estensioni. Si scrivono una volta sola, in schede.ts.
// Uso: prima 'npm run compile' nella cartella estensione-vs-code, poi 'node script/crea-schede.js' da qui.

const fs = require('node:fs');
const path = require('node:path');

const { SCHEDE, schedaDi } = require('../../estensione-vs-code/out/schede.js');
const { PREFISSO_SEGRETI } = require('../../estensione-vs-code/out/controllo.js');

// La scheda dei segreti vale per tutte le regole di Gitleaks: si salva col solo prefisso come nome
const tutte = { ...SCHEDE, [PREFISSO_SEGRETI]: schedaDi(PREFISSO_SEGRETI) };
fs.writeFileSync(path.join(__dirname, '..', 'schede.json'), JSON.stringify(tutte, null, 2) + '\n');
console.log(`schede.json: ${Object.keys(tutte).length} schede`);
