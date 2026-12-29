#!/usr/bin/env python3
"""
Traduce le pagine ASP.NET WebForms (.aspx, .ascx, .master, .asmx, .ashx) in file .cs
che Opengrep riesce ad analizzare con le regole del registry (p/csharp, p/default, ...).
Usato dallo step 'SAST - Opengrep (pagine WebForms)' di azure-pipelines.yml.

PERCHE': Opengrep sceglie il linguaggio dall'estensione e .aspx non lo riconosce, quindi
il C# scritto dentro le pagine non verrebbe MAI analizzato. Traducendolo in C# valgono
tutte le regole del registry: SQL injection, command injection, path traversal,
deserializzazione, crittografia, XSS, ecc. Non servono regole scritte apposta.

La traduzione imita quello che fa ASP.NET quando compila la pagina:
  <%@ Import Namespace="X" %>            -> using X;
  <script runat="server"> ... </script>  -> membri di una classe C# finta (__AspxPage)
  <% codice %>                           -> codice, dentro un metodo finto (__RenderN)
  <%= espressione %>                     -> Response.Write(espressione);
  <%# espressione %>   (data binding)    -> Response.Write(espressione);
  <%: espressione %>, <%#: espressione %> -> Response.Write(HttpUtility.HtmlEncode(espressione));
  <%-- commento --%>, <%$ ... %>, altre direttive <%@ %>  -> ignorati
  .ashx/.asmx: il codice dopo la direttiva <%@ WebHandler/WebService %>
L'HTML, il CSS e il JavaScript lato client diventano spazio vuoto.

I NUMERI DI RIGA RESTANO GLI STESSI del file originale: un finding alla riga 85 di
LoginToken.aspx.cs corrisponde alla riga 85 di LoginToken.aspx.

Cosa NON copre: le direttive di pagina insicure (ValidateRequest="false", ...): sono
configurazione, non codice, e vanno controllate con regole a parte.

Uso:
  python3 aspx_to_cs.py <cartella_repo> <cartella_output> [--exclude "bin;obj;..."] [--files elenco.txt]
    --exclude  cartelle da saltare, separate da ; (come il parametro excludeDirs della pipeline)
    --files    file di testo con un percorso per riga (relativo alla radice del repo):
               converte SOLO quei file (usato nelle PR per i soli file modificati)
Exit code: 0 sempre; stampa quanti file ha convertito.
"""
import argparse
import re
from pathlib import Path

EXTS = {".aspx", ".ascx", ".master", ".asmx", ".ashx"}
ALWAYS_SKIP = {".git"}

IMPORT_RE = re.compile(r'^\s*Import\s+Namespace\s*=\s*"([^"]+)"\s*$', re.I | re.S)
SCRIPT_OPEN_RE = re.compile(r'<script\b[^>]*\brunat\s*=\s*["\']?server["\']?[^>]*>', re.I)
SCRIPT_CLOSE_RE = re.compile(r'</script\s*>', re.I)
# prossimo elemento interessante: un blocco <script runat=server> oppure un blocco <% ... %>
NEXT_RE = re.compile(r'<script\b[^>]*\brunat\s*=\s*["\']?server["\']?[^>]*>|<%', re.I)
DIRECTIVE_RE = re.compile(r'<%@.*?%>', re.I | re.S)


def is_csharp(text: str) -> bool:
    m = re.search(r'<%@[^%]*Language\s*=\s*"([^"]+)"', text, re.I)
    return m is None or m.group(1).strip().lower() in ("c#", "cs", "csharp")


def blank(s: str) -> str:
    """Sostituisce un pezzo di testo con le sole andate a capo (per non spostare le righe)."""
    return "\n" * s.count("\n")


def write_expr(expr: str, encoded: bool) -> str:
    """Espressione <%= %> / <%# %> / <%: %> -> istruzione C# equivalente. Tiene le andate a capo."""
    nl = blank(expr)
    expr = expr.strip().rstrip(";").strip()
    if not expr:
        return nl
    if encoded:
        expr = f"System.Web.HttpUtility.HtmlEncode({expr})"
    return f"Response.Write({' '.join(expr.split())}); {nl}"


