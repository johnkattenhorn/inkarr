using Inkarr.Domain.ReadingLists;

namespace Inkarr.Domain.Tests;

internal sealed class GoodreadsCsvParserTests
{
    [Test]
    public async Task Parses_quoted_rows_strips_excel_isbn_wrappers_and_filters_to_read()
    {
        var csv = string.Join(
            '\n',
            "Book Id,Title,Author,ISBN,ISBN13,Exclusive Shelf",
            "101,\"Dune, Messiah\",Frank Herbert,\"=\"\"0441172695\"\"\",\"=\"\"9780441172696\"\"\",to-read",
            "102,\"Already Finished\",Someone Else,\"\",\"=\"\"9780000000001\"\"\",read",
            "103,\"=HYPERLINK(\"\"http://evil\"\",\"\"Click\"\")\",\"+Evil Author\",\"\",\"\",to-read");

        var result = GoodreadsCsvParser.Parse(csv, toReadOnly: true);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.Count).IsEqualTo(2);
        await Assert.That(result.Value[0].Title).IsEqualTo("Dune, Messiah");
        await Assert.That(result.Value[0].Isbn13).IsEqualTo("9780441172696");
        await Assert.That(result.Value[1].Title.StartsWith('=')).IsFalse();
        await Assert.That(result.Value[1].Author.StartsWith('+')).IsFalse();
    }

    [Test]
    public async Task Rejects_oversized_or_missing_title_column_csv()
    {
        var missing = GoodreadsCsvParser.Parse("Author,Shelf\nA,to-read\n", toReadOnly: true);
        await Assert.That(missing.IsError).IsTrue();

        var huge = new string('a', GoodreadsCsvParser.MaxBytes + 100);
        var tooBig = GoodreadsCsvParser.Parse(huge, toReadOnly: true);
        await Assert.That(tooBig.IsError).IsTrue();
        await Assert.That(tooBig.FirstError.Code).IsEqualTo("goodreads.too_large");
    }
}
