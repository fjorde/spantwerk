using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VakwerkFBD.Core.Learning;

namespace VakwerkFBD.App;

/// <summary>Learn > FAQ: frequently asked questions by topic, with a search box. Click a question to open its answer.</summary>
public class FaqWindow : Window
{
    readonly StackPanel _lijst = new();
    readonly TextBlock _geen = new() { Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };

    public FaqWindow(Window owner)
    {
        bool nl = Lang.Dutch;
        Owner = owner;
        Title = nl ? "Veelgestelde vragen" : "Frequently asked questions";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 680;
        Height = 640;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        var kop = new StackPanel { Margin = new Thickness(24, 18, 24, 10) };
        kop.Children.Add(new TextBlock { Text = Title, FontSize = 20, FontWeight = FontWeights.SemiBold });
        kop.Children.Add(new TextBlock
        {
            Text = nl ? "Zoek op een woord, of klik op een vraag om het antwoord te zien." : "Search for a word, or click a question to see the answer.",
            Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 2, 0, 10), TextWrapping = TextWrapping.Wrap,
        });
        var zoek = new TextBox { Padding = new Thickness(8, 5, 8, 5), FontSize = 14 };
        zoek.TextChanged += (_, _) => Vul(zoek.Text, nl);
        kop.Children.Add(zoek);
        _geen.Text = nl ? "Geen vraag gevonden. Probeer een ander woord." : "No question found. Try another word.";

        var dock = new DockPanel();
        DockPanel.SetDock(kop, Dock.Top);
        dock.Children.Add(kop);
        var inhoud = new StackPanel { Margin = new Thickness(24, 0, 24, 20) };
        inhoud.Children.Add(_lijst);
        inhoud.Children.Add(_geen);
        dock.Children.Add(new ScrollViewer { Content = inhoud, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = dock;
        Vul("", nl);
        Loaded += (_, _) => zoek.Focus();
    }

    void Vul(string zoek, bool nl)
    {
        _lijst.Children.Clear();
        var gevonden = Faq.Search(zoek, nl).ToList();
        _geen.Visibility = gevonden.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var groep in gevonden.GroupBy(i => i.TopicIn(nl)))
        {
            _lijst.Children.Add(new TextBlock { Text = groep.Key, FontWeight = FontWeights.SemiBold, Foreground = Stijl.Accent, Margin = new Thickness(0, 12, 0, 4) });
            foreach (var item in groep)
            {
                var antwoord = new TextBlock { Text = item.AnswerIn(nl), TextWrapping = TextWrapping.Wrap, Foreground = Kleuren.Tekst, Margin = new Thickness(22, 2, 4, 8) };
                var vraag = new Expander
                {
                    Header = new TextBlock { Text = item.QuestionIn(nl), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Medium },
                    Content = antwoord,
                    IsExpanded = !string.IsNullOrWhiteSpace(zoek) && gevonden.Count <= 3,
                    Padding = new Thickness(4, 4, 4, 0),
                };
                _lijst.Children.Add(Stijl.Kaart(vraag));
            }
        }
    }
}
