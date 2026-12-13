using Domain;
using Xunit;

public class PersonTests
{
    static readonly DateOnly Today = new(2027, 1, 10);

    [Theory]
    [InlineData("44051401359", true)]     // przykładowy PESEL z dokumentacji (14.05.1944)
    [InlineData("02270803624", true)]     // 08.07.2002 (miesiąc + 20)
    [InlineData("44051401358", false)]    // zła cyfra kontrolna
    [InlineData("4405140135", false)]     // za krótki
    [InlineData("44A51401359", false)]
    [InlineData("44133101358", false)]    // miesiąc 13
    [InlineData(null, false)]
    public void Pesel_checksum(string? pesel, bool valid) => Assert.Equal(valid, Pesel.IsValid(pesel));

    [Fact]
    public void Birth_date_from_pesel()
    {
        Assert.Equal(new DateOnly(1944, 5, 14), Pesel.BirthDate("44051401359"));
        Assert.Equal(new DateOnly(2002, 7, 8), Pesel.BirthDate("02270803624"));
        Assert.Null(Pesel.BirthDate("99023012345"));         // 30 lutego
    }

    [Theory]
    [InlineData("Krzysztof Wójcik", "Krzysztof", "Wójcik")]
    [InlineData("  Jan  Maria   Kowalski ", "Jan", "Maria Kowalski")]
    [InlineData("Mati", "Mati", "")]
    [InlineData("", "", "")]
    public void Split_full_name(string full, string first, string last) => Assert.Equal((first, last), People.SplitName(full));

    [Fact]
    public void Same_person_by_name_ignores_case_and_spaces() =>
        Assert.Equal(People.NameKey("Jan  Kowalski"), People.NameKey(" jan kowalski"));

    [Fact]
    public void Check_in_issues()
    {
        var end = new DateOnly(2027, 9, 25);
        var p = new Person();
        Assert.Equal(["brak dokumentu"], People.CheckInIssues(p, end, Today));

        p.Documents = [new() { Kind = DocumentKind.IdCard, ExpiresOn = new(2027, 9, 10) }];
        Assert.Equal(["dowód osobisty ważny tylko do 10.09.2027"], People.CheckInIssues(p, end, Today));

        // Wystarczy jeden ważny dokument.
        p.Documents.Add(new() { Kind = DocumentKind.Passport, ExpiresOn = new(2030, 1, 1) });
        Assert.Empty(People.CheckInIssues(p, end, Today));

        p.Documents = [new() { Kind = DocumentKind.Passport, ExpiresOn = new(2026, 12, 1) }];
        Assert.Equal(["paszport nieważny od 01.12.2026"], People.CheckInIssues(p, end, Today));

        p.Documents = [new() { Kind = DocumentKind.IdCard }];               // bez daty ważności – w porządku
        Assert.Empty(People.CheckInIssues(p, end, Today));
    }
}
