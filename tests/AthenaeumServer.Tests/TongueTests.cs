using AthenaeumServer.Metadata;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The language of a book by its own words, whatever its file says.</summary>
public class TongueTests
{
    // Sentences written for these tests.
    private static readonly Dictionary<string, string> Said = new()
    {
        ["en"] = "The old man was sitting by the window when they came in, and he did not turn his head. She put the lamp on the table and said that there was nothing more to be done before the morning. It had been raining for three days, and all the roads which led to the village were under water.",
        ["fr"] = "Le vieil homme était assis près de la fenêtre quand ils sont entrés, et il ne tourna pas la tête. Elle posa la lampe sur la table et dit qu'il n'y avait plus rien à faire avant le matin. Il pleuvait depuis trois jours, et toutes les routes qui menaient au village étaient sous l'eau.",
        ["es"] = "El viejo estaba sentado junto a la ventana cuando entraron, y no volvió la cabeza. Ella puso la lámpara en la mesa y dijo que no había nada más que hacer antes de la mañana. Llovía desde hacía tres días, y todos los caminos que llevaban al pueblo estaban bajo el agua.",
        ["it"] = "Il vecchio era seduto vicino alla finestra quando entrarono, e non si voltò. Lei posò la lampada sul tavolo e disse che non c'era più niente da fare prima del mattino. Pioveva da tre giorni, e tutte le strade che portavano al paese erano sotto l'acqua, come ogni anno in quella stagione.",
        ["pt"] = "O velho estava sentado à janela quando eles entraram, e não virou a cabeça. Ela pôs a lâmpada na mesa e disse que não havia mais nada a fazer antes da manhã. Chovia há três dias, e todos os caminhos que levavam à aldeia estavam debaixo de água, como acontecia todos os anos.",
        ["de"] = "Der alte Mann saß am Fenster, als sie hereinkamen, und er drehte den Kopf nicht um. Sie stellte die Lampe auf den Tisch und sagte, dass vor dem Morgen nichts mehr zu tun sei. Es regnete seit drei Tagen, und alle Wege, die in das Dorf führten, standen unter Wasser.",
        ["nl"] = "De oude man zat bij het raam toen ze binnenkwamen, en hij draaide zijn hoofd niet om. Ze zette de lamp op de tafel en zei dat er voor de ochtend niets meer te doen was. Het regende al drie dagen, en alle wegen die naar het dorp gingen stonden onder water, zoals elk jaar.",
        ["ru"] = "Старик сидел у окна, когда они вошли, и не повернул головы. Она поставила лампу на стол и сказала, что до утра больше ничего нельзя сделать. Дождь шёл уже три дня, и все дороги, которые вели в деревню, были под водой, как и каждый год в это время.",
        ["ja"] = "彼らが入ってきたとき、老人は窓のそばに座っていて、振り向かなかった。彼女はランプを机の上に置き、朝までもう何もすることはないと言った。雨は三日前から降り続き、村へ向かう道はどれも水の下になっていた。毎年この季節になると、川は同じようにあふれ、人々は丘の上の古い家に集まって、水が引くのを待つのだった。",
    };

    [Fact]
    public void EachIsKnownByItsWords() { foreach (var (l, t) in Said) Assert.Equal(l, Tongue.Of(t)); }

    [Fact]
    public void ALetterDoesNotDecide()
    {
        // "a" and "to" are words in Czech and in Polish too: said again and again, they once made this one Czech.
        var again = string.Join(' ', Enumerable.Repeat("The harbour begins where the map ends. A lighthouse keeper finds a letter written tomorrow, and has a single tide to understand why.", 12));
        Assert.True(Tongue.Of(again) is null or "en"); Assert.Equal("en", Tongue.Of(again, "en"));
    }

    [Fact]
    public void WhatIsTooShortOrMixedIsNotGuessed()
    {
        Assert.Null(Tongue.Of("The end.")); Assert.Null(Tongue.Of(null)); Assert.Null(Tongue.Of(string.Join(' ', Enumerable.Repeat("Xanthor Quellmar Zyriad Brontal", 60))));
    }
}
