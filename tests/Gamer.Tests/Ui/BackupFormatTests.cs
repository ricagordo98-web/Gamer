using FluentAssertions;
using Gamer.Ui.Games;

namespace Gamer.Tests.Ui;

public class BackupFormatTests
{
    private static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Local));

    [Theory]
    [InlineData(0, "Hoje às 09:30")]
    [InlineData(1, "Ontem às 09:30")]
    [InlineData(3, "20/12/2026 às 09:30")]
    public void When_ByAge_ReturnsFriendlyDate(int daysAgo, string expected) =>
        BackupFormat.When(Now.AddMinutes(-30).AddDays(-daysAgo), Now).Should().Be(expected);

    [Fact]
    public void Size_UsesPortugueseDecimals() => BackupFormat.Size(2_621_440).Should().Be("2,5 MB");
}
