using System.Text.Json;
using Xunit;

namespace SpearCAD.Tests;

public class LocalizationTests
{
    [Fact]
    public void LocalizationDictionaries_HaveFullKeyParity_AndRequiredTechnicalTerms()
    {
        string locDir = FindLocalizationDirectory();

        Dictionary<string, string> en = LoadDictionary(Path.Combine(locDir, "en.json"));
        Dictionary<string, string> ar = LoadDictionary(Path.Combine(locDir, "ar.json"));
        Dictionary<string, string> fr = LoadDictionary(Path.Combine(locDir, "fr.json"));

        Assert.NotEmpty(en);
        Assert.Equal(en.Keys.OrderBy(k => k), ar.Keys.OrderBy(k => k));
        Assert.Equal(en.Keys.OrderBy(k => k), fr.Keys.OrderBy(k => k));

        Assert.All(en.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
        Assert.All(ar.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
        Assert.All(fr.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));

        // Verify Algerian civil-engineering Arabic CAD terms
        string arAll = string.Join(" ", ar.Values);
        string[] expectedArabicTerms =
        [
            "طبقة",
            "خط",
            "مستطيل",
            "خط متعدد",
            "دائرة",
            "قوس",
            "إزاحة",
            "قص",
            "أبعاد",
            "التقاط الكائنات",
            "الرسم المدعم بالحاسوب",
            "منسوخ",
            "الإرساء",
            "الاستقامة",
            "تقليص",
            "تحريك",
            "مسح"
        ];
        foreach (string term in expectedArabicTerms)
        {
            Assert.Contains(term, arAll);
        }

        // Verify French technical drawing terms
        string frAll = string.Join(" ", fr.Values);
        string[] expectedFrenchTerms =
        [
            "Calque",
            "Ligne",
            "Rectangle",
            "Polyligne",
            "Cercle",
            "Arc",
            "Décaler",
            "Ajuster",
            "Cotation",
            "Accrochage aux objets",
            "ACCROBJ",
            "Effacer"
        ];
        foreach (string term in expectedFrenchTerms)
        {
            Assert.Contains(term, frAll);
        }
    }

    private static Dictionary<string, string> LoadDictionary(string filePath)
    {
        Assert.True(File.Exists(filePath), $"Missing localization file: {filePath}");
        string json = File.ReadAllText(filePath);
        Dictionary<string, string>? dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        Assert.NotNull(dict);
        return dict;
    }

    private static string FindLocalizationDirectory()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            string candidate = Path.Combine(current.FullName, "src", "SpearCAD.App", "Resources", "Localization");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate SpearCAD.App/Resources/Localization from test base directory.");
    }
}
