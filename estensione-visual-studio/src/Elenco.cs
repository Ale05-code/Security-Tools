// L'ELENCO DELLE SEGNALAZIONI, raccolte per file e con i colori della gravita'. Sta in due posti, come in VS Code:
//   - il pannello "Security Tools" di lato, con sopra i pulsanti delle azioni
//   - la scheda "Sicurezza" in basso, accanto all'Elenco errori, con i pulsanti in una riga

using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;

namespace SecurityTools
{
    // L'avanzamento di un controllo di piu' file. Quando non ce n'e' nessuno, Titolo e' null
    internal static class Avanzamento
    {
        public static string Titolo { get; private set; }
        public static string Messaggio { get; private set; }
        public static double Percentuale { get; private set; }
        public static event Action Cambiato;

        public static void Segna(string titolo, string messaggio = "", double percentuale = 0)
        {
            Titolo = titolo;
            Messaggio = messaggio;
            Percentuale = percentuale;
            Cambiato?.Invoke();
        }
    }

    internal sealed class Elenco : DockPanel
    {
        private static Controllore Controllore => Stato.Controllore;

        private readonly TextBlock _titolo = Grafica.Scritta("Segnalazioni");
        private readonly TextBlock _numero = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly Border _bollino;
        private readonly TextBlock _nascoste = Grafica.Scritta("", EnvironmentColors.SystemGrayTextBrushKey);
        private readonly StackPanel _avanzamento = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
        private readonly TextBlock _testoAvanzamento = Grafica.Scritta("");
        private readonly ProgressBar _barra = Grafica.Avanzamento();
        private readonly FrameworkElement _vuoto;
        private readonly ElencoRighe _righe = new ElencoRighe();
        private bool _daDisegnare;

        public Elenco(bool laterale)
        {
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            ImageThemingUtilities.SetThemeScrollBars(this, true);
            Grafica.SfondoIcone(this);

            // Il bollino col numero, come quello sull'icona di VS Code
            _titolo.FontWeight = FontWeights.SemiBold;
            _nascoste.Margin = new Thickness(8, 0, 0, 0);
            _numero.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.StatusBarDefaultTextBrushKey);
            _bollino = new Border
            {
                Child = _numero, CornerRadius = new CornerRadius(8), MinWidth = 18, Padding = new Thickness(5, 0, 5, 1),
                Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            _bollino.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.StatusBarDefaultBrushKey);
            var intestazione = new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(8, 4, 8, 4), Children = { _titolo, _bollino, _nascoste }
            };

            // PASSO 1 - In alto: il logo e le azioni, oppure una riga di pulsanti
            if (laterale)
            {
                InAlto(Intestazione());
                InAlto(Azioni());
                InAlto(intestazione);
            }
            else
            {
                var riga = new DockPanel();
                var pulsanti = Pulsanti();
                SetDock(pulsanti, Dock.Right);
                riga.Children.Add(pulsanti);
                riga.Children.Add(intestazione);
                InAlto(riga);
            }

            // PASSO 2 - L'avanzamento, che si vede solo durante il controllo di piu' file
            var ferma = Grafica.Pulsante(KnownMonikers.Cancel, "Ferma", "Ferma il controllo", () => Controllore?.Ferma());
            ferma.HorizontalAlignment = HorizontalAlignment.Left;
            _avanzamento.Children.Add(_testoAvanzamento);
            _avanzamento.Children.Add(_barra);
            _avanzamento.Children.Add(ferma);
            InAlto(_avanzamento);

            // PASSO 3 - L'elenco, oppure la scritta quando non c'e' niente
            _vuoto = Vuoto(laterale);
            InAlto(_vuoto);
            Children.Add(_righe);

