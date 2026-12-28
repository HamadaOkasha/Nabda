using Nabda.PublicPages;
using Shouldly;
using Xunit;

namespace Nabda.Tests.PublicPages;

public class DoctorSearchWords_Tests
{
    [Theory]
    [InlineData("د. أحمد", "احمد")]
    [InlineData("دكتورة الأسنان في قِنا", "اسنان قنا")]
    [InlineData("عبدالرحمن", "عبد رحمن")]
    [InlineData("عبد الرحمن", "عبد رحمن")]
    [InlineData("عبده آلاء", "عبده الاء")] // Names, not "abd" or an article
    [InlineData("النساء والتوليد", "نساء توليد")]
    [InlineData("الأنف و الأذن والحنجرة", "انف اذن حنجره")]
    [InlineData("محمد والي", "محمد والي")]
    [InlineData("Dr. Mona, ENT", "mona ent")]
    [InlineData("احمد احمد", "احمد")]
    [InlineData("a b c e f g h i", "a b c e f g")] // Six at most
    [InlineData("%_[!'", "")]
    [InlineData("دكتور", "")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void A_Search_Is_Reduced_To_Its_Words(string text, string words)
    {
        string.Join(" ", DoctorSearchWords.From(text)).ShouldBe(words);
    }

    [Theory]
    [InlineData("Ear, Nose and Throat", 9, "ear-nose-and-throat-9")]
    [InlineData("قنا", 12, "12")]
    [InlineData(null, 12, "12")]
    public void A_List_Address_Ends_With_The_Id(string name, int id, string slug)
    {
        PublicSiteAddress.ListSlug(name, id).ShouldBe(slug);
        PublicSiteAddress.IdOfListSlug(slug).ShouldBe(id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dentistry")]
    [InlineData("dentistry-")]
    [InlineData("x-99999999999")]
    [InlineData("x-١٢")]
    public void An_Address_Without_An_Id_Has_None(string slug)
    {
        PublicSiteAddress.IdOfListSlug(slug).ShouldBeNull();
    }
}
