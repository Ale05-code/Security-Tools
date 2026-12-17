// IL RIQUADRO DELLE SPIEGAZIONI: mostra "Come si corregge" e la guida all'installazione.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;

namespace SecurityTools
{
    internal sealed class Dettagli : FlowDocumentScrollViewer
    {
        private static readonly Dictionary<Gravita, (Color Scuro, Color Chiaro, string Consiglio)> Livelli =
            new Dictionary<Gravita, (Color, Color, string)>
            {
                [Gravita.ERROR] = (Color.FromRgb(0xF1, 0x4C, 0x4C), Color.FromRgb(0xE5, 0x14, 0x00), "Da guardare subito"),
                [Gravita.WARNING] = (Color.FromRgb(0xCC, 0xA7, 0x00), Color.FromRgb(0x9A, 0x67, 0x00), "Da controllare"),
                [Gravita.INFO] = (Color.FromRgb(0x37, 0x94, 0xFF), Color.FromRgb(0x1A, 0x5F, 0xB4), "Da verificare a mano, spesso è innocuo")
            };
        private static readonly Color Verde = Color.FromRgb(0x3F, 0xA3, 0x4D);

        // L'ultima cosa mostrata: si ridisegna se cambia il tema, da chiaro a scuro
        private Action _ultima;

        public Dettagli()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            ImageThemingUtilities.SetThemeScrollBars(this, true);
            Loaded += (chi, evento) => VSColorTheme.ThemeChanged += TemaCambiato;
            Unloaded += (chi, evento) => VSColorTheme.ThemeChanged -= TemaCambiato;
            _ultima = () => Pagina(Nota("Clicca la lampadina accanto a una riga sottolineata e scegli \"come si corregge\"."));
            _ultima();
        }

        private void TemaCambiato(ThemeChangedEventArgs evento) => _ultima();

        // "Come si corregge" di una segnalazione
        public void MostraProblema(Problema problema)
        {
            _ultima = () =>
            {
                var scheda = Schede.Di(problema.Regola);
                var (scuro, chiaro, consiglio) = Livelli[problema.Gravita];
                var colore = TemaScuro() ? scuro : chiaro;
                var pezzi = new List<Block>
                {
                    Titolo(scheda?.Titolo ?? problema.Regola, 20, 12),
                    new Paragraph(new Run(consiglio)) { FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(colore), Margin = new Thickness(0, 0, 0, 6) },
                    Testo(problema.Messaggio)
                };
                if (scheda != null)
                {
                    pezzi.AddRange(new Block[]
                    {
                        Titolo("Cosa può succedere", 15, 18), Testo(scheda.Rischio),
                        Titolo("Come si corregge", 15, 18), Testo(scheda.Rimedio),
                        Titolo("Da evitare", 12, 12), Codice(scheda.Sbagliato, TemaScuro() ? Livelli[Gravita.ERROR].Scuro : Livelli[Gravita.ERROR].Chiaro),
                        Titolo("Corretto", 12, 12), Codice(scheda.Corretto, Verde),
                        Nota("È un esempio: nomi e valori vanno adattati al tuo codice. Dopo la modifica prova la pagina.")
                    });
                }
                else
                {
                    pezzi.Add(Nota("È una regola standard di Semgrep: la spiegazione è in inglese e non c'è un esempio nostro."));
                }
                pezzi.AddRange(Approfondimenti(problema));
                pezzi.Add(Nota("Regola: " + problema.Regola));
                Pagina(pezzi.ToArray());
            };
            _ultima();
        }

        // I link in fondo: la pagina ufficiale del tipo di problema (CWE) e quelle indicate dalla regola
        private static IEnumerable<Block> Approfondimenti(Problema problema)
        {
            var link = problema.Cwe.Select(voce => (Testo: voce, Numero: Regex.Match(voce, @"CWE-(\d+)", RegexOptions.IgnoreCase).Groups[1].Value))
                .Where(voce => voce.Numero.Length > 0)
                .Select(voce => (voce.Testo, Indirizzo: $"https://cwe.mitre.org/data/definitions/{voce.Numero}.html"))
                .Concat(problema.Link.Where(voce => voce.StartsWith("https://")).Select(voce => (Testo: voce, Indirizzo: voce)))
                .ToList();
            if (link.Count == 0)
            {
                yield break;
            }
            yield return Titolo("Per approfondire (in inglese)", 15, 18);
            var elenco = new List { Margin = new Thickness(0), Padding = new Thickness(20, 0, 0, 0) };
            link.ForEach(voce => elenco.ListItems.Add(new ListItem(new Paragraph(Link(voce.Testo, voce.Indirizzo)))));
            yield return elenco;
        }