            // I due pannelli si accendono e spengono: si ascolta solo mentre si vedono
            Loaded += (chi, evento) =>
            {
                Stato.Archivio.Cambiato -= Prenota;
                Stato.Archivio.Cambiato += Prenota;
                Avanzamento.Cambiato -= DisegnaAvanzamento;
                Avanzamento.Cambiato += DisegnaAvanzamento;
                Disegna();
                DisegnaAvanzamento();
            };
            Unloaded += (chi, evento) =>
            {
                Stato.Archivio.Cambiato -= Prenota;
                Avanzamento.Cambiato -= DisegnaAvanzamento;
            };
        }

        private void InAlto(UIElement pezzo)
        {
            SetDock(pezzo, Dock.Top);
            Children.Add(pezzo);
        }

        private static UIElement Intestazione()
        {
            var titolo = Grafica.Scritta("Security Tools");
            titolo.FontSize = 14;
            titolo.FontWeight = FontWeights.SemiBold;
            titolo.Margin = new Thickness(8, 0, 0, 0);
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(8, 8, 8, 4), Children = { Grafica.Logo(20), titolo }
            };
        }

        // I PULSANTI nel pannello di lato: gli stessi comandi del menu Estensioni > Security Tools
        private static UIElement Azioni()
        {
            var elenco = new StackPanel { Margin = new Thickness(4, 0, 4, 8) };
            void Aggiungi(Microsoft.VisualStudio.Imaging.Interop.ImageMoniker icona, string testo, string spiegazione, Action fai)
            {
                var pulsante = Grafica.Pulsante(icona, testo, spiegazione, fai);
                pulsante.Padding = new Thickness(6, 3, 6, 3);
                elenco.Children.Add(pulsante);
            }
            Aggiungi(KnownMonikers.Run, "Controlla il file aperto", "Controlla adesso il file che stai guardando", () => Controllore?.ControllaFileAperto());
            Aggiungi(KnownMonikers.CompareFiles, "Controlla i file modificati", "Controlla i file cambiati dall'ultimo commit", () => Controllore?.ControllaModificati());
            Aggiungi(KnownMonikers.FolderOpened, "Controlla tutta la soluzione", "Controlla tutto il progetto aperto: può richiedere alcuni minuti", () => Controllore?.ControllaSoluzione());
            Aggiungi(KnownMonikers.Filter, "Scegli quali mostrare", "Tutte, rosse e gialle, oppure solo rosse", () => Menu(Comandi.ContestoFiltro));
            Aggiungi(KnownMonikers.ClearWindowContent, "Cancella le segnalazioni", "Svuota l'elenco e ferma i controlli in corso", () => Controllore?.CancellaSegnalazioni());
            Aggiungi(KnownMonikers.Visible, "Ripristina quelle ignorate", "Fa tornare le segnalazioni nascoste con \"ignora\"", () => Controllore?.RipristinaIgnorate());
            Aggiungi(KnownMonikers.Settings, "Verifica l'installazione", "Controlla che Opengrep, Gitleaks e Python funzionino", () => Controllore?.VerificaInstallazione());
            Aggiungi(KnownMonikers.Output, "Mostra il registro", "Dettagli dei controlli ed errori", () => Controllore?.MostraRegistro());
            return elenco;
        }

        // Gli stessi, piu' piccoli, nella scheda in basso
        private static UIElement Pulsanti()
        {
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    Grafica.Pulsante(KnownMonikers.CompareFiles, null, "Controlla i file modificati (git)", () => Controllore?.ControllaModificati()),
                    Grafica.Pulsante(KnownMonikers.FolderOpened, null, "Controlla tutta la soluzione", () => Controllore?.ControllaSoluzione()),
                    Grafica.Pulsante(KnownMonikers.Filter, null, "Scegli quali segnalazioni mostrare", () => Menu(Comandi.ContestoFiltro)),
                    Grafica.Pulsante(KnownMonikers.ClearWindowContent, null, "Cancella le segnalazioni", () => Controllore?.CancellaSegnalazioni()),
                    Grafica.Pulsante(KnownMonikers.Settings, null, "Altro", () => Menu(Comandi.ContestoAltro))
                }
            };
        }

        // Quello che si legge quando non c'e' niente da mostrare
        private static FrameworkElement Vuoto(bool laterale)
        {
            var testo = Grafica.Scritta("");
            testo.TextTrimming = TextTrimming.None;
            testo.TextWrapping = TextWrapping.Wrap;
            testo.Margin = new Thickness(8, 4, 8, 8);
            testo.Inlines.Add("Nessuna segnalazione da mostrare.");
            testo.Inlines.Add(new LineBreak());
            testo.Inlines.Add("Il controllo parte da solo quando salvi un file, oppure" + (laterale ? " usa i pulsanti qui sopra." : ":"));
            if (laterale)
            {
                return testo;
            }
            foreach (var (nome, fai) in new (string, Action)[]
            {
                ("Controlla il file aperto", () => Controllore?.ControllaFileAperto()),
                ("Controlla i file modificati", () => Controllore?.ControllaModificati()),
                ("Controlla tutta la soluzione", () => Controllore?.ControllaSoluzione())
            })
            {
                var link = new Hyperlink(new Run(nome));
                link.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
                link.Click += (chi, evento) => fai();
                testo.Inlines.Add(new LineBreak());
                testo.Inlines.Add(link);
            }
            return testo;
        }

        // Apre un menu dichiarato in Comandi.vsct, dove sta il mouse
        public static void Menu(int numero)
        {
            Microsoft.VisualStudio.Shell.ThreadHelper.ThrowIfNotOnUIThread();
            var punto = System.Windows.Forms.Cursor.Position;
            Controllore?.Menu.ShowContextMenu(new CommandID(Comandi.Gruppo, numero), punto.X, punto.Y);
        }


        // DISEGNARE

        // Un controllo di tanti file cambia l'archivio molte volte di fila: si ridisegna una volta sola, alla fine
        private void Prenota()
        {
            if (_daDisegnare)
            {
                return;
            }
            _daDisegnare = true;
#pragma warning disable VSTHRD001, VSTHRD110    // e' solo un disegno da fare appena possibile: non c'e' niente da aspettare
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Disegna));
#pragma warning restore VSTHRD001, VSTHRD110
        }

        private void Disegna()
        {
            _daDisegnare = false;
            var file = Stato.Archivio.FileConSegnalazioni();
            var totale = file.Sum(voce => voce.Segnalazioni.Count);
            _numero.Text = totale.ToString();
            _bollino.Visibility = totale > 0 ? Visibility.Visible : Visibility.Collapsed;
            _nascoste.Text = Archivio.TestoNascoste(Stato.Archivio.QuanteNascoste());
            _vuoto.Visibility = totale == 0 ? Visibility.Visible : Visibility.Collapsed;
            _righe.Riempi(file);
        }

        private void DisegnaAvanzamento()
        {
            _avanzamento.Visibility = Avanzamento.Titolo != null ? Visibility.Visible : Visibility.Collapsed;
            _testoAvanzamento.Text = $"Controllo sicurezza: {Avanzamento.Titolo}  {Avanzamento.Messaggio}";
            _barra.Value = Avanzamento.Percentuale;
        }
    }

    // Una riga: un file (con sotto le sue segnalazioni) oppure una segnalazione
    internal sealed class Voce
    {
        public string Percorso;
        public int Quante;
        public Segnalazione Segnalazione;    // null = la riga e' un file
    }

    // L'elenco vero e proprio. Le righe si creano solo quando si vedono, quindi va bene anche con centinaia di segnalazioni
    internal sealed class ElencoRighe : ListBox
    {
        // I file richiusi dall'utente: restano chiusi anche quando l'elenco si ridisegna
        private readonly HashSet<string> _chiusi = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<(string Percorso, List<Segnalazione> Segnalazioni)> _file = new List<(string, List<Segnalazione>)>();

        public ElencoRighe()
        {
            Background = Brushes.Transparent;
            BorderThickness = new Thickness(0);
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
            var stile = new Style(typeof(ListBoxItem));
            stile.Setters.Add(new Setter(TemplateProperty, Grafica.Modello(typeof(ListBoxItem), IsMouseOverProperty, ListBoxItem.IsSelectedProperty)));
            stile.Setters.Add(new Setter(PaddingProperty, new Thickness(4, 1, 4, 1)));
            stile.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            ItemContainerStyle = stile;
        }

        public void Riempi(List<(string Percorso, List<Segnalazione> Segnalazioni)> file)
        {
            _file = file;
            var scelta = SelectedItem as Voce;
            var righe = new List<Voce>();
            foreach (var (percorso, segnalazioni) in file)
            {
                righe.Add(new Voce { Percorso = percorso, Quante = segnalazioni.Count });
                if (!_chiusi.Contains(percorso))
                {
                    righe.AddRange(segnalazioni.Select(voce => new Voce { Percorso = percorso, Segnalazione = voce }));
                }
            }
            ItemsSource = righe;
            // La riga scelta resta scelta
            SelectedItem = scelta == null ? null
                : righe.FirstOrDefault(voce => voce.Percorso == scelta.Percorso && voce.Segnalazione == scelta.Segnalazione);
        }

        protected override void PrepareContainerForItemOverride(DependencyObject riga, object voce)
        {
            base.PrepareContainerForItemOverride(riga, voce);
            var contenitore = (ListBoxItem)riga;
            contenitore.Content = Contenuto((Voce)voce, contenitore);
        }

        // COME SI PRESENTA UNA RIGA. I pulsantini a destra si vedono solo passandoci sopra
        private FrameworkElement Contenuto(Voce voce, ListBoxItem contenitore)
        {
            var riga = new DockPanel { Background = Brushes.Transparent };
            var pulsanti = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Hidden };
            DockPanel.SetDock(pulsanti, Dock.Right);
            riga.Children.Add(pulsanti);
            contenitore.MouseEnter += (chi, evento) => pulsanti.Visibility = Visibility.Visible;
            contenitore.MouseLeave += (chi, evento) => pulsanti.Visibility = Visibility.Hidden;

            void ASinistra(FrameworkElement pezzo, double margine)
            {
                pezzo.Margin = new Thickness(margine, 0, 0, 0);
                DockPanel.SetDock(pezzo, Dock.Left);
                riga.Children.Add(pezzo);
            }

            string descrizione;
            if (voce.Segnalazione == null)
            {
                // Un file: freccia, icona, nome, numero di segnalazioni e cartella
                var cartella = Path.GetDirectoryName(Stato.Archivio.Relativo(voce.Percorso));
                ASinistra(Grafica.Immagine(_chiusi.Contains(voce.Percorso) ? KnownMonikers.GlyphRight : KnownMonikers.GlyphDown), 0);
                ASinistra(Grafica.Immagine(IconaFile(voce.Percorso)), 2);
                ASinistra(Grafica.Scritta(Path.GetFileName(voce.Percorso)), 4);
                descrizione = voce.Quante + (string.IsNullOrEmpty(cartella) ? "" : "  " + cartella);
                contenitore.ToolTip = voce.Percorso;
                pulsanti.Children.Add(Grafica.Pulsante(KnownMonikers.Refresh, null, "Controlla questo file",
                    () => Stato.Controllore?.ControllaFile(voce.Percorso)));
            }
            else
            {
                // Una segnalazione: icona colorata, riga e nome del problema
                var problema = voce.Segnalazione.Problema;
                var messaggio = Regex.Replace(problema.Messaggio, @"\s+", " ");
                var titolo = Schede.Di(problema.Regola)?.Titolo;
                ASinistra(Grafica.Immagine(Grafica.Icona(problema.Gravita)), 22);
                ASinistra(Grafica.Scritta($"Riga {problema.Riga}: {titolo ?? messaggio}"), 4);
                descrizione = titolo != null ? messaggio : problema.Regola;
                contenitore.ToolTip = new TextBlock
                {
                    Text = $"{problema.Messaggio}\n\nRegola: {problema.Regola}", TextWrapping = TextWrapping.Wrap, MaxWidth = 600
                };
                pulsanti.Children.Add(Grafica.Pulsante(KnownMonikers.StatusHelp, null, "Come si corregge",
                    () => Stato.Controllore?.ComeSiCorregge(voce.Segnalazione)));
                pulsanti.Children.Add(Grafica.Pulsante(KnownMonikers.CloakOrHide, null, "Ignora questa segnalazione",
                    () => Stato.Controllore?.Ignora(voce.Segnalazione)));
            }
            var grigia = Grafica.Scritta(descrizione, EnvironmentColors.SystemGrayTextBrushKey);
            grigia.Margin = new Thickness(8, 0, 4, 0);
            riga.Children.Add(grigia);

            // Con un clic l'editor salta in quel punto, oppure il file si apre e si chiude nell'elenco
            riga.MouseLeftButtonUp += (chi, evento) => Apri(voce);
            contenitore.PreviewMouseRightButtonDown += (chi, evento) => contenitore.IsSelected = true;
            contenitore.MouseRightButtonUp += (chi, evento) =>
            {
                evento.Handled = true;
                MenuDi(voce);
            };
            return riga;
        }

        private static Microsoft.VisualStudio.Imaging.Interop.ImageMoniker IconaFile(string percorso)
        {
            switch (Controllo.TipoDi(percorso))
            {
                case ".cs": return KnownMonikers.CSFileNode;
                case ".aspx": case ".ascx": case ".master": return KnownMonikers.ASPFile;
                case ".js": return KnownMonikers.JSScript;
                case ".config": return KnownMonikers.ConfigurationFile;
                default: return KnownMonikers.Document;
            }
        }

        private static void MenuDi(Voce voce)
        {
            if (Stato.Controllore == null)
            {
                return;
            }
            Stato.Controllore.Scelta = voce;
            Elenco.Menu(voce.Segnalazione == null ? Comandi.ContestoFile : Comandi.ContestoSegnalazione);
        }

        private void Apri(Voce voce)
        {
            if (voce.Segnalazione != null)
            {
                Stato.Controllore?.VaiA(voce.Segnalazione);
                return;
            }
            if (!_chiusi.Remove(voce.Percorso))
            {
                _chiusi.Add(voce.Percorso);
            }
            Riempi(_file);
        }

        // Da tastiera: Invio apre, il tasto menu mostra le azioni
        protected override void OnKeyDown(KeyEventArgs evento)
        {
            if (SelectedItem is Voce voce && (evento.Key == Key.Enter || evento.Key == Key.Apps))
            {
                evento.Handled = true;
                if (evento.Key == Key.Enter)
                {
                    Apri(voce);
                }
                else
                {
                    MenuDi(voce);
                }
                return;
            }
            base.OnKeyDown(evento);
        }
    }
}
