using OneADay.Models;

namespace OneADay.Tests;

/// <summary>
/// What "Challenge a friend" sends (OAD-42): the daily lines (PRD 12) and Blitz's score to beat,
/// carried in its link and read back from it (PRD 07).
/// </summary>
public class FriendChallengeTests
{
    [Fact]
    public void The_daily_lines_say_first_try_only_when_it_was()
    {
        Assert.Equal("I solved today's Stumpty challenge on my first try. Can you?", FriendChallenge.SolvedLine(firstTry: true));
        Assert.Equal("I solved today's Stumpty challenge. Can you?", FriendChallenge.SolvedLine(firstTry: false));
        Assert.Equal("Today's Stumpty challenge has me stumped. Can you solve it?", FriendChallenge.Stumped);
    }

    [Fact]
    public void The_daily_link_is_the_home_page()
    {
        // Site-relative: "" is the site's own address, never a page per day (PRD 04).
        Assert.Equal("", FriendChallenge.DailyPath);
    }

    [Theory]
    [InlineData(1, "I scored 1 in 24 Blitz. Can you beat it?", "twentyfour/blitz?beat=1")]
    [InlineData(17, "I scored 17 in 24 Blitz. Can you beat it?", "twentyfour/blitz?beat=17")]
    public void A_Blitz_challenge_carries_the_score_in_its_words_and_its_link(int score, string words, string path)
    {
        Assert.Equal(words, FriendChallenge.Blitz(score));
        Assert.Equal(path, FriendChallenge.BlitzPath(score));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]      // as for the board: a friend has nothing to beat
    [InlineData(-2, false)]
    [InlineData(1000, false)]   // a link couldn't carry it
    public void Only_a_score_a_link_can_carry_is_one_to_challenge_with(int score, bool can)
    {
        Assert.Equal(can, FriendChallenge.CanChallengeWith(score));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("7", 7)]
    [InlineData("999", 999)]
    [InlineData("007", 7)]
    public void A_whole_number_from_1_to_999_is_a_score_to_beat(string fromLink, int score)
    {
        Assert.Equal(score, FriendChallenge.ScoreToBeat(fromLink));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("1000")]
    [InlineData("99999999999")]
    [InlineData("-3")]
    [InlineData("+7")]
    [InlineData(" 7")]
    [InlineData("7 ")]
    [InlineData("7.5")]
    [InlineData("1,5")]      // a comma, as some write a decimal point
    [InlineData("1e2")]
    [InlineData("abc")]
    [InlineData("٧")]   // Arabic-Indic 7
    [InlineData("<b>7</b>")]
    public void Anything_else_in_the_link_is_ignored(string? fromLink)
    {
        Assert.Null(FriendChallenge.ScoreToBeat(fromLink));
    }

    [Fact]
    public void Every_score_a_challenge_sends_reads_back_from_its_link()
    {
        foreach (var score in new[] { 1, 2, 10, 99, 100, 999 })
        {
            var query = FriendChallenge.BlitzPath(score).Split('?')[1].Split('=');
            Assert.Equal(FriendChallenge.ScoreToBeatKey, query[0]);
            Assert.Equal(score, FriendChallenge.ScoreToBeat(query[1]));
        }
    }

    [Theory]
    [InlineData(8, 7, "You beat your friend's 7!")]
    [InlineData(7, 7, "You tied your friend's 7.")]
    [InlineData(6, 7, "Your friend's 7 still stands.")]
    [InlineData(-1, 1, "Your friend's 1 still stands.")]
    public void After_a_game_the_friends_score_is_beaten_tied_or_still_stands(int score, int toBeat, string verdict)
    {
        Assert.Equal(verdict, FriendChallenge.Verdict(score, toBeat));
    }
}