def convert_page(text: str):
    """
    aspx/ascx/master -> (codice C#, True se la pagina conteneva codice server).
    Ogni pezzo dell'output ha lo stesso numero di andate a capo del pezzo originale.
    """
    out = []
    in_class = False    # aperta la classe __AspxPage
    in_method = False   # aperto un metodo __RenderN per il codice inline
    n_method = 0
    has_code = False
    pos = 0

    def open_class():
        nonlocal in_class
        if not in_class:
            out.append("public partial class __AspxPage { ")
            in_class = True

    def open_method():
        nonlocal in_method, n_method
        open_class()
        if not in_method:
            n_method += 1
            out.append(f"void __Render{n_method}() {{ ")
            in_method = True

    def close_method():
        nonlocal in_method
        if in_method:
            out.append(" } ")
            in_method = False

    while True:
        m = NEXT_RE.search(text, pos)
        if not m:
            out.append(blank(text[pos:]))
            break
        out.append(blank(text[pos:m.start()]))

        if m.group(0) != "<%":
            # <script runat="server"> ... </script>: membri della classe (metodi, campi)
            close = SCRIPT_CLOSE_RE.search(text, m.end())
            end_body = close.start() if close else len(text)
            close_method()
            open_class()
            out.append(blank(m.group(0)))
            out.append(text[m.end():end_body])
            if close:
                out.append(blank(close.group(0)))
            pos = close.end() if close else len(text)
            has_code = True
            continue

        # blocco <% ... %>
        if text.startswith("<%--", m.start()):
            end = text.find("--%>", m.end())
            end = len(text) if end < 0 else end + 4
            out.append(blank(text[m.start():end]))
            pos = end
            continue
        end = text.find("%>", m.end())
        if end < 0:
            out.append(blank(text[m.start():]))
            break
        body = text[m.end():end]
        pos = end + 2
        # ASP.NET accetta anche uno spazio prima del simbolo: '<% #Eval(...) %>', '<% =x %>'
        stripped = body.lstrip()
        if stripped[:1] in ("@", "$", "#", ":", "="):
            out.append(blank(body[:len(body) - len(stripped)]))
            body = stripped

        if body.startswith("@"):            # direttiva
            imp = IMPORT_RE.match(body[1:])
            if imp and not in_class:
                out.append(f"using {imp.group(1)}; {blank(body)}")
            else:
                out.append(blank(body))
        elif body.startswith("$"):          # <%$ Resources/ConnectionStrings %>: nessun codice
            out.append(blank(body))
        elif body.startswith("#:"):          # data binding codificato
            open_method(); has_code = True
            out.append(write_expr(body[2:], encoded=True))
        elif body.startswith(":"):           # output codificato
            open_method(); has_code = True
            out.append(write_expr(body[1:], encoded=True))
        elif body.startswith("=") or body.startswith("#"):   # output / data binding NON codificati
            open_method(); has_code = True
            out.append(write_expr(body[1:], encoded=False))
        else:                                # codice inline
            open_method(); has_code = True
            out.append(body + " ")

    close_method()
    if in_class:
        out.append("}")
    return "".join(out) + "\n", has_code


def convert_handler(text: str) -> str:
    """ashx/asmx: dopo la direttiva c'e' C# normale. Svuota solo la direttiva (tenendo le righe)."""
    return DIRECTIVE_RE.sub(lambda m: blank(m.group(0)), text, count=1)


def is_excluded(rel: Path, excl: list) -> bool:
    parts = [p.lower() for p in rel.parts]
    if any(p in ALWAYS_SKIP for p in parts):
        return True
    for d in excl:
        dparts = [p.lower() for p in Path(d).parts]
        for i in range(len(parts) - len(dparts)):
            if parts[i:i + len(dparts)] == dparts:
                return True
    return False


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--exclude", default="")
    ap.add_argument("--files", default="")
    a = ap.parse_args()

    src = Path(a.src).resolve()
    dst = Path(a.dst).resolve()
    excl = [d.strip().strip("/\\") for d in a.exclude.split(";") if d.strip()]

    if a.files:
        names = Path(a.files).read_text(encoding="utf-8-sig").splitlines()
        candidates = [src / n.strip() for n in names if n.strip()]
    else:
        candidates = src.rglob("*")

    count = 0
    for f in candidates:
        if f.suffix.lower() not in EXTS or not f.is_file():
            continue
        rel = f.relative_to(src)
        if is_excluded(rel, excl):
            continue
        text = f.read_text(encoding="utf-8-sig", errors="replace")
        if not is_csharp(text):
            continue
        if f.suffix.lower() in (".ashx", ".asmx"):
            code = convert_handler(text)
            if not code.strip():
                continue  # .asmx che punta solo a un CodeBehind in App_Code: niente codice qui
        else:
            code, has_code = convert_page(text)
            if not has_code:
                continue  # pagina senza codice server
        out = dst / (str(rel) + ".cs")
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(code, encoding="utf-8")
        count += 1
    print(f"Convertiti {count} file WebForms in {dst}")


if __name__ == "__main__":
    main()
