// LE SCHEDE "COME SI CORREGGE": una per ognuna delle nostre regole.
//
// Il nome a sinistra deve essere uguale all'id della regola in security/opengrep-rules.
// Quando aggiungi una regola aggiungi qui la sua scheda: se manca non si rompe niente, ma l'utente
// vede solo il messaggio della regola. 'npm run compile' avvisa se ne manca qualcuna.

import { PREFISSO_SEGRETI } from './controllo';

export interface Scheda {
  titolo: string;      // nome semplice del problema
  rischio: string;     // cosa puo' succedere se non si corregge
  rimedio: string;     // cosa fare
  sbagliato: string;   // esempio di codice pericoloso
  corretto: string;    // lo stesso esempio, corretto
}

// Testi usati da piu' regole: lo stesso problema in linguaggi diversi si spiega allo stesso modo

const RISCHIO_SQL = 'Chi usa il sito può scrivere pezzi di SQL al posto del valore previsto e quindi leggere, modificare o cancellare i dati, oppure entrare senza password.';
const RISCHIO_REDIRECT = 'Un link che inizia con l\'indirizzo del nostro sito può portare a un sito falso, per esempio una copia della pagina di login. Chi lo riceve si fida perché riconosce il nostro indirizzo.';
const RIMEDIO_REDIRECT = 'Accetta solo pagine di un elenco fisso. Controllare che l\'indirizzo inizi con "/" non basta: "//sito-falso.it" porta fuori dal sito.';
const RISCHIO_SSRF = 'Il server può essere usato per raggiungere sistemi interni che da fuori non si vedono: altri server, pannelli di amministrazione, servizi del cloud.';
const RIMEDIO_SSRF = 'Non usare mai l\'indirizzo scritto dall\'utente. Fagli scegliere una voce e prendi l\'indirizzo da un elenco fisso.';
const RISCHIO_XSS = 'Qualcuno può inserire uno script che gira nel browser degli altri utenti, con il loro accesso: può agire al posto loro, rubare dati o mostrare un login falso.';
const RISCHIO_CORS = 'Qualsiasi sito può leggere dal browser le risposte di queste pagine. È un problema se contengono dati non pubblici.';
const RISCHIO_ERRORI = 'Gli errori completi mostrano percorsi, query e pezzi di codice: informazioni che aiutano chi vuole attaccare il sito.';

