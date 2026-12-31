using System.Text;

namespace Offichat.Application.Games;

/// <summary>What people draw. Each word is there in Turkish and in English, and either one is a right guess.</summary>
public static class Words
{
    public static readonly (string Turkish, string English)[] All = [.. """
        elma|apple, araba|car, ağaç|tree, ev|house, kedi|cat, köpek|dog, güneş|sun, ay|moon, yıldız|star, bulut|cloud,
        yağmur|rain, kar|snow, şemsiye|umbrella, balık|fish, kuş|bird, at|horse, inek|cow, koyun|sheep, fil|elephant,
        zürafa|giraffe, aslan|lion, yılan|snake, kelebek|butterfly, arı|bee, örümcek|spider, kaplumbağa|turtle,
        tavşan|rabbit, penguen|penguin, köpekbalığı|shark, dinozor|dinosaur, muz|banana, çilek|strawberry,
        karpuz|watermelon, üzüm|grapes, havuç|carrot, domates|tomato, ekmek|bread, peynir|cheese, yumurta|egg,
        pizza|pizza, dondurma|ice cream, pasta|cake, çay|tea, kahve|coffee, bardak|glass, çatal|fork, kaşık|spoon,
        bıçak|knife, masa|table, sandalye|chair, yatak|bed, kapı|door, pencere|window, anahtar|key, lamba|lamp,
        saat|clock, telefon|phone, bilgisayar|computer, klavye|keyboard, kulaklık|headphones, kamera|camera,
        televizyon|television, kitap|book, kalem|pencil, makas|scissors, çanta|bag, gözlük|glasses, şapka|hat,
        ayakkabı|shoe, çorap|sock, pantolon|trousers, gömlek|shirt, eldiven|glove, yüzük|ring, taç|crown,
        bisiklet|bicycle, motosiklet|motorcycle, otobüs|bus, tren|train, uçak|plane, gemi|ship, roket|rocket,
        helikopter|helicopter, traktör|tractor, köprü|bridge, yol|road, dağ|mountain, deniz|sea, ada|island,
        nehir|river, orman|forest, çiçek|flower, yaprak|leaf, mantar|mushroom, kaktüs|cactus, ateş|fire, su|water,
        gökkuşağı|rainbow, kale|castle, çadır|tent, merdiven|ladder, çekiç|hammer, tornavida|screwdriver, balon|balloon,
        top|ball, gitar|guitar, piyano|piano, davul|drum, robot|robot, hayalet|ghost, kardan adam|snowman,
        bebek|baby, kalp|heart, göz|eye, burun|nose, el|hand, diş|tooth, sakal|beard, bayrak|flag, harita|map,
        hediye|gift, mum|candle, ayna|mirror, tarak|comb, sabun|soap, fırça|brush, korsan|pirate, sihirbaz|wizard
        """.Split(',', StringSplitOptions.TrimEntries).Select(pair => (pair.Split('|')[0], pair.Split('|')[1]))];

    /// <summary>Accents, case and spaces don't matter, because not every keyboard has every letter.</summary>
    public static bool IsSame(string guess, string word) => Simplify(guess) == Simplify(word);

    private static string Simplify(string text)
    {
        var result = new StringBuilder();
        foreach (var letter in text)
        {
            var simple = letter switch
            {
                'ı' or 'I' or 'İ' => 'i',
                'ş' or 'Ş' => 's',
                'ç' or 'Ç' => 'c',
                'ğ' or 'Ğ' => 'g',
                'ü' or 'Ü' => 'u',
                'ö' or 'Ö' => 'o',
                _ => char.ToLowerInvariant(letter),
            };
            if (char.IsLetterOrDigit(simple))
                result.Append(simple);
        }
        return result.ToString();
    }
}
