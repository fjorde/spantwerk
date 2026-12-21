using VakwerkFBD.Core.Learning;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class FaqTests
{
    [Fact]
    public void Every_question_has_both_languages_and_search_finds_words_in_both()
    {
        Assert.True(Faq.Items.Count >= 15);
        Assert.All(Faq.Items, i =>
        {
            Assert.False(string.IsNullOrWhiteSpace(i.Question + i.QuestionNl + i.Answer + i.AnswerNl));
            Assert.EndsWith("?", i.Question);
            Assert.EndsWith("?", i.QuestionNl);
        });
        Assert.Equal(Faq.Items.Count, Faq.Search("", false).Count());
        Assert.Contains(Faq.Search("knoopplaten", true), i => i.QuestionNl.Contains("hoeken"));
        Assert.Contains(Faq.Search("gusset angles", false), i => i.Question.Contains("angles"));
        Assert.Empty(Faq.Search("xyzzy", false));
    }
}