        // La guida per chi non ha ancora Semgrep, Gitleaks o Python
        public void MostraInstallazione()
        {
            _ultima = () => Pagina(
                Titolo("Cosa serve sul PC", 20, 12),
                Testo("L'estensione usa tre programmi gratuiti: Semgrep, che cerca le vulnerabilità, Gitleaks, che cerca password e chiavi, "
                    + "e Python 3, che serve a Semgrep e alle pagine .aspx."),
                new Paragraph(new Run("1. Installa Python 3 da ")) { Margin = new Thickness(0, 8, 0, 4), Inlines = { Link("python.org", "https://www.python.org/downloads/"), new Run(". Nella prima schermata spunta Add Python to PATH.") } },
                Testo("2. Apri un terminale nuovo e installa Semgrep:"), Codice("pip install semgrep", null),
                Testo("3. Installa Gitleaks:"), Codice("winget install Gitleaks.Gitleaks", null),
                Testo("4. Controlla che funzionino:"), Codice("python --version\nsemgrep --version\ngitleaks version", null),
                Testo("5. Crea un account gratuito di Semgrep e fai il login. Senza, Semgrep trova meno vulnerabilità:"), Codice("semgrep login", null),
                Testo("6. Torna qui e usa Estensioni > Security Tools > Verifica l'installazione."),
                Titolo("Non li trova ancora?", 15, 18),
                Testo("Chiudi e riapri Visual Studio. Se non basta scrivi il percorso completo in Strumenti > Opzioni > Security Tools, "
                    + "nella parte Programmi. Per scoprirlo, nel terminale:"),
                Codice("where.exe semgrep\nwhere.exe gitleaks\nwhere.exe python", null));
            _ultima();
        }


        // PEZZI DELLA PAGINA

        private void Pagina(params Block[] pezzi)
        {
            var pagina = new FlowDocument
            {
                PagePadding = new Thickness(20, 4, 20, 24), FontFamily = new FontFamily("Segoe UI"), FontSize = 13, TextAlignment = TextAlignment.Left
            };
            pagina.SetResourceReference(FlowDocument.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            pagina.Blocks.AddRange(pezzi);
            Document = pagina;
        }

        private static bool TemaScuro() => VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey).GetBrightness() < 0.5;

        private static Paragraph Titolo(string testo, double grandezza, double sopra)
        {
            return new Paragraph(new Run(testo)) { FontSize = grandezza, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, sopra, 0, 4) };
        }

        private static Paragraph Testo(string testo) => new Paragraph(new Run(testo)) { Margin = new Thickness(0, 4, 0, 4) };

        private static Paragraph Nota(string testo)
        {
            var nota = new Paragraph(new Run(testo)) { FontSize = 12, Margin = new Thickness(0, 10, 0, 4) };
            nota.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.SystemGrayTextBrushKey);
            return nota;
        }

        // Un pezzo di codice, con la riga colorata a sinistra: rossa se e' da evitare, verde se e' corretto
        private static Paragraph Codice(string testo, Color? colore)
        {
            var codice = new Paragraph(new Run(testo))
            {
                FontFamily = new FontFamily("Consolas"), Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 2, 0, 6), BorderThickness = new Thickness(3, 0, 0, 0)
            };
            codice.SetResourceReference(TextElement.BackgroundProperty, EnvironmentColors.ToolboxContentBrushKey);
            if (colore.HasValue)
            {
                codice.BorderBrush = new SolidColorBrush(colore.Value);
            }
            else
            {
                codice.SetResourceReference(Block.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            }
            return codice;
        }

        // Si apre nel browser. Gli indirizzi sono solo https: quelli scritti nelle regole passano dal controllo qui sopra
        private static Hyperlink Link(string testo, string indirizzo)
        {
            var link = new Hyperlink(new Run(testo)) { ToolTip = indirizzo };
            link.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            link.Click += (chi, evento) => Process.Start(new ProcessStartInfo(indirizzo) { UseShellExecute = true })?.Dispose();
            return link;
        }
    }
}
