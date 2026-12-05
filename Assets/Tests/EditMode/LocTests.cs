using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Every test runs in English, whatever language the editor's player chose (many tests read on-screen text).</summary>
    [SetUpFixture]
    public class EnglishForTests
    {
        [OneTimeSetUp]
        public void English() => Loc.LoadFrom("en\n", Loc.English);

        [OneTimeTearDown]
        public void Back() => Loc.Reload();
    }

    /// <summary>Languages: lookups, values, word forms for numbers, broken translations and the game's own table.</summary>
    public class LocTests
    {
        private const string Table =
            "# a comment\n" +
            "en\tru\tja\n" +
            "Main menu\tГлавное меню\tメインメニュー\n" +
            "{0} won ${1:N0}!\t{0} выигрывает ${1:N0}!\t\n" +
            "{1} before {0}\t{1} раньше {0}\t\n" +
            "Broken {0}\tСломано {5}\t\n" +
            "point|points\tочко|очка|очков\t点\n" +
            "roulette::Red\tКрасное\t\n" +
            "Line\\nbreak\tСтрока\\nперенос\t\n";

        [TearDown]
        public void English() => Loc.LoadFrom("en\n", Loc.English);

        [Test]
        public void FixedPhrase()
        {
            Loc.LoadFrom(Table, "ru");
            Assert.AreEqual("Главное меню", Loc.T("Main menu"));
            Assert.AreEqual("Not in the table", Loc.T("Not in the table"), "no translation — English");
            Assert.AreEqual("Строка\nперенос", Loc.T("Line\nbreak"));
            Loc.LoadFrom(Table, "ja");
            Assert.AreEqual("メインメニュー", Loc.T("Main menu"));
            Assert.AreEqual("Line\nbreak", Loc.T("Line\nbreak"), "an empty cell — English");
        }

        [Test]
        public void ValuesMayMoveAround()
        {
            Loc.LoadFrom(Table, "ru");
            Assert.AreEqual("B раньше A", Loc.F("{1} before {0}", "A", "B"));
            Assert.AreEqual("Broken X", Loc.F("Broken {0}", "X"), "a translation with a bad placeholder falls back to English");
        }

        [Test]
        public void RussianWordForms()
        {
            Loc.LoadFrom(Table, "ru");
            string[] expect = { "очков", "очко", "очка", "очка", "очка", "очков", "очков", "очков", "очков", "очков", "очков", "очков", "очков" };
            for (int n = 0; n <= 12; n++) Assert.AreEqual(expect[n], Loc.Plural(n, "point", "points"), $"n = {n}");
            Assert.AreEqual("очко", Loc.Plural(21, "point", "points"));
            Assert.AreEqual("очка", Loc.Plural(22, "point", "points"));
            Assert.AreEqual("очков", Loc.Plural(111, "point", "points"));
            Loc.LoadFrom(Table, Loc.English);
            Assert.AreEqual("point", Loc.Plural(1, "point", "points"));
            Assert.AreEqual("points", Loc.Plural(2, "point", "points"));
        }

        [Test]
        public void ContextWords()
        {
            Loc.LoadFrom(Table, "ru");
            Assert.AreEqual("Красное", Loc.Ctx("roulette", "Red"));
            Assert.AreEqual("Red", Loc.Ctx("Shirt", "Red"), "another context — English");
            Assert.AreEqual("КРАСНОЕ", RouletteRules.ColorName(RouletteColor.Red));
        }

        [Test]
        public void TurkishIsStoredInTurkishCapitals()
        {
            Assert.AreEqual("SIRA KAYBI {0:N0} <color=#B85C1E>İKİ</color>", Loc.TurkishCaps("Sıra kaybı {0:N0} <color=#B85C1E>iki</color>"));
            Loc.LoadFrom("en\ttr\nSkip Turn\tSıra kaybı\n", "tr");
            Assert.AreEqual("SIRA KAYBI", Loc.T("Skip Turn"));
        }

        [Test]
        public void OnlyLanguagesWithTranslationsAreOffered()
        {
            Loc.LoadFrom("en\tru\tes\nMain menu\tГлавное меню\t\n", Loc.English);
            var codes = Loc.Available.Select(l => l.Code).ToArray();
            CollectionAssert.AreEqual(new[] { "en", "ru" }, codes, "es has no translations yet");
            Loc.LoadFrom(Table, "es");
            Assert.AreEqual(Loc.English, Loc.Current, "an unknown language falls back to English");
        }

        [Test]
        public void CardsFollowTheLanguage()
        {
            Loc.LoadFrom("en\tru\nLong Sight\tДальний прицел\nYour aim line is {0} as long.\tЛиния прицела в {0} длиннее.\ntwice\tдва раза\n", "ru");
            var card = CardCatalog.Get(CardId.LongSight);
            Assert.AreEqual("Дальний прицел", card.Name);
            Assert.AreEqual("Long Sight", card.EnglishName);
            StringAssert.StartsWith("Линия прицела в", card.Description);
        }

        /// <summary>The game's own table: every translation keeps the values of its English phrase, and word forms have all their parts.</summary>
        [Test]
        public void GameTableIsConsistent()
        {
            var asset = Resources.Load<TextAsset>("Localization/strings");
            Assert.IsNotNull(asset, "Resources/Localization/strings.txt");
            string[] header = null;
            int rows = 0;
            foreach (var raw in asset.text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var cells = line.Split('\t');
                if (header == null) { header = cells; continue; }
                rows++;
                Assert.LessOrEqual(cells.Length, header.Length, line);
                var holes = System.Text.RegularExpressions.Regex.Matches(cells[0], @"\{\d+[^}]*\}").Cast<System.Text.RegularExpressions.Match>()
                    .Select(m => m.Value).Distinct().OrderBy(v => v).ToArray();
                for (int i = 1; i < cells.Length; i++)
                {
                    if (cells[i].Length == 0) continue;
                    var t = System.Text.RegularExpressions.Regex.Matches(cells[i], @"\{\d+[^}]*\}").Cast<System.Text.RegularExpressions.Match>()
                        .Select(m => m.Value).Distinct().OrderBy(v => v).ToArray();
                    CollectionAssert.AreEqual(holes, t, $"{header[i]}: {cells[0]}");
                    if (cells[0].Contains("|") && !cells[0].Contains("::")) StringAssert.Contains("|", cells[i], $"{header[i]}: {cells[0]}");
                }
            }

            Assert.Greater(rows, 400);
        }
    }
}