export const SCHEDE: Record<string, Scheda> = {

  // C# - INJECTION, FILE E REDIRECT (csharp-injection.yml)

  'csharp-sqli-user-input': {
    titolo: 'SQL injection',
    rischio: RISCHIO_SQL,
    rimedio: 'Non unire mai il valore al testo della query: passalo come parametro. Togliere gli apici a mano non basta.',
    sbagliato: `var cmd = new SqlCommand(
  "SELECT * FROM Utenti WHERE Nome = '" + txtNome.Text + "'", conn);`,
    corretto: `var cmd = new SqlCommand(
  "SELECT * FROM Utenti WHERE Nome = @nome", conn);
cmd.Parameters.AddWithValue("@nome", txtNome.Text);`
  },
  'csharp-sqli-concat-audit': {
    titolo: 'Query SQL costruita unendo pezzi',
    rischio: 'Se uno dei pezzi può essere scelto da un utente, anche passando prima dal database, è una SQL injection. Se sono tutti numeri o testi fissi non c\'è pericolo.',
    rimedio: 'Controlla da dove arriva ogni variabile. Nel dubbio usa i parametri. I nomi di tabelle e colonne non possono essere parametri: prendili da un elenco fisso.',
    sbagliato: `string sql = "SELECT * FROM Corsi WHERE Stato = '" + stato + "'";`,
    corretto: `string sql = "SELECT * FROM Corsi WHERE Stato = @stato";
cmd.Parameters.AddWithValue("@stato", stato);`
  },
  'csharp-path-traversal': {
    titolo: 'Percorso di file scelto dall\'utente',
    rischio: 'Scrivendo "../" nel nome si esce dalla cartella prevista: si possono leggere, sovrascrivere o cancellare altri file del server, per esempio il web.config.',
    rimedio: 'Tieni solo il nome del file con Path.GetFileName e uniscilo a una cartella fissa. Controlla anche che l\'utente possa vedere proprio quel file.',
    sbagliato: `string file = Server.MapPath("~/Documenti/" + Request["nome"]);
Response.WriteFile(file);`,
    corretto: `string nome = Path.GetFileName(Request["nome"] ?? "");
string file = Path.Combine(Server.MapPath("~/Documenti"), nome);
if (nome != "" && File.Exists(file))
  Response.WriteFile(file);`
  },
  'csharp-open-redirect': {
    titolo: 'Redirect verso un indirizzo scelto dall\'utente',
    rischio: RISCHIO_REDIRECT,
    rimedio: RIMEDIO_REDIRECT,
    sbagliato: `Response.Redirect(Request["url"]);`,
    corretto: `string[] ammesse = { "/Home.aspx", "/Profilo.aspx" };
string pagina = Request["url"];
Response.Redirect(ammesse.Contains(pagina) ? pagina : "/Home.aspx");`
  },

  // C# - XSS (csharp-xss.yml)

  'csharp-xss-html': {
    titolo: 'XSS: testo dell\'utente nella pagina',
    rischio: RISCHIO_XSS,
    rimedio: 'Codifica il testo mentre lo scrivi nella pagina. Nelle .aspx basta usare <%: %> al posto di <%= %>.',
    sbagliato: `lblSaluto.Text = "Ciao " + Request["nome"];

<%= Request["nome"] %>`,
    corretto: `lblSaluto.Text = "Ciao " + HttpUtility.HtmlEncode(Request["nome"]);

<%: Request["nome"] %>`
  },
  'csharp-xss-javascript': {
    titolo: 'XSS: testo dell\'utente dentro JavaScript',
    rischio: RISCHIO_XSS,
    rimedio: 'Dentro uno script HtmlEncode non basta: usa JavaScriptStringEncode. Con "true" aggiunge anche le virgolette, quindi non scriverle tu.',
    sbagliato: `string js = "alert('" + txtNome.Text + "');";
ClientScript.RegisterStartupScript(GetType(), "msg", js, true);`,
    corretto: `string js = "alert(" +
  HttpUtility.JavaScriptStringEncode(txtNome.Text, true) + ");";
ClientScript.RegisterStartupScript(GetType(), "msg", js, true);`
  },
  'csharp-xss-url': {
    titolo: 'XSS: indirizzo di un link scelto dall\'utente',
    rischio: 'Un indirizzo che inizia con "javascript:" esegue uno script quando qualcuno ci clicca.',
    rimedio: 'Accetta solo indirizzi http e https. Se l\'utente sceglie solo un parametro, codificalo con UrlEncode.',
    sbagliato: `lnkSito.NavigateUrl = txtSito.Text;`,
    corretto: `Uri sito;
if (Uri.TryCreate(txtSito.Text, UriKind.Absolute, out sito)
    && (sito.Scheme == "http" || sito.Scheme == "https"))
  lnkSito.NavigateUrl = sito.AbsoluteUri;

// se cambia solo un parametro
lnk.NavigateUrl = "Cerca.aspx?q=" + HttpUtility.UrlEncode(txtCerca.Text);`
  },
  'csharp-xss-stored-audit': {
    titolo: 'Possibile XSS: dato del database nella pagina',
    rischio: 'Se quel campo lo può scrivere un utente (nome, descrizione, messaggio), può salvarci uno script che parte per chiunque apra la pagina. Se è un numero, un ID o una data non c\'è pericolo.',
    rimedio: 'Controlla chi può scrivere quel campo. Nel dubbio codifica: se era testo normale, sullo schermo non cambia niente.',
    sbagliato: `lblNome.Text = riga["Nome"].ToString();

<%# Eval("Descrizione") %>`,
    corretto: `lblNome.Text = HttpUtility.HtmlEncode(riga["Nome"].ToString());

<%#: Eval("Descrizione") %>`
  },

  // C# - CSRF (csharp-csrf.yml)

  'csharp-csrf-handler': {
    titolo: 'Possibile CSRF: la pagina modifica dati senza controllare chi la chiama',
    rischio: 'Un altro sito può far eseguire l\'azione al browser di un utente già collegato, senza che se ne accorga.',
    rimedio: 'Accetta solo POST e verifica un token anti-CSRF. Per le chiamate Ajax basta almeno controllare l\'header X-Requested-With. Se la protezione c\'è già altrove, ignora la segnalazione.',
    sbagliato: `protected void Page_Load(object sender, EventArgs e)
{
    Cancella(Request["id"]);
}`,
    corretto: `protected void Page_Load(object sender, EventArgs e)
{
    if (Request.HttpMethod != "POST"
        || Request.Headers["X-Requested-With"] != "XMLHttpRequest")
    {
        Response.StatusCode = 403;
        Response.End();
    }
    Cancella(Request.Form["id"]);
}`
  },
  'csharp-csrf-mvc': {
    titolo: 'CSRF: azione MVC senza token',
    rischio: 'Un altro sito può inviare il form a nome dell\'utente collegato.',
    rimedio: 'Aggiungi [ValidateAntiForgeryToken] all\'azione e @Html.AntiForgeryToken() nel form.',
    sbagliato: `[HttpPost]
public ActionResult Cancella(int id)`,
    corretto: `[HttpPost]
[ValidateAntiForgeryToken]
public ActionResult Cancella(int id)`
  },
  'csharp-csrf-webmethod-get': {
    titolo: 'CSRF: metodo chiamabile con un link',
    rischio: 'Basta un link o un\'immagine in un altro sito per chiamare il metodo a nome dell\'utente.',
    rimedio: 'Se il metodo modifica dati, togli UseHttpGet = true.',
    sbagliato: `[WebMethod]
[ScriptMethod(UseHttpGet = true)]
public static void Cancella(int id)`,
    corretto: `[WebMethod]
public static void Cancella(int id)`
  },

  // CSRF, altri linguaggi (altri-csrf.yml)

  'php-csrf': {
    titolo: 'Possibile CSRF in PHP',
    rischio: 'Un altro sito può far eseguire un\'azione al browser di un utente già collegato.',
    rimedio: 'Metti un token casuale nella sessione e nel form, e controllalo prima di modificare i dati.',
    sbagliato: `elimina($_POST['id']);`,
    corretto: `if (!hash_equals($_SESSION['csrf'], $_POST['csrf'] ?? '')) {
    http_response_code(403);
    exit;
}
elimina($_POST['id']);`
  },
  'express-csrf': {
    titolo: 'Possibile CSRF in Express',
    rischio: 'Un altro sito può far eseguire un\'azione al browser di un utente già collegato.',
    rimedio: 'Usa un middleware anti-CSRF o cookie con SameSite. Se l\'API usa un token nell\'header, ignora la segnalazione.',
    sbagliato: `app.use(session({ secret }));`,
    corretto: `app.use(session({ secret, cookie: { sameSite: 'lax', httpOnly: true } }));`
  },
  'python-csrf-disattivato': {
    titolo: 'Protezione CSRF disattivata',
    rischio: 'Un altro sito può far eseguire un\'azione al browser di un utente già collegato.',
    rimedio: 'Togli l\'esenzione, a meno che la richiesta non usi i cookie per autenticarsi.',
    sbagliato: `@csrf_exempt
def cancella(request):`,
    corretto: `def cancella(request):`
  },
  'flask-csrf': {
    titolo: 'Possibile CSRF in Flask',
    rischio: 'Un altro sito può far eseguire un\'azione al browser di un utente già collegato.',
    rimedio: 'Attiva CSRFProtect di flask_wtf.',
    sbagliato: `app = Flask(__name__)`,
    corretto: `app = Flask(__name__)
CSRFProtect(app)`
  },
  'spring-csrf-disattivato': {
    titolo: 'Protezione CSRF disattivata in Spring',
    rischio: 'Un altro sito può far eseguire un\'azione al browser di un utente già collegato.',
    rimedio: 'Non disattivarla se l\'accesso usa i cookie di sessione.',
    sbagliato: `http.csrf().disable();`,
    corretto: `http.csrf(Customizer.withDefaults());`
  },

  // PER PIU' LINGUAGGI (generali.yml)

  'password-posta-nel-codice': {
    titolo: 'Password scritta nel codice',
    rischio: 'Chiunque legge il codice può usare la casella o il servizio.',
    rimedio: 'Spostala in una configurazione protetta e cambiala: resta nella storia di git.',
    sbagliato: `new NetworkCredential("posta@esempio.it", "password");`,
    corretto: `new NetworkCredential(utente, Environment.GetEnvironmentVariable("SMTP_PASSWORD"));`
  },
  'password-database-in-chiaro': {
    titolo: 'Password del database in chiaro',
    rischio: 'Chi legge il file ha le credenziali del database.',
    rimedio: 'Usa un archivio di segreti o cifra la sezione, poi cambia la password.',
    sbagliato: `Server=db;User Id=app;Password=segreta;`,
    corretto: `Server=db;Integrated Security=true;`
  },
  'password-in-get': {
    titolo: 'Password inviata in GET',
    rischio: 'La password finisce nell\'indirizzo, nei log del server e nella cronologia.',
    rimedio: 'Invia in POST e accetta solo POST sul server.',
    sbagliato: `$.ajax({ type: 'GET', data: { pass: p } });`,
    corretto: `$.ajax({ type: 'POST', data: { pass: p } });`
  },
  'script-esterno-in-http': {
    titolo: 'Script caricato in http',
    rischio: 'Chi sta sulla rete può modificare lo script ed eseguirlo nel tuo sito.',
    rimedio: 'Carica in https.',
    sbagliato: `<script src="http://esempio.it/a.js"></script>`,
    corretto: `<script src="https://esempio.it/a.js"></script>`
  },
  'idor-id-utente-dalla-richiesta': {
    titolo: 'Possibile accesso ai dati altrui (IDOR)',
    rischio: 'Cambiando un numero nella richiesta si leggono o modificano i dati di un altro utente.',
    rimedio: 'Prendi l\'id dalla sessione, oppure controlla che chi chiama possa operare su quell\'id.',
    sbagliato: `int id = int.Parse(Request["idPersona"]);`,
    corretto: `int id = Globale.UtenteCorrente.Id;`
  },


  // JAVASCRIPT (javascript.yml)

  'js-redirect-da-indirizzo': {
    titolo: 'Possibile reindirizzamento a un altro sito',
    rischio: 'Un link preparato apposta può portare l\'utente su un sito falso, partendo dal tuo.',
    rimedio: 'Accetta solo destinazioni interne. Se ricarichi la stessa pagina, ignora la segnalazione.',
    sbagliato: `location.href = location.hash.substring(1);`,
    corretto: `var pagina = location.hash.substring(1);
if (/^\/[a-zA-Z0-9]/.test(pagina)) location.href = pagina;`
  },
  'js-prototype-pollution-ciclo': {
    titolo: 'Possibile modifica del prototipo degli oggetti',
    rischio: 'Con un nome come __proto__ si cambia il comportamento di tutti gli oggetti della pagina.',
    rimedio: 'Scarta __proto__, constructor e prototype prima di scendere nell\'oggetto.',
    sbagliato: `obj = obj[chiave];`,
    corretto: `if (chiave === '__proto__' || chiave === 'constructor' || chiave === 'prototype') break;
obj = obj[chiave];`
  },

  // C# - ALTRE (csharp-altre.yml)

  'csharp-ssrf': {
    titolo: 'Il server apre un indirizzo scelto dall\'utente (SSRF)',
    rischio: RISCHIO_SSRF,
    rimedio: RIMEDIO_SSRF,
    sbagliato: `string testo = new WebClient().DownloadString(Request["url"]);`,
    corretto: `var servizi = new Dictionary<string, string> {
  { "meteo", "https://api.meteo.example/oggi" },
  { "news",  "https://api.news.example/ultime" }
};
string url;
if (servizi.TryGetValue(Request["servizio"] ?? "", out url))
  testo = new WebClient().DownloadString(url);`
  },
  'csharp-ldap-injection': {
    titolo: 'LDAP injection',
    rischio: 'Con caratteri come * e ( ) si può cambiare la ricerca: vedere altri utenti o superare un login.',
    rimedio: 'Sostituisci i caratteri speciali prima di usare il testo nel filtro. La barra \\ va sostituita per prima.',
    sbagliato: `ricerca.Filter = "(uid=" + txtUtente.Text + ")";`,
    corretto: `string utente = txtUtente.Text
  .Replace("\\\\", "\\\\5c").Replace("*", "\\\\2a")
  .Replace("(", "\\\\28").Replace(")", "\\\\29")
  .Replace("\\0", "\\\\00");
ricerca.Filter = "(uid=" + utente + ")";`
  },
  'csharp-unsafe-reflection': {
    titolo: 'Classe da caricare scelta dall\'utente',
    rischio: 'L\'utente può far creare al server oggetti non previsti, fino a far eseguire codice.',
    rimedio: 'Fai scegliere una voce da un elenco fisso e crea tu l\'oggetto.',
    sbagliato: `var tipo = Type.GetType(Request["tipo"]);
var report = Activator.CreateInstance(tipo);`,
    corretto: `IReport report;
switch (Request["tipo"]) {
  case "pdf":   report = new ReportPdf();   break;
  case "excel": report = new ReportExcel(); break;
  default: throw new ArgumentException("Tipo non previsto");
}`
  },
  'csharp-header-injection': {
    titolo: 'Testo dell\'utente in un header HTTP',
    rischio: 'Con un "a capo" nel testo si possono aggiungere altri header o cambiare la risposta del server.',
    rimedio: 'Togli gli a capo. Per i nomi di file usa Path.GetFileName e togli anche le virgolette.',
    sbagliato: `Response.AddHeader("Content-Disposition",
  "attachment; filename=" + Request["nome"]);`,
    corretto: `string nome = Path.GetFileName(Request["nome"] ?? "file")
  .Replace("\\r", "").Replace("\\n", "").Replace("\\"", "");
Response.AddHeader("Content-Disposition",
  "attachment; filename=\\"" + nome + "\\"");`
  },
  'csharp-regex-injection': {
    titolo: 'Espressione regolare scritta dall\'utente',
    rischio: 'Un\'espressione costruita apposta può tenere occupato il server per minuti e bloccare il sito.',
    rimedio: 'Usa Regex.Escape, così il testo viene cercato così com\'è. Metti anche un tempo massimo.',
    sbagliato: `bool trovato = Regex.IsMatch(testo, txtCerca.Text);`,
    corretto: `bool trovato = Regex.IsMatch(testo, Regex.Escape(txtCerca.Text),
  RegexOptions.None, TimeSpan.FromSeconds(1));`
  },
  'csharp-log-injection': {
    titolo: 'Testo dell\'utente nei log',
    rischio: 'Con gli a capo si possono creare righe di log false, che confondono chi cerca un problema.',
    rimedio: 'Togli gli a capo. Non scrivere mai nei log password, token o dati personali.',
    sbagliato: `log.Info("Login di " + txtUtente.Text);`,
    corretto: `string utente = txtUtente.Text.Replace("\\r", " ").Replace("\\n", " ");
log.Info("Login di " + utente);`
  },
  'csharp-email-html-injection': {
    titolo: 'Testo dell\'utente dentro un\'email',
    rischio: 'Se l\'email è in HTML si possono aggiungere link o immagini false: l\'email arriva dal nostro indirizzo e sembra vera.',
    rimedio: 'Codifica il testo dell\'utente prima di inserirlo.',
    sbagliato: `mail.IsBodyHtml = true;
mail.Body = "<p>Messaggio: " + txtMessaggio.Text + "</p>";`,
    corretto: `mail.IsBodyHtml = true;
mail.Body = "<p>Messaggio: " +
  HttpUtility.HtmlEncode(txtMessaggio.Text) + "</p>";`
  },
  'csharp-insecure-deserialization': {
    titolo: 'Deserializzazione insicura',
    rischio: 'Se qualcuno può modificare quei dati, può far eseguire codice sul server mentre vengono letti.',
    rimedio: 'Usa JSON verso una classe precisa, senza TypeNameHandling. BinaryFormatter non si può rendere sicuro: va sostituito.',
    sbagliato: `var dati = (Ordine)new BinaryFormatter().Deserialize(stream);`,
    corretto: `string json = new StreamReader(stream).ReadToEnd();
var dati = JsonConvert.DeserializeObject<Ordine>(json);`
  },
  'csharp-xxe': {
    titolo: 'XML con entità esterne attive (XXE)',
    rischio: 'Un file XML costruito apposta può far leggere al server i propri file o fargli aprire indirizzi interni.',
    rimedio: 'Disattiva DTD ed entità esterne prima di leggere l\'XML.',
    sbagliato: `var xml = new XmlDocument();
xml.XmlResolver = new XmlUrlResolver();
xml.Load(stream);`,
    corretto: `var opzioni = new XmlReaderSettings {
  DtdProcessing = DtdProcessing.Prohibit,
  XmlResolver = null
};
var xml = new XmlDocument { XmlResolver = null };
using (var lettore = XmlReader.Create(stream, opzioni))
  xml.Load(lettore);`
  },
  'csharp-tls-validation-disabled': {
    titolo: 'Controllo del certificato HTTPS disattivato',
    rischio: 'Chi sta in mezzo alla connessione può fingersi l\'altro server e leggere o cambiare tutto quello che passa.',
    rimedio: 'Togli la riga. Se serviva per un certificato interno, installa quel certificato tra quelli attendibili del server.',
    sbagliato: `ServicePointManager.ServerCertificateValidationCallback =
  (s, cert, catena, errori) => true;`,
    corretto: `// Nessuna riga: il controllo di .NET è già attivo.`
  },
  'csharp-tls-old-version': {
    titolo: 'Versione vecchia di SSL/TLS',
    rischio: 'SSL 3, TLS 1.0 e TLS 1.1 hanno difetti noti: la connessione può essere letta da altri.',
    rimedio: 'Lascia solo TLS 1.2 o successivi. Verifica prima che l\'altro server li supporti.',
    sbagliato: `ServicePointManager.SecurityProtocol =
  SecurityProtocolType.Tls | SecurityProtocolType.Tls11;`,
    corretto: `ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;`
  },
  'csharp-weak-hash': {
    titolo: 'MD5 o SHA1',
    rischio: 'Le password salvate così si ricavano in poco tempo. Se l\'hash serve solo a confrontare file, il rischio è basso.',
    rimedio: 'Per le password usa BCrypt (pacchetto BCrypt.Net-Next) o PBKDF2. Per il resto usa SHA256. Le password già salvate vanno convertite al primo login di ogni utente.',
    sbagliato: `var hash = MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(password));`,
    corretto: `// salvataggio
string hash = BCrypt.Net.BCrypt.HashPassword(password);
// login
bool giusta = BCrypt.Net.BCrypt.Verify(password, hash);`
  },
  'csharp-weak-cipher': {
    titolo: 'Cifratura debole',
    rischio: 'DES, 3DES, RC2 e la modalità ECB sono superati: i dati cifrati possono essere letti o riconosciuti.',
    rimedio: 'Usa AES con un IV nuovo ogni volta, da salvare insieme ai dati (non è segreto). I dati vecchi vanno decifrati e cifrati di nuovo.',
    sbagliato: `var cifra = new TripleDESCryptoServiceProvider {
  Mode = CipherMode.ECB
};`,
    corretto: `using (var aes = Aes.Create()) {   // CBC è già il predefinito
  aes.Key = chiave;                // letta dalla configurazione
  aes.GenerateIV();                // nuovo a ogni cifratura
  // salva aes.IV insieme ai dati cifrati
}`
  },
  'csharp-hardcoded-crypto-key': {
    titolo: 'Chiave di cifratura scritta nel codice',
    rischio: 'Chiunque legga il repo può decifrare i dati.',
    rimedio: 'Tieni la chiave fuori dal repo e cambiala: quella vecchia resta nella cronologia di git. Cambiandola, i dati già cifrati vanno convertiti.',
    sbagliato: `aes.Key = Encoding.UTF8.GetBytes("1234567890123456");`,
    corretto: `aes.Key = Convert.FromBase64String(
  Environment.GetEnvironmentVariable("CHIAVE_CIFRATURA"));`
  },
  'csharp-hardcoded-password': {
    titolo: 'Password scritta nel codice',
    rischio: 'La può leggere chiunque abbia accesso al repo, anche in futuro.',
    rimedio: 'Spostala fuori dal repo e poi cambiala: cancellarla dal codice non basta, resta nella cronologia di git.',
    sbagliato: `string password = "Segreta123";`,
    corretto: `string password = Environment.GetEnvironmentVariable("DB_PASSWORD");`
  },
  'csharp-insecure-random': {
    titolo: 'Numero casuale prevedibile',
    rischio: 'I valori di Random si possono indovinare: non vanno bene per password, token o codici OTP. Per mescolare domande o immagini vanno benissimo.',
    rimedio: 'Se il valore deve restare segreto usa RandomNumberGenerator.',
    sbagliato: `string token = new Random().Next().ToString();`,
    corretto: `var byteCasuali = new byte[32];
using (var generatore = RandomNumberGenerator.Create())
  generatore.GetBytes(byteCasuali);
string token = BitConverter.ToString(byteCasuali).Replace("-", "");`
  },
  'csharp-unrestricted-upload': {
    titolo: 'File caricato senza controlli',
    rischio: 'Se qualcuno carica un file .aspx e poi lo apre dal browser, il server lo esegue: può prendere il controllo del sito.',
    rimedio: 'Accetta solo le estensioni di un elenco, dai al file un nome nuovo e, se puoi, salvalo fuori dalla cartella del sito.',
    sbagliato: `fuFoto.SaveAs(Server.MapPath("~/Upload/" + fuFoto.FileName));`,
    corretto: `string[] ammesse = { ".jpg", ".png", ".pdf" };
string tipo = Path.GetExtension(fuFoto.FileName).ToLowerInvariant();
if (ammesse.Contains(tipo))
  fuFoto.SaveAs(Server.MapPath("~/Upload/" + Guid.NewGuid() + tipo));`
  },
  'csharp-error-details-exposed': {
    titolo: 'Dettagli dell\'errore mostrati all\'utente',
    rischio: RISCHIO_ERRORI,
    rimedio: 'Scrivi il dettaglio nei log e mostra all\'utente un messaggio generico.',
    sbagliato: `catch (Exception ex) {
  lblErrore.Text = ex.ToString();
}`,
    corretto: `catch (Exception ex) {
  log.Error("Salvataggio non riuscito", ex);
  lblErrore.Text = "Si è verificato un errore. Riprova più tardi.";
}`
  },
  'csharp-cors-any-origin': {
    titolo: 'Risposte leggibili da qualsiasi sito (CORS)',
    rischio: RISCHIO_CORS,
    rimedio: 'Indica solo il sito che ne ha bisogno. Se la chiamata parte dallo stesso sito, l\'header non serve: toglilo.',
    sbagliato: `Response.AddHeader("Access-Control-Allow-Origin", "*");`,
    corretto: `Response.AddHeader("Access-Control-Allow-Origin",
  "https://app.azienda.example");`
  },
  'csharp-zip-slip': {
    titolo: 'File estratto da uno zip fuori dalla cartella',
    rischio: 'Nello zip un file può chiamarsi "../../pagina.aspx": estraendolo finisce in un\'altra cartella e può sovrascrivere file del sito.',
    rimedio: 'Calcola il percorso finale e controlla che resti nella cartella prevista.',
    sbagliato: `file.ExtractToFile(Path.Combine(cartella, file.FullName));`,
    corretto: `string radice = Path.GetFullPath(cartella)
  .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
string arrivo = Path.GetFullPath(Path.Combine(radice, file.FullName));
if (!arrivo.StartsWith(radice, StringComparison.OrdinalIgnoreCase))
  throw new InvalidDataException("Percorso non valido nello zip");
file.ExtractToFile(arrivo);`
  },

  // WEBFORMS E WEB.CONFIG (webforms-config.yml)

  'webforms-validaterequest-disabled': {
    titolo: 'Filtro contro gli script disattivato',
    rischio: 'ASP.NET blocca da solo molti tentativi di inserire script. Senza filtro, ogni punto in cui la pagina scrive un dato dell\'utente può diventare un XSS.',
    rimedio: 'Riattivalo. Se un campo deve accettare HTML, spegnilo solo per quello con ValidateRequestMode e pulisci l\'HTML con una libreria.',
    sbagliato: `<%@ Page ValidateRequest="false" %>`,
    corretto: `<%@ Page %>

<asp:TextBox ID="txtHtml" runat="server"
  ValidateRequestMode="Disabled" />`
  },
  'webforms-eventvalidation-disabled': {
    titolo: 'Controllo dei postback disattivato',
    rischio: 'Il server accetta valori che non erano nella pagina, per esempio l\'ID di un altro utente al posto di una voce della tendina.',
    rimedio: 'Riattivalo. Se una tendina viene riempita da JavaScript, registra i valori ammessi. In ogni caso controlla sul server che l\'utente possa usare quel valore.',
    sbagliato: `<%@ Page EnableEventValidation="false" %>`,
    corretto: `<%@ Page %>

protected override void Render(HtmlTextWriter writer) {
  ClientScript.RegisterForEventValidation(ddlCorsi.UniqueID, "12");
  base.Render(writer);
}`
  },
  'webforms-viewstatemac-disabled': {
    titolo: 'ViewState senza firma',
    rischio: 'Il ViewState può essere modificato da chiunque, fino a far eseguire codice sul server. Le versioni aggiornate di .NET ignorano questa impostazione, ma non bisogna contarci.',
    rimedio: 'Togli l\'impostazione. Se era stata messa per un errore con più server, usa la stessa machineKey su tutti.',
    sbagliato: `<%@ Page EnableViewStateMac="false" %>`,
    corretto: `<%@ Page %>`
  },
  'webforms-viewstate-encryption-never': {
    titolo: 'ViewState leggibile',
    rischio: 'Chi apre la pagina può leggere tutto quello che il codice ha messo nel ViewState.',
    rimedio: 'Usa Auto o Always, e non mettere dati riservati nel ViewState: tienili nella sessione.',
    sbagliato: `<pages viewStateEncryptionMode="Never" />`,
    corretto: `<pages viewStateEncryptionMode="Always" />`
  },
  'webforms-request-validation-legacy': {
    titolo: 'Validazione delle richieste in modalità vecchia',
    rischio: 'Il filtro contro gli script vale solo per le pagine .aspx: handler e servizi restano scoperti.',
    rimedio: 'Usa almeno 4.5. Dopo il cambio prova i moduli in cui gli utenti inseriscono HTML: potrebbero venire bloccati.',
    sbagliato: `<httpRuntime requestValidationMode="2.0" />`,
    corretto: `<httpRuntime requestValidationMode="4.5" />`
  },
  'webconfig-debug-enabled': {
    titolo: 'Modalità debug attiva',
    rischio: 'In produzione rallenta il sito e mostra più dettagli negli errori.',
    rimedio: 'Metti false. Per tenerla attiva solo sul tuo PC usa Web.Release.config, che la toglie quando pubblichi.',
    sbagliato: `<compilation debug="true" />`,
    corretto: `<compilation debug="false" />`
  },
  'webconfig-custom-errors-off': {
    titolo: 'Errori completi visibili a tutti',
    rischio: RISCHIO_ERRORI,
    rimedio: 'Con RemoteOnly il dettaglio si vede solo dal server stesso.',
    sbagliato: `<customErrors mode="Off" />`,
    corretto: `<customErrors mode="RemoteOnly" defaultRedirect="~/Errore.aspx" />`
  },
  'webforms-trace-enabled': {
    titolo: 'Trace attivo',
    rischio: 'Mostra cookie, sessioni e dati delle richieste, anche di altri utenti.',
    rimedio: 'Disattivalo, nella pagina e nel web.config.',
    sbagliato: `<%@ Page Trace="true" %>
<trace enabled="true" />`,
    corretto: `<%@ Page %>
<trace enabled="false" />`
  },
  'webconfig-cookies-insecure': {
    titolo: 'Cookie poco protetti',
    rischio: 'Uno script può rubare il cookie e usare l\'accesso dell\'utente. Senza HTTPS può leggerlo anche chi sta sulla stessa rete.',
    rimedio: 'Attiva entrambe le opzioni. Con requireSSL il login funziona solo in HTTPS: controlla prima che il sito lo usi dappertutto.',
    sbagliato: `<httpCookies httpOnlyCookies="false" requireSSL="false" />`,
    corretto: `<httpCookies httpOnlyCookies="true" requireSSL="true" />`
  },
  'webconfig-cookieless-session': {
    titolo: 'Sessione scritta nell\'indirizzo',
    rischio: 'Chi riceve o vede il link entra nella sessione di un altro utente.',
    rimedio: 'Tieni la sessione nel cookie.',
    sbagliato: `<sessionState cookieless="true" />`,
    corretto: `<sessionState cookieless="UseCookies" />`
  },
  'webconfig-forms-protection': {
    titolo: 'Cookie di login non protetto del tutto',
    rischio: 'Il cookie può essere letto o modificato: qualcuno potrebbe entrare come un altro utente.',
    rimedio: 'Con All il cookie viene sia cifrato sia firmato.',
    sbagliato: `<forms loginUrl="Login.aspx" protection="None" />`,
    corretto: `<forms loginUrl="Login.aspx" protection="All" />`
  },
  'webconfig-machinekey-hardcoded': {
    titolo: 'machineKey scritta nel file',
    rischio: 'Chi legge il repo può falsificare i cookie di login e il ViewState, fino a eseguire codice sul server.',
    rimedio: 'Toglila dal repo e generane una nuova, da impostare sul server (IIS > Chiave computer). Cambiandola, gli utenti devono rifare il login.',
    sbagliato: `<machineKey validationKey="A1B2C3..." decryptionKey="D4E5F6..." />`,
    corretto: `<!-- Nessuna machineKey qui: è impostata su IIS -->`
  },
  'webconfig-password-in-clear': {
    titolo: 'Password del database in chiaro',
    rischio: 'Chiunque abbia accesso al repo può entrare nel database.',
    rimedio: 'Sposta le connessioni in un file che non va nel repo e cambia la password: quella vecchia resta nella cronologia di git.',
    sbagliato: `<connectionStrings>
  <add name="Db" connectionString="Server=db;User Id=sa;Password=Segreta123" />
</connectionStrings>`,
    corretto: `<!-- web.config -->
<connectionStrings configSource="connessioni.config" />

# .gitignore
connessioni.config`
  },
  'webconfig-directory-browsing': {
    titolo: 'Elenco dei file visibile a tutti',
    rischio: 'Chiunque può vedere e scaricare i file delle cartelle, anche quelli non collegati da nessuna pagina.',
    rimedio: 'Disattivalo.',
    sbagliato: `<directoryBrowse enabled="true" />`,
    corretto: `<directoryBrowse enabled="false" />`
  },
  'webconfig-header-checking-disabled': {
    titolo: 'Protezione degli header disattivata',
    rischio: 'Se un testo dell\'utente finisce in un header, con un "a capo" può aggiungerne altri.',
    rimedio: 'Togli l\'impostazione: la protezione è attiva da sola.',
    sbagliato: `<httpRuntime enableHeaderChecking="false" />`,
    corretto: `<httpRuntime />`
  },
  'webconfig-cors-any-origin': {
    titolo: 'Risposte leggibili da qualsiasi sito (CORS)',
    rischio: RISCHIO_CORS,
    rimedio: 'Indica solo il sito che ne ha bisogno, oppure togli la riga se non serve.',
    sbagliato: `<add name="Access-Control-Allow-Origin" value="*" />`,
    corretto: `<add name="Access-Control-Allow-Origin" value="https://app.azienda.example" />`
  },

  // ALTRI LINGUAGGI (altri-linguaggi.yml)

  'js-sqli-user-input': {
    titolo: 'SQL injection',
    rischio: RISCHIO_SQL,
    rimedio: 'Passa il valore come parametro, non unirlo al testo della query.',
    sbagliato: 'db.query(`SELECT * FROM utenti WHERE id = ${req.query.id}`);',
    corretto: `db.query("SELECT * FROM utenti WHERE id = ?", [req.query.id]);`
  },
  'js-ssrf': {
    titolo: 'Il server apre un indirizzo scelto dall\'utente (SSRF)',
    rischio: RISCHIO_SSRF,
    rimedio: RIMEDIO_SSRF,
    sbagliato: `const risposta = await fetch(req.query.url);`,
    corretto: `const servizi = new Map([
  ["meteo", "https://api.meteo.example/oggi"],
  ["news", "https://api.news.example/ultime"]
]);
const url = servizi.get(req.query.servizio);
if (!url) return res.status(400).send("Servizio non previsto");
const risposta = await fetch(url);`
  },
  'php-open-redirect': {
    titolo: 'Redirect verso un indirizzo scelto dall\'utente',
    rischio: RISCHIO_REDIRECT,
    rimedio: RIMEDIO_REDIRECT,
    sbagliato: `header("Location: " . $_GET["url"]);`,
    corretto: `$ammesse = ["/home.php", "/profilo.php"];
$pagina = $_GET["url"] ?? "";
header("Location: " . (in_array($pagina, $ammesse, true) ? $pagina : "/home.php"));
exit;`
  },
  'php-weak-password-hash': {
    titolo: 'Password protette con MD5 o SHA1',
    rischio: 'Se qualcuno ottiene il database, ricava le password in poco tempo.',
    rimedio: 'Usa le funzioni di PHP fatte apposta. Le password già salvate vanno convertite al primo login di ogni utente.',
    sbagliato: `$hash = md5($password);`,
    corretto: `// salvataggio
$hash = password_hash($password, PASSWORD_DEFAULT);
// login
$giusta = password_verify($password, $hash);`
  },
  'java-open-redirect': {
    titolo: 'Redirect verso un indirizzo scelto dall\'utente',
    rischio: RISCHIO_REDIRECT,
    rimedio: RIMEDIO_REDIRECT,
    sbagliato: `response.sendRedirect(request.getParameter("url"));`,
    corretto: `Set<String> ammesse = Set.of("/home", "/profilo");
String pagina = request.getParameter("url");
boolean valida = pagina != null && ammesse.contains(pagina);
response.sendRedirect(valida ? pagina : "/home");`
  }
};

