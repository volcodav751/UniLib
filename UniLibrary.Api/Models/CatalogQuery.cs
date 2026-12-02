namespace UniLibrary.Api.Models;

public class CatalogQuery
{
    public string? Search { get; set; }
    public string[] Categories { get; set; } = [];
    public string[] Languages { get; set; } = [];
    public string[] Years { get; set; } = [];
    public string[] Formats { get; set; } = [];
    public bool OnlyAvailable { get; set; }
    public bool OnlyDigital { get; set; }
    public bool OnlyPhysical { get; set; }
    public bool OnlyRented { get; set; }
    public bool OnlyWithFile { get; set; }
}
