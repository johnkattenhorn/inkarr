using System.ComponentModel.DataAnnotations;

namespace Inkarr.Api.Options;

internal sealed class InkarrOptions
{
    public const string SectionName = "Inkarr";

    [Required]
    public string DataDir { get; init; } = "./data";

    [Required]
    public string LibraryDir { get; init; } = "./ebooks";
}