// Gitleaks ha piu' di 200 regole, una per ogni tipo di chiave, ma il consiglio e' lo stesso per tutte
const SCHEDA_SEGRETI: Scheda = {
  titolo: 'Password o chiave scritta nel file',
  rischio: 'Chiunque possa leggere il file può usare quella chiave: entrare in un servizio, leggere dati o far spendere soldi. Se è già in un commit, resta nella cronologia di git anche dopo averla cancellata.',
  rimedio: 'Prima di tutto, se è già stata caricata in git, cambiala: disattiva quella vecchia e creane una nuova. Poi spostala fuori dal codice. Se il file è escluso da git e serve proprio a tenere i segreti, come .env, oppure se è un valore finto, puoi ignorare la segnalazione.',
  sbagliato: `string chiave = "qui-la-chiave-vera";`,
  corretto: `string chiave = Environment.GetEnvironmentVariable("CHIAVE_SERVIZIO");

# se usi un file .env, escludilo da git: nel .gitignore
.env`
};

// La scheda di una regola, oppure undefined se non c'e' (regole standard di Opengrep)
export function schedaDi(regola: string): Scheda | undefined {
  return SCHEDE[regola] ?? (regola.startsWith(PREFISSO_SEGRETI) ? SCHEDA_SEGRETI : undefined);
}
