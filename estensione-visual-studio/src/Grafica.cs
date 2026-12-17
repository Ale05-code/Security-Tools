// PEZZI DI GRAFICA usati da piu' pannelli: icone, pulsanti e stili. I colori sono sempre quelli del tema
// di Visual Studio, quindi va bene sia chiaro sia scuro.

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;

namespace SecurityTools
{
    internal static class Grafica
    {
        // Icona e colore per ogni gravita': le stesse dell'Elenco errori
        public static ImageMoniker Icona(Gravita gravita)
        {
            return gravita == Gravita.ERROR ? KnownMonikers.StatusError
                : gravita == Gravita.WARNING ? KnownMonikers.StatusWarning : KnownMonikers.StatusInformation;
        }

        // Le icone di Visual Studio si adattano da sole allo sfondo, chiaro o scuro, se sanno che colore ha
        public static void SfondoIcone(FrameworkElement pannello)
        {
            pannello.SetResourceReference(ImageThemingUtilities.ImageBackgroundColorProperty, EnvironmentColors.ToolWindowBackgroundColorKey);
        }

        public static CrispImage Immagine(ImageMoniker icona)
        {
            return new CrispImage { Moniker = icona, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        }

        // Il logo, lo stesso disegno di estensione-vs-code/immagini/barra-laterale.svg
        public static FrameworkElement Logo(double lato)
        {
            var disegno = new Path
            {
                Data = Geometry.Parse("M14 2 7 9H22C22 15.15 19 19.8 13.25 23V16H15L18 13H7.5a5.5 5.5 0 0 1 0-11Z"
                    + "M17.25 2H22L18 6H13.25Z M10.75 16V23C7.5 21.1 5.2 18.75 3.75 16Z"),
                Stretch = Stretch.Uniform, Width = lato, Height = lato, VerticalAlignment = VerticalAlignment.Center
            };
            disegno.SetResourceReference(Shape.FillProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return disegno;
        }

        public static TextBlock Scritta(string testo, object colore = null)
        {
            var scritta = new TextBlock { Text = testo, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            scritta.SetResourceReference(TextBlock.ForegroundProperty, colore ?? EnvironmentColors.ToolWindowTextBrushKey);
            return scritta;
        }

        // Un pulsante senza bordo: icona, testo se c'e', e spiegazione che compare passandoci sopra
        public static Button Pulsante(ImageMoniker icona, string testo, string spiegazione, Action fai)
        {
            var contenuto = new StackPanel { Orientation = Orientation.Horizontal, Children = { Immagine(icona) } };
            if (testo != null)
            {
                var scritta = Scritta(testo);
                scritta.Margin = new Thickness(6, 0, 0, 0);
                contenuto.Children.Add(scritta);
            }
            return Pulsante(contenuto, testo ?? spiegazione, spiegazione, fai);
        }

        public static Button Pulsante(object contenuto, string nome, string spiegazione, Action fai)
        {
            var pulsante = new Button
            {
                Content = contenuto, ToolTip = spiegazione, Padding = new Thickness(4, 2, 4, 2),
                HorizontalContentAlignment = HorizontalAlignment.Left, Template = Modello(typeof(Button), UIElement.IsMouseOverProperty, null)
            };
            AutomationProperties.SetName(pulsante, nome);    // lo leggono i programmi per chi non vede lo schermo
            pulsante.Click += (chi, evento) =>
            {
                evento.Handled = true;
                fai();
            };
            return pulsante;
        }

        // Aspetto di pulsanti e righe dell'elenco: sfondo che cambia col mouse e, per le righe, con la selezione
        public static ControlTemplate Modello(Type tipo, DependencyProperty colMouse, DependencyProperty selezionato)
        {
            var bordo = new FrameworkElementFactory(typeof(Border), "bordo");
            bordo.SetValue(Border.BackgroundProperty, Brushes.Transparent);    // trasparente ma cliccabile ovunque
            bordo.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bordo.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            bordo.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var contenuto = new FrameworkElementFactory(typeof(ContentPresenter));
            contenuto.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            contenuto.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            bordo.AppendChild(contenuto);

            var modello = new ControlTemplate(tipo) { VisualTree = bordo };
            modello.Triggers.Add(Quando(colMouse, Border.BackgroundProperty, EnvironmentColors.CommandBarMouseOverBackgroundGradientBrushKey));
            if (selezionato != null)
            {
                modello.Triggers.Add(Quando(selezionato, Border.BackgroundProperty, TreeViewColors.SelectedItemInactiveBrushKey));
            }
            modello.Triggers.Add(Quando(UIElement.IsKeyboardFocusedProperty, Border.BorderBrushProperty, EnvironmentColors.SystemHighlightBrushKey));
            modello.Seal();
            return modello;
        }

        private static Trigger Quando(DependencyProperty condizione, DependencyProperty cosa, object colore)
        {
            var regola = new Trigger { Property = condizione, Value = true };
            regola.Setters.Add(new Setter(cosa, new DynamicResourceExtension(colore), "bordo"));
            return regola;
        }

        // Una barra di avanzamento sottile
        public static ProgressBar Avanzamento()
        {
            var barra = new ProgressBar { Height = 4, BorderThickness = new Thickness(0), Margin = new Thickness(0, 4, 0, 0) };
            barra.SetResourceReference(Control.ForegroundProperty, ProgressBarColors.IndicatorFillBrushKey);
            barra.SetResourceReference(Control.BackgroundProperty, ProgressBarColors.BackgroundBrushKey);
            return barra;
        }
    }
}
