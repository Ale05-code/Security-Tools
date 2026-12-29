// Avvisa se una regola non ha la sua scheda "Come si corregge" in src/schede.ts, o se una scheda
// e' rimasta senza regola. Parte alla fine di 'npm run compile'. E' solo un avviso: non blocca niente.

const fs = require('node:fs');
const path = require('node:path');
const { SCHEDE } = require('../out/schede.js');

// Gli id delle regole: si leggono dalle righe "- id: nome-regola" dei file .yml
const cartella = path.join(__dirname, '..', 'risorse', 'opengrep-rules');
const regole = fs.readdirSync(cartella)
  .filter((nome) => /\.ya?ml$/.test(nome))
  .flatMap((nome) => [...fs.readFileSync(path.join(cartella, nome), 'utf8').matchAll(/^\s*- id:\s*(\S+)/gm)])
  .map((trovata) => trovata[1]);

// Confronto nei due sensi
const senzaScheda = regole.filter((id) => !(id in SCHEDE));
const senzaRegola = Object.keys(SCHEDE).filter((id) => !regole.includes(id));

if (senzaScheda.length > 0) {
  console.warn(`ATTENZIONE - regole senza scheda in src/schede.ts: ${senzaScheda.join(', ')}`);
}
if (senzaRegola.length > 0) {
  console.warn(`ATTENZIONE - schede senza regola: ${senzaRegola.join(', ')}`);
}
console.log(`Schede "Come si corregge": ${regole.length - senzaScheda.length} su ${regole.length} regole`);
