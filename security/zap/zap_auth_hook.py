"""
Hook di OWASP ZAP: aggiunge gli header di autenticazione a OGNI richiesta della scansione.

COSA FA (e cosa NON fa) QUESTO SCRIPT
-------------------------------------
NON va mai lanciato a mano: lo esegue ZAP da solo, appena si avvia, perche' lo step
'DAST - OWASP ZAP' di azure-pipelines.yml avvia ZAP con l'opzione --hook=<questo file>.

Perche' ZAP mandi i token servono tre passaggi, fatti da tre "attori" diversi:

  1. PROCURARE IL TOKEN          -> NON lo fa questo script: lo fai a mano
       Copi i token nelle variabili segrete di Azure DevOps:
       - JWT            -> ZAP_BEARER_TOKEN
       - token semplice -> ZAP_HEADER_TOKEN
       Quando il JWT scade va aggiornato nella variabile.

  2. PORTARE IL TOKEN FINO A ZAP -> NON lo fa questo script, lo fa la PIPELINE
       Legge i token e li passa al container Docker di ZAP come variabili d'ambiente.

  3. FAR USARE IL TOKEN A ZAP    -> lo fa QUESTO SCRIPT
       Dentro ZAP legge le variabili d'ambiente e configura ZAP perche' aggiunga
       'Authorization: Bearer ...' e 'Token: ...' a ogni richiesta. E' quello che
       nell'interfaccia di ZAP si fa a mano aggiungendo gli header.

PERCHE' SERVE: le API accettano due metodi di autenticazione (vedi 'Authorize' nello Swagger):
  - header 'Authorization: Bearer <jwt>'   -> alcuni endpoint
  - header 'Token: <token semplice>'        -> altri endpoint
Le variabili ZAP_AUTH_HEADER* di ZAP ne gestiscono UNO solo: qui si usano le regole
"Replacer" di ZAP, una per header, cosi' vengono mandati entrambi.

VARIABILI D'AMBIENTE LETTE (i valori non vengono mai stampati):
  ZAP_BEARER_TOKEN   JWT, con o senza 'Bearer ' davanti (se manca viene aggiunto)
  ZAP_HEADER_TOKEN   token semplice per l'header 'Token'
  ZAP_AUTH_URL_REGEX (facoltativa) regex degli URL a cui mandare gli header, es. https://api-test\\.miosito\\.it/.*
                     Senza, gli header vanno a tutte le richieste della scansione.
Se una variabile e' vuota quella regola non viene aggiunta.
"""
import os


def _add_header_rule(zap, description, header, value, url_regex):
    args = dict(description=description, enabled="true", matchtype="REQ_HEADER",
                matchregex="false", matchstring=header, replacement=value)
    if url_regex:
        try:
            zap.replacer.add_rule(url=url_regex, **args)
            return
        except TypeError:
            print(f"[zap_auth_hook] Questa versione di ZAP non filtra per URL: header '{header}' mandato a tutte le richieste.")
    zap.replacer.add_rule(**args)


def zap_started(zap, target):
    url_regex = os.environ.get("ZAP_AUTH_URL_REGEX", "").strip()

    bearer = os.environ.get("ZAP_BEARER_TOKEN", "").strip()
    if bearer:
        if not bearer.lower().startswith("bearer "):
            bearer = "Bearer " + bearer
        _add_header_rule(zap, "auth-bearer", "Authorization", bearer, url_regex)
        print("[zap_auth_hook] Header 'Authorization' (Bearer) aggiunto.")

    token = os.environ.get("ZAP_HEADER_TOKEN", "").strip()
    if token:
        _add_header_rule(zap, "auth-token", "Token", token, url_regex)
        print("[zap_auth_hook] Header 'Token' aggiunto.")

    if not bearer and not token:
        print("[zap_auth_hook] Nessun token impostato: scansione SENZA autenticazione.")
