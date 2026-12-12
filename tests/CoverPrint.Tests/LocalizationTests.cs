using CoverPrint.Core;
using Xunit;

namespace CoverPrint.Tests;

public class LocalizationTests
{
    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (string l in Loc.Supported)
        {
            data.Add(l);
        }
        return data;
    }

    [Fact]
    public void Fourteen_languages_are_supported() => Assert.Equal(14, Loc.Supported.Count);

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_translates_every_key(string language)
    {
        IReadOnlyDictionary<string, string> english = Loc.TableFor("en");
        IReadOnlyDictionary<string, string> table = Loc.TableFor(language);
        Assert.NotEmpty(english);
        foreach ((string key, string value) in english)
        {
            Assert.True(table.ContainsKey(key), $"{language} is missing {key}");
            foreach (string placeholder in new[] { "{0}", "{1}", "{2}" })
            {
                Assert.Equal(value.Contains(placeholder), table[key].Contains(placeholder));
            }
        }
        Assert.Equal(english.Count, table.Count);
        Assert.Contains("GPL-3.0-only", table["AboutLicense"]);
    }

    [Theory]
    [InlineData("it_IT.UTF-8", "it")]
    [InlineData("de_DE@euro", "de")]
    [InlineData("zh_TW.UTF-8", "zh-TW")]
    [InlineData("zh-Hant-HK", "zh-TW")]
    [InlineData("zh_HK", "zh-TW")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh_CN", "zh-CN")]
    [InlineData("pt_PT", "pt-BR")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("C", "en")]
    [InlineData("POSIX", "en")]
    [InlineData("sv_SE", "en")]
    [InlineData("ja-JP", "ja")]
    public void Locale_names_are_normalized(string raw, string expected) =>
        Assert.Equal(expected, Loc.Normalize(raw));
}
